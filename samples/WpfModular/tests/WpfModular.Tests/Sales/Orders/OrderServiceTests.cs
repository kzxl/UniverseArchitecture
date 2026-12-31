using Sales.Contracts;
using Sales.Core.Orders;

namespace WpfModular.Tests.Sales.Orders;

public sealed class OrderServiceTests
{
    [Fact]
    public async Task Invalid_draft_does_not_save_or_publish()
    {
        var repository = new TestOrderRepository();
        var events = new TestEventPublisher();
        var service = new OrderService(repository, events, TimeProvider.System);

        var result = await service.PlaceAsync(new OrderDraft("", "Product", 1, 1m), CancellationToken.None);

        Assert.Null(result.Order);
        Assert.Single(result.Errors);
        Assert.Equal(0, repository.AddCount);
        Assert.Empty(events.Published);
    }

    [Fact]
    public async Task Valid_draft_is_trimmed_stamped_and_published_once_after_save()
    {
        var saved = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var clock = new FixedTimeProvider(new DateTimeOffset(2026, 12, 30, 3, 4, 5, TimeSpan.Zero));
        var repository = new TestOrderRepository
        {
            AddHandler = async (_, _) => await saved.Task
        };
        var events = new TestEventPublisher
        {
            OnPublish = _ => Assert.True(saved.Task.IsCompletedSuccessfully)
        };
        var service = new OrderService(repository, events, clock);

        var pending = service.PlaceAsync(new OrderDraft("  Buyer  ", "  Widget ", 2, 4.5m), CancellationToken.None);
        Assert.Empty(events.Published);
        saved.SetResult();
        var result = await pending;

        var order = Assert.IsType<Order>(result.Order);
        Assert.Equal("Buyer", order.Customer);
        Assert.Equal("Widget", order.Product);
        Assert.Equal(clock.GetUtcNow(), order.PlacedAt);
        Assert.Same(order, Assert.Single(repository.Orders));
        var published = Assert.IsType<OrderPlaced>(Assert.Single(events.Published));
        Assert.Equal(order.Id, published.OrderId);
        Assert.Equal("Buyer", published.Customer);
        Assert.Equal(9m, published.Total);
    }

    [Fact]
    public async Task Repository_failure_does_not_publish()
    {
        var repository = new TestOrderRepository
        {
            AddHandler = (_, _) => Task.FromException(new IOException("save failed"))
        };
        var events = new TestEventPublisher();
        var service = new OrderService(repository, events, TimeProvider.System);

        var exception = await Assert.ThrowsAsync<IOException>(() =>
            service.PlaceAsync(new OrderDraft("Buyer", "Widget", 1, 1m), CancellationToken.None));

        Assert.Equal("save failed", exception.Message);
        Assert.Empty(events.Published);
    }

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    [Fact]
    public async Task Update_changes_the_order_but_keeps_its_id_and_date()
    {
        var original = new Order(Guid.NewGuid(), "Buyer", "Widget", 1, 1m, DateTimeOffset.UnixEpoch);
        var repository = new TestOrderRepository();
        await repository.AddAsync(original, CancellationToken.None);
        var events = new TestEventPublisher();
        var service = new OrderService(repository, events, TimeProvider.System);

        var result = await service.UpdateAsync(original.Id, new OrderDraft(" Other ", "Cable", 3, 2m), CancellationToken.None);

        Assert.Equal(new Order(original.Id, "Other", "Cable", 3, 2m, original.PlacedAt), Assert.Single(repository.Orders));
        Assert.Equal(repository.Orders[0], result.Order);
        Assert.Empty(events.Published); // Sửa đơn không phải là đặt đơn mới.
    }

    [Fact]
    public async Task Invalid_update_does_not_change_the_order()
    {
        var original = new Order(Guid.NewGuid(), "Buyer", "Widget", 1, 1m, DateTimeOffset.UnixEpoch);
        var repository = new TestOrderRepository();
        await repository.AddAsync(original, CancellationToken.None);
        var service = new OrderService(repository, new TestEventPublisher(), TimeProvider.System);

        var result = await service.UpdateAsync(original.Id, new OrderDraft("Buyer", "Widget", 0, 1m), CancellationToken.None);

        Assert.Null(result.Order);
        Assert.Single(result.Errors);
        Assert.Equal(original, Assert.Single(repository.Orders));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Update_of_a_missing_order_fails(bool removedDuringUpdate)
    {
        var repository = new TestOrderRepository { RemoveBeforeUpdate = removedDuringUpdate };
        var id = Guid.NewGuid();
        if (removedDuringUpdate)
            await repository.AddAsync(new Order(id, "Buyer", "Widget", 1, 1m, DateTimeOffset.UnixEpoch), CancellationToken.None);
        var service = new OrderService(repository, new TestEventPublisher(), TimeProvider.System);

        await Assert.ThrowsAsync<KeyNotFoundException>(() =>
            service.UpdateAsync(id, new OrderDraft("Buyer", "Widget", 1, 1m), CancellationToken.None));
    }
}
