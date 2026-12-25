namespace LawKernel.Demo;

/// <summary>
/// One way to connect sales to inventory. With <paramref name="Inner"/>, the order goes through a fulfilment
/// unit that is always located with inventory: sales -(Via)-> fulfilment -(Inner)-> inventory.
/// </summary>
/// <param name="NeverRefuses">Inventory accepts an order without stock as a backorder.</param>
/// <param name="InFlow">Sales also reserves credit, so the order is a flow.</param>
/// <param name="ManualRelease">The handler itself returns the stock when it refuses an order. Common in hand-written code.</param>
public sealed record Mechanism(Interaction Via, bool SameHost, bool SameStore, bool Idempotent = true, bool Compensated = true,
    Interaction? Inner = null, bool ManualRelease = false, bool NeverRefuses = false, bool InFlow = false)
{
    private bool UsesReserve => Via == Interaction.Reserve || Inner == Interaction.Reserve;
    public bool UsesOutbox => Via == Interaction.Outbox || Inner == Interaction.Outbox;

    public override string ToString() =>
        $"{Via}{(Inner is null ? "" : $" > {Inner}")}, {(SameHost ? "same" : "other")} host, {(SameStore ? "same" : "other")} store"
        + (UsesReserve || UsesOutbox ? $", idempotent={Idempotent}" : "") + (UsesReserve ? $", compensated={Compensated}" : "")
        + (UsesOutbox ? $", never refuses={NeverRefuses}" : "")
        + (ManualRelease ? ", manual release" : "") + (InFlow ? ", in a flow" : "");
}

/// <summary>
/// The order flow under test. Law: units removed from stock equal units in accepted orders.
/// Orders can be refused by inventory (not enough stock) and by sales after the reservation (no credit).
/// </summary>
public static class Shop
{
    public const int InitialStock = 10;
    public const int Quantity = 3;
    public const string Orders = "shop.sales.orders";
    public const string Stock = "shop.inventory.stock";
    public const string CreateOrder = "shop.sales/create-order";
    private const string Reserve = "shop.inventory/reserve";
    private const string Release = "shop.inventory/release";
    private const string HoldCredit = "shop.credit/hold";
    private const string Fulfil = "shop.fulfilment/fulfil";

    /// <summary>The model with the strongest law that the checker admits. A class without a guarantee runs without a law.</summary>
    public static Unit Deployed(Mechanism m) => Model(m, EvidenceLab.Admitted(m) is > Strength.None and var law ? law : null);

    public static Unit Model(Mechanism m, Strength? law)
    {
        var undo = m.Compensated ? "release" : null;
        Use[] uses = m.ManualRelease ? [new(Reserve, m.Via), new(Release, m.Via)] : [new(m.Inner is null ? Reserve : Fulfil, m.Via)];
        var units = new List<Unit>
        {
            new("sales")
            {
                Operations = [new("create-order") { Writes = [Orders], Uses = m.InFlow ? [.. uses, new(HoldCredit, Interaction.Reserve)] : uses }]
            },
            new("inventory")
            {
                Operations =
                [
                    new("reserve") { Writes = [Stock], Idempotent = m.Idempotent, CompensatedBy = undo, NeverRefuses = m.NeverRefuses },
                    new("release") { Writes = [Stock], Idempotent = true, NeverRefuses = true }
                ]
            }
        };
        if (m.Inner is { } inner)
            units.Add(new("fulfilment")
            {
                Operations =
                [
                    new("fulfil") { Uses = [new(Reserve, inner)], Idempotent = m.Idempotent, CompensatedBy = m.Compensated ? "cancel" : null, NeverRefuses = m.NeverRefuses },
                    new("cancel") { Uses = [new(Release, inner)], Idempotent = true, NeverRefuses = true }
                ]
            });
        if (m.InFlow)
            units.Add(new("credit")
            {
                Operations =
                [
                    new("hold") { Writes = ["shop.credit.held"], Idempotent = true, CompensatedBy = "free" },
                    new("free") { Writes = ["shop.credit.held"], Idempotent = true, NeverRefuses = true }
                ]
            });
        return new("shop")
        {
            Laws = law is { } s ? new() { Invariants = [new("order-has-stock", Orders, Stock, s)] } : Laws.None,
            Children = units
        };
    }

    public static Placement Place(Mechanism m)
    {
        var (host, store) = (m.SameHost ? "default" : "warehouse", m.SameStore ? "default" : "warehouse");
        return new()
        {
            Hosts = new Dictionary<string, string> { ["shop.inventory"] = host, ["shop.fulfilment"] = host },
            Stores = new Dictionary<string, string> { ["shop.inventory"] = store, ["shop.fulfilment"] = store }
        };
    }

    public static Dictionary<string, Handler> Handlers(Mechanism m) => new()
    {
        [CreateOrder] = c =>
        {
            if (m.InFlow) c.Use(HoldCredit, Interaction.Reserve, c.Input);
            var reserved = c.Use(m.Inner is null ? Reserve : Fulfil, m.Via, c.Input);
            if (!reserved.Ok) return reserved;
            if (c.Input.EndsWith("no-credit", StringComparison.Ordinal))
            {
                if (m.ManualRelease) c.Use(Release, m.Via, c.Input);
                return new Reply(false, "no credit");
            }
            c.Add(Orders, c.Input, Quantity);
            return new Reply(true, "accepted");
        },
        [Reserve] = c =>
        {
            if (!m.NeverRefuses && c.Get(Stock, "sku") < Quantity) return new Reply(false, "out of stock");
            c.Add(Stock, "sku", -Quantity);
            return new Reply(true);
        },
        [Release] = c => { c.Add(Stock, "sku", Quantity); return new Reply(true); },
        [HoldCredit] = c => { c.Add("shop.credit.held", "customer", Quantity); return new Reply(true); },
        ["shop.credit/free"] = c => { c.Add("shop.credit.held", "customer", -Quantity); return new Reply(true); },
        [Fulfil] = c => c.Use(Reserve, m.Inner!.Value, c.Input),
        ["shop.fulfilment/cancel"] = c => c.Use(Release, m.Inner!.Value, c.Input),
    };
}
