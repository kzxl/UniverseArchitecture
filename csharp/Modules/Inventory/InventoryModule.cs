using UniverseDemo.Core;

namespace UniverseDemo.Modules.Inventory;

// ── Events ──

/// <summary>Event khi stock thay đổi.</summary>
public sealed class StockChangedEvent
{
    public required string ProductId { get; init; }
    public required int Quantity { get; init; }
    public required string Action { get; init; } // "deducted", "added"
}

/// <summary>
/// InventoryModule — Quản lý kho (Data Sovereignty: chỉ module này access stock data).
/// Demo Principle #6: Data Sovereignty + #5: EventBus communication.
/// </summary>
public sealed class InventoryModule : ISecureModule, IModuleLifecycle
{
    private static readonly ModulePermissionPolicy Policy = new()
    {
        AllowedPublishes = [nameof(StockChangedEvent)],
        AllowedSubscribes = [nameof(Sales.OrderPlacingEvent), nameof(Sales.OrderRejectedEvent), nameof(Sales.OrderCreatedEvent)],
    };

    /// <summary>Các event mà module này dùng.</summary>
    public ModulePermissionPolicy GetPolicy() => Policy;

    private readonly IEventBus _eventBus;

    private readonly object _sync = new(); // không giữ lock khi publish

    // Số lượng đã trừ kho cho các đơn đang chờ kết quả (theo OrderId)
    private readonly Dictionary<string, (string productId, int qty)> _reserved = [];

    // Simulated stock database (owned exclusively by this module)
    private readonly Dictionary<string, int> _stock = new()
    {
        ["PROD-001"] = 100,
        ["PROD-002"] = 50,
        ["PROD-003"] = 200,
    };

    public InventoryModule(IEventBus eventBus) => _eventBus = eventBus;

    public string Name => "inventory";
    public string Description => "📦 Inventory management (stock tracking)";
    public IReadOnlyList<string> Commands => ["check", "add", "deduct", "list"];

    public string Execute(string command, string[] args) => command.ToLower() switch
    {
        "check" => CheckStock(args),
        "add" => AddStock(args),
        "deduct" => DeductStock(args),
        "list" => ListStock(),
        _ => $"❓ Unknown command: {command}"
    };

    private string CheckStock(string[] args)
    {
        if (args.Length < 1) return "Error: usage: inventory check <productId>";
        var productId = args[0].ToUpper();
        lock (_sync)
            return _stock.TryGetValue(productId, out var qty)
                ? $"📦 {productId}: {qty} units in stock"
                : $"❌ Product '{productId}' not found";
    }

    private string AddStock(string[] args)
    {
        if (args.Length < 2) return "Error: usage: inventory add <productId> <quantity>";
        var productId = args[0].ToUpper();
        if (!int.TryParse(args[1], out var qty)) return $"Error: invalid quantity '{args[1]}'";

        if (qty <= 0) return "Error: quantity must be greater than 0";

        int stock;
        lock (_sync) stock = _stock[productId] = _stock.GetValueOrDefault(productId) + qty;
        _eventBus.Publish(new StockChangedEvent { ProductId = productId, Quantity = qty, Action = "added" });
        return $"✅ Added {qty} units to {productId}. New stock: {stock}";
    }

    /// <summary>Deduct stock — called internally or via dispatch. Publishes StockChangedEvent.</summary>
    public string DeductStock(string[] args)
    {
        if (args.Length < 2) return "Error: usage: inventory deduct <productId> <quantity>";
        var productId = args[0].ToUpper();
        if (!int.TryParse(args[1], out var qty)) return $"Error: invalid quantity '{args[1]}'";

        if (qty <= 0) return "Error: quantity must be greater than 0";

        int remaining;
        lock (_sync)
            if (!TryTake(productId, qty, out remaining))
                return $"❌ Insufficient stock for {productId}. Available: {remaining}";

        PublishDeducted(productId, qty);
        return $"📤 Deducted {qty} units from {productId}. Remaining: {remaining}";
    }

    /// <summary>Gọi khi đang giữ _sync. Trả về tồn kho sau khi trừ, hoặc tồn kho hiện tại nếu không đủ.</summary>
    private bool TryTake(string productId, int qty, out int stock)
    {
        stock = _stock.GetValueOrDefault(productId);
        if (stock < qty) return false;
        _stock[productId] = stock -= qty;
        return true;
    }

    private void PublishDeducted(string productId, int qty) =>
        _eventBus.Publish(new StockChangedEvent { ProductId = productId, Quantity = qty, Action = "deducted" });

    private KeyValuePair<string, int>[] Snapshot()
    {
        lock (_sync) return _stock.ToArray();
    }

    private string ListStock()
    {
        var items = Snapshot();
        if (items.Length == 0) return "📭 No products in stock.";
        var lines = items.Select(
            (o, i) => $"  {i + 1}. {o.Key}: {o.Value} units");
        return string.Join("\n", lines);
    }

    // ── Lifecycle ──
    public Task OnInitializing() => Task.CompletedTask;

    public Task OnInitialized()
    {
        // Giữ hàng trước khi đơn được nhận, để không bao giờ bán quá tồn kho
        // KHÔNG import SalesModule — chỉ biết event type (Principle #5)
        _eventBus.Subscribe<Sales.OrderPlacingEvent>(OnOrderPlacing);
        _eventBus.Subscribe<Sales.OrderRejectedEvent>(OnOrderRejected);
        _eventBus.Subscribe<Sales.OrderCreatedEvent>(OnOrderCreated);
        return Task.CompletedTask;
    }

    public Task OnShuttingDown()
    {
        _eventBus.Unsubscribe<Sales.OrderPlacingEvent>(OnOrderPlacing);
        _eventBus.Unsubscribe<Sales.OrderRejectedEvent>(OnOrderRejected);
        _eventBus.Unsubscribe<Sales.OrderCreatedEvent>(OnOrderCreated);
        return Task.CompletedTask;
    }

    public Task OnShutdown() => Task.CompletedTask;

    // ── Event Handlers ──

    private void OnOrderPlacing(Sales.OrderPlacingEvent e)
    {
        if (e.RejectionReason != null) return;
        lock (_sync)
        {
            if (TryTake(e.ProductId, e.Quantity, out var stock))
                _reserved[e.OrderId] = (e.ProductId, e.Quantity);
            else
                e.Reject($"Insufficient stock for {e.ProductId}. Available: {stock}");
        }
    }

    private void OnOrderRejected(Sales.OrderRejectedEvent e)
    {
        lock (_sync)
            if (_reserved.Remove(e.OrderId, out var r))
                _stock[r.productId] += r.qty;
    }

    private void OnOrderCreated(Sales.OrderCreatedEvent e)
    {
        bool reserved;
        lock (_sync) reserved = _reserved.Remove(e.OrderId);

        if (reserved)
            PublishDeducted(e.ProductId, e.Quantity);
        else
            // Publisher khác không hỏi trước bằng OrderPlacingEvent
            DeductStock([e.ProductId, e.Quantity.ToString()]);
    }
}
