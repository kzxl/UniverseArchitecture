using App.Contracts;

namespace Sales.Core.Orders;

/// <summary>
/// Decorator kiểm tra quyền, giữ vai trò của middleware: service bên trong không biết gì về quyền.
/// Logging hoặc đo thời gian cũng thêm theo cách này.
/// </summary>
internal sealed class AuthorizedOrderService(IOrderService inner, ICurrentUser user) : IOrderService
{
    public Task<IReadOnlyList<Order>> GetOrdersAsync(CancellationToken cancellationToken)
    {
        Demand(SalesPermissions.ReadOrders);
        return inner.GetOrdersAsync(cancellationToken);
    }

    public Task<Order?> FindAsync(Guid id, CancellationToken cancellationToken)
    {
        Demand(SalesPermissions.ReadOrders);
        return inner.FindAsync(id, cancellationToken);
    }

    public Task<SaveOrderResult> PlaceAsync(OrderDraft draft, CancellationToken cancellationToken)
    {
        Demand(SalesPermissions.CreateOrders);
        return inner.PlaceAsync(draft, cancellationToken);
    }

    public Task<SaveOrderResult> UpdateAsync(Guid id, OrderDraft draft, CancellationToken cancellationToken)
    {
        Demand(SalesPermissions.EditOrders);
        return inner.UpdateAsync(id, draft, cancellationToken);
    }

    private void Demand(string permission)
    {
        if (!user.HasPermission(permission))
            throw new UnauthorizedAccessException($"You do not have the permission '{permission}'.");
    }
}
