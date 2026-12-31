using Sales.Core.Orders;

namespace WpfModular.Tests.Sales.Orders;

public sealed class InMemoryOrderRepositoryTests
{
    [Fact]
    public async Task GetAll_returns_newest_first()
    {
        var now = DateTimeOffset.UtcNow;
        var older = MakeOrder(now.AddMinutes(-2));
        var newer = MakeOrder(now);
        var middle = MakeOrder(now.AddMinutes(-1));
        var repository = new InMemoryOrderRepository(TimeSpan.Zero, [older, newer, middle]);

        var orders = await repository.GetAllAsync(CancellationToken.None);

        Assert.Equal(new[] { newer.Id, middle.Id, older.Id }, orders.Select(o => o.Id));
    }

    [Fact]
    public async Task Operations_observe_cancellation()
    {
        var repository = new InMemoryOrderRepository(TimeSpan.Zero, []);
        using var source = new CancellationTokenSource();
        source.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => repository.GetAllAsync(source.Token));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => repository.AddAsync(MakeOrder(DateTimeOffset.UtcNow), source.Token));
    }

    [Fact]
    public async Task Parallel_adds_keep_every_order()
    {
        const int count = 128;
        var repository = new InMemoryOrderRepository(TimeSpan.Zero, []);
        var orders = Enumerable.Range(0, count).Select(i => MakeOrder(DateTimeOffset.UtcNow.AddTicks(i))).ToArray();

        await Task.WhenAll(orders.Select(order => repository.AddAsync(order, CancellationToken.None)));

        Assert.Equal(count, (await repository.GetAllAsync(CancellationToken.None)).Count);
    }

    private static Order MakeOrder(DateTimeOffset placedAt) =>
        new(Guid.NewGuid(), "Buyer", "Widget", 1, 1m, placedAt);

    [Fact]
    public async Task Update_replaces_only_the_matching_order()
    {
        var first = MakeOrder(DateTimeOffset.UtcNow);
        var second = MakeOrder(DateTimeOffset.UtcNow);
        var repository = new InMemoryOrderRepository(TimeSpan.Zero, [first, second]);

        Assert.True(await repository.UpdateAsync(first with { Customer = "Changed" }, CancellationToken.None));
        Assert.False(await repository.UpdateAsync(MakeOrder(DateTimeOffset.UtcNow), CancellationToken.None));

        Assert.Equal("Changed", (await repository.FindAsync(first.Id, CancellationToken.None))?.Customer);
        Assert.Equal(second, await repository.FindAsync(second.Id, CancellationToken.None));
        Assert.Equal(2, (await repository.GetAllAsync(CancellationToken.None)).Count);
    }
}
