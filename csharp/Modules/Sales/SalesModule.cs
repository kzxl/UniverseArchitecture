using UniverseDemo.Core;

namespace UniverseDemo.Modules.Sales;

// ── Events ──

/// <summary>
/// Câu hỏi đồng bộ trước khi nhận đơn: module sở hữu luật liên quan có thể Reject.
/// Module đã giữ tài nguyên cho đơn phải trả lại khi nhận OrderRejectedEvent.
/// Chỉ dùng được với event bus đồng bộ, cùng process.
/// </summary>
public sealed class OrderPlacingEvent
{
    public required string OrderId { get; init; }
    public required string ProductId { get; init; }
    public required int Quantity { get; init; }
    public string? RejectionReason { get; private set; }

    /// <summary>Từ chối đơn. Lý do đầu tiên được giữ lại.</summary>
    public void Reject(string reason) => RejectionReason ??= reason;
}

/// <summary>Đơn bị từ chối (hoặc kiểm tra bị lỗi): không có đơn nào được tạo.</summary>
public sealed class OrderRejectedEvent
{
    public required string OrderId { get; init; }
}

/// <summary>Event khi đơn hàng được tạo — các module khác subscribe để react.</summary>
public sealed class OrderCreatedEvent
{
    public required string OrderId { get; init; }
    public required string ProductId { get; init; }
    public required int Quantity { get; init; }
    public DateTimeOffset CreatedAt { get; init; } = DateTimeOffset.UtcNow;
}

/// <summary>
/// SalesModule — Hỏi các module khác qua OrderPlacingEvent, tạo đơn hàng, publish OrderCreatedEvent.
/// Không có module nào trả lời (ví dụ: không có Inventory) → đơn được nhận.
/// Demo Principle #5: Indirect Communication + #6: Data Sovereignty.
/// SalesModule KHÔNG import InventoryModule — chỉ publish event.
/// </summary>
public sealed class SalesModule : ISecureModule
{
    private static readonly ModulePermissionPolicy Policy = new()
    {
        AllowedPublishes = [nameof(OrderPlacingEvent), nameof(OrderRejectedEvent), nameof(OrderCreatedEvent)],
    };

    /// <summary>Các event mà module này dùng.</summary>
    public ModulePermissionPolicy GetPolicy() => Policy;

    private readonly IEventBus _eventBus;
    private readonly object _sync = new(); // không giữ lock khi publish
    private readonly List<(string orderId, string productId, int qty)> _orders = [];
    private int _orderCounter;

    public SalesModule(IEventBus eventBus) => _eventBus = eventBus;

    public string Name => "sales";
    public string Description => "🛒 Sales order management";
    public IReadOnlyList<string> Commands => ["create-order", "list-orders"];

    public string Execute(string command, string[] args) => command.ToLower() switch
    {
        "create-order" => CreateOrder(args),
        "list-orders" => ListOrders(),
        _ => $"❓ Unknown command: {command}"
    };

    private string CreateOrder(string[] args)
    {
        if (args.Length < 2) return "Error: usage: sales create-order <productId> <quantity>";
        var productId = args[0].ToUpper();
        if (!int.TryParse(args[1], out var qty)) return $"Error: invalid quantity '{args[1]}'";

        if (qty <= 0) return "Error: quantity must be greater than 0";

        var orderId = $"ORD-{Interlocked.Increment(ref _orderCounter):D4}";
        var placing = new OrderPlacingEvent { OrderId = orderId, ProductId = productId, Quantity = qty };
        var accepted = false;
        try
        {
            _eventBus.Publish(placing);
            accepted = placing.RejectionReason == null;
        }
        finally
        {
            if (!accepted) _eventBus.Publish(new OrderRejectedEvent { OrderId = orderId });
        }
        if (!accepted) return $"❌ Order rejected: {placing.RejectionReason}";

        lock (_sync) _orders.Add((orderId, productId, qty));

        // Publish event — InventoryModule và NotifierModule sẽ react
        // SalesModule KHÔNG biết ai sẽ nhận event này (Principle #5)
        _eventBus.Publish(new OrderCreatedEvent
        {
            OrderId = orderId,
            ProductId = productId,
            Quantity = qty
        });

        return $"🛒 Order {orderId} created: {qty}x {productId}";
    }

    private (string orderId, string productId, int qty)[] Snapshot()
    {
        lock (_sync) return _orders.ToArray();
    }

    private string ListOrders()
    {
        var items = Snapshot();
        if (items.Length == 0) return "📭 No orders yet.";
        var lines = items.Select(
            (o, i) => $"  {i + 1}. {o.orderId}: {o.qty}x {o.productId}");
        return string.Join("\n", lines);
    }
}
