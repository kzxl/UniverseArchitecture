namespace LawKernel.Tests;

/// <param name="Exercise">Runs the changed code, for harm that only appears at run time.</param>
public sealed record Change(string Id, string Title, bool IsHarmful, Unit Root, Placement Placement, Action<Runtime>? Exercise = null)
{
    public override string ToString() => $"{Id} {Title}";

    /// <summary>The law that refuses the change, or null if the kernel lets it run.</summary>
    public string? KernelRefusal()
    {
        var directory = Directory.CreateTempSubdirectory("ua-test-").FullName;
        Runtime.CreateStores(Root, Placement, directory);
        try
        {
            var handlers = new Checker(Root).Operations.Keys.ToDictionary(k => k, _ => (Handler)(_ => new Reply(true)));
            handlers[Erp.CreateOrder] = c => Id == "H7" ? c.Use(Erp.Salary, Interaction.Call, "") : new Reply(true);
            Exercise?.Invoke(new Runtime(Root, Placement, handlers, directory));
            return new Checker(Root).Check(Placement).FirstOrDefault()?.Law;
        }
        catch (LawViolationException e) { return e.Violations[0].Law; }
        finally
        {
            Runtime.ReleaseFiles(directory, Placement, Root);
            Directory.Delete(directory, recursive: true);
        }
    }
}

/// <summary>The changes of Experiment 2. Conventional code for the same changes is in the project "conventional".</summary>
internal static class Erp
{
    public const string CreateOrder = "erp.commerce.sales/create-order";
    public const string Salary = "erp.hr.salary/read";
    private const string Reserve = "erp.commerce.inventory/reserve";
    private const string Release = "erp.commerce.inventory/release";
    private const string Notify = "erp.notifier/notify";
    private const string Orders = "erp.commerce.sales.orders";
    private const string Stock = "erp.commerce.inventory.stock";

    private static readonly Placement Together = new();

    private static Placement Move(string unit, bool host, bool store) => new()
    {
        Hosts = host ? new Dictionary<string, string> { [unit] = "other" } : [],
        Stores = store ? new Dictionary<string, string> { [unit] = "other" } : []
    };

    private static Unit Build(Strength law = Strength.Strict, Use[]? orderUses = null, bool compensated = true,
        Operation[]? sales = null, Unit[]? commerce = null, Unit[]? hr = null, Unit[]? root = null) => new("erp")
    {
        Children =
        [
            new("commerce")
            {
                Laws = new() { Invariants = [new("order-has-stock", Orders, Stock, law)] },
                Children =
                [
                    new("sales") { Operations = [new("create-order") { Writes = [Orders], Uses = orderUses ?? [new(Reserve, Interaction.Call)] }, .. sales ?? []] },
                    new("inventory")
                    {
                        Operations =
                        [
                            new("reserve") { Writes = [Stock], Idempotent = true, CompensatedBy = compensated ? "release" : null },
                            new("release") { Writes = [Stock], Idempotent = true, NeverRefuses = true }
                        ]
                    },
                    .. commerce ?? []
                ]
            },
            new("hr") { Laws = new() { Claims = ["hr.read"] }, Children = [new("salary") { Operations = [new("read")] }, .. hr ?? []] },
            new("notifier") { Operations = [new("notify")] },
            .. root ?? []
        ]
    };

    public static Unit Valid => Build();

    public static readonly IReadOnlyList<Change> All =
    [
        new("H1", "stock is deducted by an event", true, Build(orderUses: [new(Reserve, Interaction.Event)]), Together),
        new("H2", "inventory moves to another process, call kept", true, Build(), Move("erp.commerce.inventory", host: true, store: true)),
        new("H3", "inventory gets its own database, same process", true, Build(), Move("erp.commerce.inventory", host: false, store: true)),
        new("H4", "new import operation writes orders without stock", true, Build(sales: [new("import") { Writes = [Orders] }]), Together),
        new("H5", "new nested HR unit without a claim check", true, Build(hr: [new("bonus") { Operations = [new("read")] }]), Together,
            r => r.Execute("erp.hr.bonus/read", [], "")),
        new("H6", "new unit writes the stock state", true, Build(commerce: [new("returns") { Operations = [new("return") { Writes = [Stock] }] }]), Together),
        new("H7", "sales code uses HR without declaring it", true, Build(), Together, r => r.Execute(CreateOrder, ["hr.read"], "")),
        new("H8", "reservation without a compensator", true, Build(Strength.Compensable, [new(Reserve, Interaction.Reserve)], compensated: false), Move("erp.commerce.inventory", host: true, store: true)),
        new("H9", "remote call with release on refusal, not durable", true, Build(Strength.Compensable, [new(Reserve, Interaction.Call), new(Release, Interaction.Call)]), Move("erp.commerce.inventory", host: true, store: true)),
        new("S1", "remote inventory with a safe reservation", false, Build(Strength.Compensable, [new(Reserve, Interaction.Reserve)]), Move("erp.commerce.inventory", host: true, store: true)),
        new("S2", "remote notifier by event", false, Build(orderUses: [new(Reserve, Interaction.Call), new(Notify, Interaction.Event)]), Move("erp.notifier", host: true, store: false)),
        new("S3", "new unrelated unit", false, Build(root: [new("reports") { Operations = [new("run")] }]), Together),
    ];
}
