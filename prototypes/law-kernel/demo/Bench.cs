using System.Diagnostics;
using Microsoft.Data.Sqlite;

namespace LawKernel.Demo;

/// <summary>Cost of the kernel. One thread, one SQLite store, median of five rounds.</summary>
internal static class Bench
{
    private const int Orders = 400;

    public static void Run()
    {
        foreach (var units in new[] { 10, 100, 1000 })
        {
            var half = units / 2;
            Invariant Law(int i)
            {
                var partner = i + half;
                return new($"i{i}", $"r.u{i}.s", $"r.u{partner}.s", Strength.Strict);
            }
            Unit Member(int i)
            {
                var partner = i + half;
                return new($"u{i}")
                {
                    Operations = [new("go") { Writes = [$"r.u{i}.s"], Uses = i < half ? [new($"r.u{partner}/go", Interaction.Call)] : [] }]
                };
            }
            var root = new Unit("r")
            {
                Laws = new() { LatencyBudgetMs = 50, Invariants = [.. Enumerable.Range(0, half).Select(Law)] },
                Children = [.. Enumerable.Range(0, units).Select(Member)]
            };
            Console.WriteLine($"check {units,5} units, {half,4} invariants: {Median(() => { if (new Checker(root).Check(new()).Count > 0) throw new InvalidOperationException(); }):F1} ms");
        }
        Console.WriteLine($"hand-written SQL transaction: {Median(HandWritten) / Orders:F3} ms per order");
        Console.WriteLine($"kernel, Call in one store:    {Median(() => Kernel(new(Interaction.Call, true, true))) / Orders:F3} ms per order");
        Console.WriteLine($"kernel, Reserve in one store: {Median(() => Kernel(new(Interaction.Reserve, true, true))) / Orders:F3} ms per order");
        Mechanism outbox = new(Interaction.Outbox, true, true, NeverRefuses: true);
        Console.WriteLine($"kernel, Outbox, sender only:  {Median(() => Kernel(outbox)) / Orders:F3} ms per order");
        Console.WriteLine($"kernel, Outbox, and delivery: {Median(() => Kernel(outbox, relay: true)) / Orders:F3} ms per order");
    }

    private static double Median(Action work)
    {
        work(); // Warm-up.
        return Enumerable.Range(0, 5).Select(_ => { var c = Stopwatch.StartNew(); work(); return c.Elapsed.TotalMilliseconds; }).Order().ElementAt(2);
    }

    private static void InStore(Action<string> work)
    {
        var (directory, m) = (Directory.CreateTempSubdirectory("ua-bench-").FullName, new Mechanism(Interaction.Call, true, true));
        Runtime.CreateStores(Shop.Model(m, null), new(), directory);
        Runtime.Seed(directory, "default", Shop.Stock, "sku", long.MaxValue / 2);
        work(directory);
        Runtime.ReleaseFiles(directory, new(), Shop.Model(m, null));
        Directory.Delete(directory, recursive: true);
    }

    private static void Kernel(Mechanism m, bool relay = false) => InStore(directory =>
    {
        var runtime = new Runtime(Shop.Model(m, Strength.Compensable), Shop.Place(m), Shop.Handlers(m), directory);
        for (var i = 0; i < Orders; i++) runtime.Execute(Shop.CreateOrder, [], $"order-{i}");
        if (relay) runtime.Relay();
    });

    private static void HandWritten() => InStore(directory =>
    {
        for (var i = 0; i < Orders; i++)
        {
            using var connection = new SqliteConnection($"Data Source={Path.Combine(directory, "default.db")}");
            connection.Open();
            using var transaction = connection.BeginTransaction(deferred: false);
            using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = """
                UPDATE state SET value = value - 3 WHERE name = 'shop.inventory.stock' AND key = 'sku' AND value >= 3;
                INSERT INTO state VALUES ('shop.sales.orders', $id, 3);
                """;
            command.Parameters.AddWithValue("$id", $"order-{i}");
            command.ExecuteNonQuery();
            transaction.Commit();
        }
        SqliteConnection.ClearAllPools();
    });
}
