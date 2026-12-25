using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text.Json;

namespace LawKernel.Demo;

/// <param name="Admitted">Strongest law that the checker accepts.</param>
/// <param name="Observed">Strongest law that held in every run.</param>
/// <param name="Accepted">Accepted orders in the run without a kill. Zero means that the run proves nothing.</param>
public sealed record Evidence(Mechanism Mechanism, Strength Admitted, Strength Observed, int Trials, long Accepted, string? FirstBreak);

/// <summary>Runs the evidence procedure (specification, section 7) with real processes and real kills.</summary>
public static class EvidenceLab
{
    /// <param name="Backorders">Inventory accepts orders without stock, so its own limit does not apply.</param>
    private sealed record Snapshot(long Removed, long Accepted, bool Backorders)
    {
        public bool Holds => Removed == Accepted && (Backorders || Removed <= Shop.InitialStock);
        public override string ToString() => $"stock removed {Removed}, orders accepted {Accepted}";
    }

    private sealed record Trial(Kill? Kill, Snapshot AtCrash, Snapshot AfterRecovery);

    public static IReadOnlyList<Mechanism> AllMechanisms()
    {
        bool[] both = [true, false];
        return
        [
            .. from via in new[] { Interaction.Call, Interaction.Event } from h in both from s in both select new Mechanism(via, h, s),
            .. from h in both from s in both from i in both from c in both select new Mechanism(Interaction.Reserve, h, s, i, c),
            new(Interaction.Call, true, false, ManualRelease: true),
            new(Interaction.Call, false, false, ManualRelease: true),
            new(Interaction.Call, true, true, Inner: Interaction.Call),
            new(Interaction.Call, true, true, Inner: Interaction.Event),
            new(Interaction.Call, true, true, Inner: Interaction.Reserve),
            new(Interaction.Reserve, false, false, Inner: Interaction.Call),
            new(Interaction.Reserve, false, false, Inner: Interaction.Event),
            new(Interaction.Reserve, false, false, Inner: Interaction.Reserve),
            .. from h in both from s in both from i in both from n in both select new Mechanism(Interaction.Outbox, h, s, i, NeverRefuses: n),
            new(Interaction.Call, true, true, Inner: Interaction.Outbox, NeverRefuses: true),
            new(Interaction.Outbox, false, false, Inner: Interaction.Call, NeverRefuses: true),
            new(Interaction.Outbox, false, false, Inner: Interaction.Outbox, NeverRefuses: true),
            new(Interaction.Outbox, false, false, Inner: Interaction.Event, NeverRefuses: true),
            new(Interaction.Outbox, false, false, Inner: Interaction.Reserve, NeverRefuses: true),
            new(Interaction.Reserve, false, false, Inner: Interaction.Outbox, NeverRefuses: true),
            new(Interaction.Outbox, false, false, NeverRefuses: true, InFlow: true),
        ];
    }

    public static Strength Admitted(Mechanism m) =>
        new[] { Strength.Strict, Strength.Compensable }
            .FirstOrDefault(s => new Checker(Shop.Model(m, s)).Check(Shop.Place(m)).Count == 0, Strength.None);

    /// <summary>Two thirds of the cores. A trial mostly waits, so this does not overload the computer.</summary>
    private static readonly ParallelOptions Load = new() { MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount * 2 / 3) };

    public static IReadOnlyList<Evidence> Run(IReadOnlyList<Mechanism> mechanisms, Ablation? ablation = null)
    {
        ablation ??= new Ablation();
        var trials = new ConcurrentBag<(Mechanism Mechanism, Trial Trial)>();
        var kills = new ConcurrentBag<(Mechanism Mechanism, Kill Kill)>();
        Parallel.ForEach(mechanisms, Load, m =>
        {
            var (trial, points) = RunTrial(m, ablation, null);
            trials.Add((m, trial));
            // A class that breaks without a kill is refuted. More trials cannot change that.
            if (!trial.AfterRecovery.Holds) return;
            foreach (var (host, point, count) in points)
                for (var n = 1; n <= Math.Min(count, 2); n++) kills.Add((m, new(host, point, n)));
        });
        Parallel.ForEach(Partitioner.Create(kills.ToList(), loadBalance: true), Load,
            k => trials.Add((k.Mechanism, RunTrial(k.Mechanism, ablation, k.Kill).Trial)));

        return [.. mechanisms.Select(m => Judge(m, [.. trials.Where(t => t.Mechanism == m).Select(t => t.Trial)]))];
    }

    private static Evidence Judge(Mechanism m, List<Trial> trials)
    {
        var plain = trials.Single(t => t.Kill is null);
        var brokenForGood = plain.AfterRecovery.Holds ? trials.Find(t => !t.AfterRecovery.Holds) : plain;
        var brokenAtCrash = trials.Find(t => !t.AtCrash.Holds);
        var observed = brokenForGood is not null ? Strength.None : brokenAtCrash is not null ? Strength.Compensable : Strength.Strict;
        var worst = brokenForGood ?? brokenAtCrash;
        var note = worst is null ? null
            : $"{(worst.Kill is null ? "no kill" : $"kill {worst.Kill.Host} at {worst.Kill.Point} #{worst.Kill.Occurrence}")}: {(brokenForGood is null ? worst.AtCrash : worst.AfterRecovery)}";
        return new(m, Admitted(m), observed, trials.Count, plain.AfterRecovery.Accepted / Shop.Quantity, note);
    }

    private static (Trial Trial, IReadOnlyList<(string Host, string Point, int Count)> Points) RunTrial(Mechanism m, Ablation ablation, Kill? kill)
    {
        var scope = Guid.NewGuid().ToString("N")[..12];
        var directory = Directory.CreateTempSubdirectory($"ua-lab-{scope}-").FullName;
        try
        {
            var (model, place, handlers) = (Shop.Deployed(m), Shop.Place(m), Shop.Handlers(m));
            Runtime.CreateStores(model, place, directory);
            Runtime.Seed(directory, place.StoreOf("shop.inventory"), Shop.Stock, "sku", Shop.InitialStock);
            Runtime Local(string host) => new(model, place, handlers, directory, host, new PipeRemote(scope), ablation: ablation);
            var sales = Local("default");
            Snapshot Look() => new(Shop.InitialStock - sales.Sum(Shop.Stock), sales.Sum(Shop.Orders), m.NeverRefuses);
            Process Start(string host, WorkerMode mode, bool mayDie) =>
                StartWorker(new(directory, scope, m, ablation, host, mode, mayDie && kill?.Host == host ? kill : null));

            // Phase 1: orders in separate processes, with at most one kill.
            var warehouse = m.SameHost ? null : new Supervised(() => Start("warehouse", WorkerMode.Serve, true), () => Start("warehouse", WorkerMode.Serve, false));
            Wait(Start("default", WorkerMode.Orders, true), directory);
            warehouse?.Stop();
            var atCrash = Look();

            // Phase 2: the lab process takes over both hosts and recovers from the files alone.
            using (var stop = new CancellationTokenSource())
            {
                var serving = Task.CompletedTask;
                Runtime? restarted = null;
                if (!m.SameHost)
                {
                    restarted = Local("warehouse");
                    restarted.Recover();
                    serving = PipeServer.Serve(restarted, PipeRemote.PipeName(scope, "warehouse"), stop.Token);
                }
                sales.Recover();
                stop.Cancel();
                serving.Wait();
                restarted?.Relay(); // Messages that the recovery of sales caused.
            }

            var points = Directory.GetFiles(directory, $"*.{Worker.TraceFile}").SelectMany(f =>
                JsonSerializer.Deserialize<Dictionary<string, int>>(File.ReadAllText(f))!.Select(p => (Path.GetFileName(f).Split('.')[0], p.Key, p.Value))).ToList();
            return (new(kill, atCrash, Look()), points);
        }
        finally
        {
            Runtime.ReleaseFiles(directory, Shop.Place(m), Shop.Model(m, null));
            try { Directory.Delete(directory, recursive: true); }
            catch (IOException) { Console.Error.WriteLine($"Could not delete {directory}."); } // Must not hide the first error.
        }
    }

    /// <summary>Restarts the host once if it dies, as a service manager does.</summary>
    private sealed class Supervised
    {
        private readonly Lock _gate = new();
        private Process _process;
        private bool _stopping;

        public Supervised(Func<Process> start, Func<Process>? restart)
        {
            _process = start();
            if (restart is null) return;
            var first = _process;
            _ = Task.Run(() =>
            {
                first.WaitForExit();
                lock (_gate)
                    if (!_stopping) _process = restart();
            });
        }

        public void Stop()
        {
            lock (_gate)
            {
                _stopping = true;
                try { _process.StandardInput.Close(); } catch (IOException) { /* It is already dead. */ }
                if (!_process.WaitForExit(15000)) { _process.Kill(); throw new TimeoutException("A host did not stop."); }
            }
        }
    }

    private static void Wait(Process process, string directory)
    {
        if (!process.WaitForExit(30000)) { process.Kill(); throw new TimeoutException($"A worker did not finish in {directory}."); }
        // A killed worker returns -1. Any other failure is a defect of the lab, not a result.
        if (process.ExitCode is not (0 or -1)) throw new InvalidOperationException($"Worker failed with code {process.ExitCode}: {process.StandardError.ReadToEnd()}");
    }

    private static Process StartWorker(WorkerConfig config)
    {
        var path = Path.Combine(config.Directory, $"{Guid.NewGuid():N}.json");
        File.WriteAllText(path, JsonSerializer.Serialize(config));
        var start = new ProcessStartInfo("dotnet")
        {
            RedirectStandardInput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true
        };
        start.ArgumentList.Add(typeof(EvidenceLab).Assembly.Location);
        start.ArgumentList.Add("worker");
        start.ArgumentList.Add(path);
        return Process.Start(start)!;
    }
}
