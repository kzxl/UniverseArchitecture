using System.Diagnostics;
using System.Text.Json;

namespace LawKernel.Demo;

public enum WorkerMode { Orders, Serve }

/// <summary>The process kills itself when it reaches <paramref name="Point"/> for the given time.</summary>
public sealed record Kill(string Host, string Point, int Occurrence);

public sealed record WorkerConfig(string Directory, string Scope, Mechanism Mechanism, Ablation Ablation, string Host, WorkerMode Mode, Kill? Kill);

/// <summary>One host of the shop in its own process.</summary>
internal static class Worker
{
    public const string TraceFile = "trace.txt";
    public const int OrderCount = 8;

    public static async Task<int> Run(string configPath)
    {
        var config = JsonSerializer.Deserialize<WorkerConfig>(await File.ReadAllTextAsync(configPath))!;
        var seen = new Dictionary<string, int>();

        void Reached(string point)
        {
            lock (seen)
            {
                seen[point] = seen.GetValueOrDefault(point) + 1;
                if (point != config.Kill?.Point || seen[point] != config.Kill.Occurrence) return;
                Process.GetCurrentProcess().Kill();
                Thread.Sleep(Timeout.Infinite);
            }
        }

        var runtime = new Runtime(Shop.Deployed(config.Mechanism), Shop.Place(config.Mechanism), Shop.Handlers(config.Mechanism),
            config.Directory, config.Host, new PipeRemote(config.Scope), Reached, config.Ablation);

        using var stopRelay = new CancellationTokenSource();
        async Task RelayLoop()
        {
            while (!stopRelay.IsCancellationRequested)
            {
                runtime.Relay();
                await Task.Delay(20, CancellationToken.None);
            }
            runtime.Relay(); // One last pass for the messages of the last requests.
        }

        Task relay;
        if (config.Mode == WorkerMode.Serve)
        {
            using var stop = new CancellationTokenSource();
            runtime.Recover();
            relay = Task.Run(RelayLoop);
            var serving = PipeServer.Serve(runtime, PipeRemote.PipeName(config.Scope, config.Host), stop.Token);
            await Console.In.ReadLineAsync(CancellationToken.None); // The lab closes the input to stop this host.
            await stop.CancelAsync();
            await serving;
        }
        else
        {
            // The first order runs alone while stock is available, so a refusal by the caller always occurs.
            void Order(int i) => runtime.Execute(Shop.CreateOrder, [], $"order-{i}{(i % 2 == 0 ? " no-credit" : "")}");
            relay = Task.Run(RelayLoop);
            Order(0);
            Parallel.For(1, OrderCount, new ParallelOptions { MaxDegreeOfParallelism = 4 }, Order);
        }

        await stopRelay.CancelAsync();
        await relay;

        if (config.Kill is null)
            await File.WriteAllTextAsync(Path.Combine(config.Directory, $"{config.Host}.{TraceFile}"), JsonSerializer.Serialize(seen));
        return 0;
    }
}
