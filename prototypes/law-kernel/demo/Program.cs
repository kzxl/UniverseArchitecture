using System.Diagnostics;
using LawKernel;
using LawKernel.Demo;

switch (args.FirstOrDefault())
{
    case "worker":
        return await Worker.Run(args[1]);

    case "evidence":
        var clock = Stopwatch.StartNew();
        var admittedOnly = args.Contains("admitted");
        var all = EvidenceLab.Run([.. EvidenceLab.AllMechanisms().Where(m => (!args.Contains("outbox") || m.UsesOutbox) && (!admittedOnly || EvidenceLab.Admitted(m) > Strength.None))]);
        Console.WriteLine("admitted     observed     trials orders mechanism");
        foreach (var e in all)
            Console.WriteLine($"{e.Admitted,-12} {e.Observed,-12} {e.Trials,6} {e.Accepted,6} {e.Mechanism}{(e.FirstBreak is null ? "" : $"\n{"",27}{e.FirstBreak}")}");
        Console.WriteLine($"{all.Count} classes, {all.Sum(e => e.Trials)} trials, {clock.Elapsed.TotalSeconds:F0} s");
        Console.WriteLine($"unsound: {all.Count(e => e.Admitted > e.Observed)}, conservative: {all.Count(e => e.Admitted < e.Observed)}");
        return all.Any(e => e.Admitted > e.Observed) ? 1 : 0;

    case "bench":
        Bench.Run();
        return 0;

    default:
        Console.WriteLine("Usage: evidence [admitted] [outbox] | bench");
        return 2;
}
