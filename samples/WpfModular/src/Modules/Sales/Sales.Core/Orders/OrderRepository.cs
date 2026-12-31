namespace Sales.Core.Orders;

internal interface IOrderRepository
{
    Task<IReadOnlyList<Order>> GetAllAsync(CancellationToken cancellationToken);

    Task<Order?> FindAsync(Guid id, CancellationToken cancellationToken);

    Task AddAsync(Order order, CancellationToken cancellationToken);

    /// <summary>Trả false nếu đơn không còn.</summary>
    Task<bool> UpdateAsync(Order order, CancellationToken cancellationToken);
}

/// <summary>
/// Dữ liệu mẫu trong bộ nhớ, mất khi đóng app. Khi có database thật, thay bằng repository scoped dùng DbContext.
/// </summary>
/// <param name="latency">Độ trễ giả lập I/O, để thấy trạng thái đang tải và nút Cancel.</param>
internal sealed class InMemoryOrderRepository(TimeSpan latency, IEnumerable<Order> seed) : IOrderRepository
{
    private readonly Lock _gate = new();
    private readonly List<Order> _orders = [.. seed];

    public async Task<IReadOnlyList<Order>> GetAllAsync(CancellationToken cancellationToken)
    {
        await Task.Delay(latency, cancellationToken).ConfigureAwait(false);
        lock (_gate)
            return [.. _orders.OrderByDescending(o => o.PlacedAt)];
    }

    public async Task<Order?> FindAsync(Guid id, CancellationToken cancellationToken)
    {
        await Task.Delay(latency, cancellationToken).ConfigureAwait(false);
        lock (_gate)
            return _orders.Find(o => o.Id == id);
    }

    public async Task AddAsync(Order order, CancellationToken cancellationToken)
    {
        await Task.Delay(latency, cancellationToken).ConfigureAwait(false);
        lock (_gate)
            _orders.Add(order);
    }

    public async Task<bool> UpdateAsync(Order order, CancellationToken cancellationToken)
    {
        await Task.Delay(latency, cancellationToken).ConfigureAwait(false);
        lock (_gate)
        {
            var index = _orders.FindIndex(o => o.Id == order.Id);
            if (index < 0)
                return false;

            _orders[index] = order;
            return true;
        }
    }
}
