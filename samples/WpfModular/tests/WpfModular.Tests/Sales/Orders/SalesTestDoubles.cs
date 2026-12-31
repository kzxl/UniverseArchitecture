using App.Contracts;
using Sales.Core.Orders;

namespace WpfModular.Tests.Sales.Orders;

internal sealed class TestOrderRepository : IOrderRepository
{
    private readonly List<Order> _orders = [];

    public Func<Order, CancellationToken, Task>? AddHandler { get; set; }
    public Func<CancellationToken, Task<IReadOnlyList<Order>>>? GetHandler { get; set; }
    public int AddCount { get; private set; }
    public IReadOnlyList<Order> Orders => _orders;

    public Task<IReadOnlyList<Order>> GetAllAsync(CancellationToken cancellationToken) =>
        GetHandler?.Invoke(cancellationToken) ?? Task.FromResult<IReadOnlyList<Order>>(_orders.ToArray());

    public Task<Order?> FindAsync(Guid id, CancellationToken cancellationToken) =>
        Task.FromResult(_orders.Find(o => o.Id == id));

    /// <summary>True để giả lập đơn bị xóa giữa lúc đọc và lúc ghi.</summary>
    public bool RemoveBeforeUpdate { get; set; }

    public Task<bool> UpdateAsync(Order order, CancellationToken cancellationToken)
    {
        if (RemoveBeforeUpdate)
            _orders.Clear();

        var index = _orders.FindIndex(o => o.Id == order.Id);
        if (index >= 0)
            _orders[index] = order;
        return Task.FromResult(index >= 0);
    }

    public async Task AddAsync(Order order, CancellationToken cancellationToken)
    {
        AddCount++;
        if (AddHandler is not null)
            await AddHandler(order, cancellationToken);
        _orders.Add(order);
    }
}

internal sealed class TestEventPublisher : IEventPublisher
{
    public List<object> Published { get; } = [];
    public Action<object>? OnPublish { get; set; }

    public void Publish<TEvent>(TEvent @event) where TEvent : class
    {
        Published.Add(@event);
        OnPublish?.Invoke(@event);
    }
}

internal sealed class TestCurrentUser : ICurrentUser
{
    private readonly HashSet<string> _permissions;

    public TestCurrentUser(params string[] permissions) => _permissions = [.. permissions];
    public string Name => "Test user";
    public bool HasPermission(string permission) => _permissions.Contains(permission);
}

internal sealed class TestOrderService : IOrderService
{
    public Func<OrderDraft, CancellationToken, Task<SaveOrderResult>>? PlaceHandler { get; set; }
    public Func<CancellationToken, Task<IReadOnlyList<Order>>>? GetHandler { get; set; }
    public int PlaceCount { get; private set; }
    public int GetCount { get; private set; }
    public OrderDraft? LastDraft { get; private set; }

    public Task<IReadOnlyList<Order>> GetOrdersAsync(CancellationToken cancellationToken)
    {
        GetCount++;
        return GetHandler?.Invoke(cancellationToken) ?? Task.FromResult<IReadOnlyList<Order>>([]);
    }

    public Func<Guid, CancellationToken, Task<Order?>>? FindHandler { get; set; }
    public int FindCount { get; private set; }
    public List<(Guid Id, OrderDraft Draft)> Updates { get; } = [];

    public Task<Order?> FindAsync(Guid id, CancellationToken cancellationToken)
    {
        FindCount++;
        return FindHandler?.Invoke(id, cancellationToken) ?? Task.FromResult<Order?>(null);
    }

    public Task<SaveOrderResult> UpdateAsync(Guid id, OrderDraft draft, CancellationToken cancellationToken)
    {
        Updates.Add((id, draft));
        return Task.FromResult(new SaveOrderResult(
            new Order(id, draft.Customer, draft.Product, draft.Quantity, draft.UnitPrice, DateTimeOffset.UtcNow), []));
    }

    public Task<SaveOrderResult> PlaceAsync(OrderDraft draft, CancellationToken cancellationToken)
    {
        PlaceCount++;
        LastDraft = draft;
        return PlaceHandler?.Invoke(draft, cancellationToken)
            ?? Task.FromResult(new SaveOrderResult(null, []));
    }
}

internal sealed class TestNavigationService : INavigationService
{
    public List<Type> Destinations { get; } = [];
    public bool Result { get; set; } = true;

    public object? LastArgs { get; private set; }

    public Task<bool> NavigateAsync<TScreen>() where TScreen : IScreen => Record(typeof(TScreen), null);

    public Task<bool> NavigateAsync<TScreen, TArgs>(TArgs args)
        where TScreen : IScreen<TArgs>
        where TArgs : notnull => Record(typeof(TScreen), args);

    private Task<bool> Record(Type screenType, object? args)
    {
        Destinations.Add(screenType);
        LastArgs = args;
        return Task.FromResult(Result);
    }
}

internal sealed class TestDialogService : IDialogService
{
    public int ConfirmCount { get; private set; }
    public bool ConfirmResult { get; set; }

    public Task<bool> ConfirmAsync(string title, string message)
    {
        ConfirmCount++;
        return Task.FromResult(ConfirmResult);
    }

    public Task ShowErrorAsync(string title, string message) => Task.CompletedTask;
}
