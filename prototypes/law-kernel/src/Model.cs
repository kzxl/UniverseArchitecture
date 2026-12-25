namespace LawKernel;

/// <summary><c>Outbox</c> is a durable event: it commits with the sender, and the relay delivers it later.</summary>
public enum Interaction { Call, Event, Reserve, Outbox }

/// <summary>Ordered from weakest to strongest, so that Max() tightens.</summary>
public enum Strength { None, Compensable, Strict }

/// <summary>A write to <paramref name="When"/> obliges a coordinated write to <paramref name="Requires"/>.</summary>
public sealed record Invariant(string Name, string When, string Requires, Strength Strength);

public sealed record Laws
{
    public static readonly Laws None = new();
    public IReadOnlyList<string> Claims { get; init; } = [];
    public int? LatencyBudgetMs { get; init; }
    public IReadOnlyList<Invariant> Invariants { get; init; } = [];
}

/// <param name="Target">Absolute operation address, for example <c>erp.sales/create-order</c>.</param>
public sealed record Use(string Target, Interaction Via);

public sealed record Operation(string Name)
{
    /// <summary>Absolute state names, for example <c>erp.sales.orders</c>.</summary>
    public IReadOnlyList<string> Writes { get; init; } = [];
    public IReadOnlyList<string> Reads { get; init; } = [];
    public IReadOnlyList<Use> Uses { get; init; } = [];
    public bool Idempotent { get; init; }

    /// <summary>The operation accepts every request. The runtime refuses a handler that breaks this promise.</summary>
    public bool NeverRefuses { get; init; }

    /// <summary>Name of an operation of the same unit that reverses this one.</summary>
    public string? CompensatedBy { get; init; }

    /// <summary>A flow has durable progress, because it uses a reservation.</summary>
    public bool IsFlow => Uses.Any(u => u.Via == Interaction.Reserve);
}

public sealed record Unit(string Name)
{
    public Laws Laws { get; init; } = Laws.None;
    public IReadOnlyList<Operation> Operations { get; init; } = [];
    public IReadOnlyList<Unit> Children { get; init; } = [];
}

/// <summary>Where units run. A unit without an entry inherits the location of its nearest ancestor.</summary>
public sealed record Placement
{
    public IReadOnlyDictionary<string, string> Hosts { get; init; } = new Dictionary<string, string>();
    public IReadOnlyDictionary<string, string> Stores { get; init; } = new Dictionary<string, string>();
    public int RemoteHopMs { get; init; } = 5;

    public string HostOf(string unitPath) => Nearest(Hosts, unitPath);
    public string StoreOf(string unitPath) => Nearest(Stores, unitPath);

    private static string Nearest(IReadOnlyDictionary<string, string> map, string path)
    {
        for (var p = path; ; p = p[..p.LastIndexOf('.')])
        {
            if (map.TryGetValue(p, out var value)) return value;
            if (!p.Contains('.')) return "default";
        }
    }
}

public sealed record Violation(string Law, string DeclaredBy, string Subject, string Message)
{
    public override string ToString() => $"[{Law}] declared by '{DeclaredBy}', broken at '{Subject}': {Message}";
}
