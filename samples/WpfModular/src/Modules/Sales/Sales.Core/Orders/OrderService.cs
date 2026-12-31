using App.Contracts;
using Sales.Contracts;

namespace Sales.Core.Orders;

/// <summary>Internal: bên ngoài chỉ lấy được <see cref="IOrderService"/>, nên không thể bỏ qua <see cref="AuthorizedOrderService"/>.</summary>
internal sealed class OrderService(IOrderRepository repository, IEventPublisher events, TimeProvider clock) : IOrderService
{
    public Task<IReadOnlyList<Order>> GetOrdersAsync(CancellationToken cancellationToken) =>
        repository.GetAllAsync(cancellationToken);

    public Task<Order?> FindAsync(Guid id, CancellationToken cancellationToken) =>
        repository.FindAsync(id, cancellationToken);

    public async Task<SaveOrderResult> PlaceAsync(OrderDraft draft, CancellationToken cancellationToken)
    {
        var errors = OrderRules.Validate(draft);
        if (errors.Count > 0)
            return new SaveOrderResult(null, errors);

        var order = new Order(
            Guid.NewGuid(), draft.Customer.Trim(), draft.Product.Trim(), draft.Quantity, draft.UnitPrice, clock.GetUtcNow());

        await repository.AddAsync(order, cancellationToken).ConfigureAwait(false);

        // Chỉ báo sau khi đã lưu xong.
        events.Publish(new OrderPlaced(order.Id, order.Customer, order.Total));
        return new SaveOrderResult(order, []);
    }

    public async Task<SaveOrderResult> UpdateAsync(Guid id, OrderDraft draft, CancellationToken cancellationToken)
    {
        var errors = OrderRules.Validate(draft);
        if (errors.Count > 0)
            return new SaveOrderResult(null, errors);

        var current = await repository.FindAsync(id, cancellationToken).ConfigureAwait(false)
            ?? throw OrderNotFound(id);

        var updated = current with
        {
            Customer = draft.Customer.Trim(),
            Product = draft.Product.Trim(),
            Quantity = draft.Quantity,
            UnitPrice = draft.UnitPrice,
        };

        // Đơn có thể vừa bị xóa giữa lúc đọc và lúc ghi.
        if (!await repository.UpdateAsync(updated, cancellationToken).ConfigureAwait(false))
            throw OrderNotFound(id);

        return new SaveOrderResult(updated, []);
    }

    private static KeyNotFoundException OrderNotFound(Guid id) => new($"The order {id} does not exist.");
}
