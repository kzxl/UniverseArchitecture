namespace Sales.Core.Orders;

public interface IOrderService
{
    /// <summary>Đơn mới nhất đứng trước.</summary>
    /// <exception cref="UnauthorizedAccessException">Thiếu <see cref="SalesPermissions.ReadOrders"/>.</exception>
    Task<IReadOnlyList<Order>> GetOrdersAsync(CancellationToken cancellationToken);

    /// <returns>Null nếu đơn không tồn tại.</returns>
    /// <exception cref="UnauthorizedAccessException">Thiếu <see cref="SalesPermissions.ReadOrders"/>.</exception>
    Task<Order?> FindAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Kiểm tra rule rồi lưu. Vi phạm rule là kết quả bình thường, không phải exception.</summary>
    /// <exception cref="UnauthorizedAccessException">Thiếu <see cref="SalesPermissions.CreateOrders"/>.</exception>
    Task<SaveOrderResult> PlaceAsync(OrderDraft draft, CancellationToken cancellationToken);

    /// <summary>Kiểm tra rule rồi sửa đơn. Id và ngày đặt giữ nguyên.</summary>
    /// <exception cref="KeyNotFoundException">Đơn không tồn tại.</exception>
    /// <exception cref="UnauthorizedAccessException">Thiếu <see cref="SalesPermissions.EditOrders"/>.</exception>
    Task<SaveOrderResult> UpdateAsync(Guid id, OrderDraft draft, CancellationToken cancellationToken);
}

/// <param name="Order">Null khi vi phạm rule.</param>
public sealed record SaveOrderResult(Order? Order, IReadOnlyList<RuleError> Errors);

public static class SalesPermissions
{
    public const string ReadOrders = "sales.orders.read";
    public const string CreateOrders = "sales.orders.create";
    public const string EditOrders = "sales.orders.edit";
}
