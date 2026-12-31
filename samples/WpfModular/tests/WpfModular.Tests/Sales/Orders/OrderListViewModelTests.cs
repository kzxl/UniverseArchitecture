using Sales.Core.Orders;
using Sales.Wpf.Orders;

namespace WpfModular.Tests.Sales.Orders;

public sealed class OrderListViewModelTests
{
    [Fact]
    public async Task Load_success_replaces_items_and_updates_status()
    {
        var expected = new[] { MakeOrder() };
        var service = new TestOrderService
        {
            GetHandler = _ => Task.FromResult<IReadOnlyList<Order>>(expected)
        };
        var viewModel = new OrderListViewModel(service, new TestNavigationService());

        await viewModel.LoadCommand.ExecuteAsync(null);

        Assert.Same(expected, viewModel.Items);
        Assert.Equal("1 order", viewModel.Status);
        Assert.Null(viewModel.Error);
    }

    [Fact]
    public async Task Load_failure_sets_error_and_keeps_previous_items()
    {
        var previous = new[] { MakeOrder() };
        var service = new TestOrderService
        {
            GetHandler = _ => Task.FromException<IReadOnlyList<Order>>(new IOException("offline"))
        };
        var viewModel = new OrderListViewModel(service, new TestNavigationService()) { Items = previous };

        await viewModel.LoadCommand.ExecuteAsync(null);

        Assert.Same(previous, viewModel.Items);
        Assert.Equal("Could not load the orders. offline", viewModel.Error);
        Assert.Equal("", viewModel.Status);
    }

    [Fact]
    public async Task Load_cancel_command_cancels_current_load()
    {
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var observedCancellation = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var service = new TestOrderService
        {
            GetHandler = async token =>
            {
                started.SetResult();
                using var registration = token.Register(() => observedCancellation.TrySetResult());
                await observedCancellation.Task;
                throw new OperationCanceledException(token);
            }
        };
        var viewModel = new OrderListViewModel(service, new TestNavigationService());

        var load = viewModel.LoadCommand.ExecuteAsync(null);
        await started.Task;
        viewModel.LoadCancelCommand.Execute(null);
        await load;

        Assert.True(observedCancellation.Task.IsCompletedSuccessfully);
        Assert.Equal("Loading was cancelled.", viewModel.Status);
        Assert.Null(viewModel.Error);
    }

    [Fact]
    public async Task Close_cancels_running_load_and_waits_for_it_to_stop()
    {
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var cancellationSeen = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var stopLoad = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var service = new TestOrderService
        {
            GetHandler = async token =>
            {
                started.SetResult();
                using var registration = token.Register(() => cancellationSeen.TrySetResult());
                await stopLoad.Task;
                throw new OperationCanceledException(token);
            }
        };
        var viewModel = new OrderListViewModel(service, new TestNavigationService());

        var load = viewModel.LoadCommand.ExecuteAsync(null);
        await started.Task;
        var close = viewModel.CloseAsync();
        await cancellationSeen.Task;
        Assert.False(close.IsCompleted);

        stopLoad.SetResult();
        await close;
        await load;
        Assert.Equal("Loading was cancelled.", viewModel.Status);
    }

    private static Order MakeOrder() => new(Guid.NewGuid(), "Buyer", "Widget", 1, 1m, DateTimeOffset.UtcNow);

    [Fact]
    public async Task Edit_opens_the_selected_order_and_needs_a_selection()
    {
        var navigation = new TestNavigationService();
        var viewModel = new OrderListViewModel(new TestOrderService(), navigation);
        Assert.False(viewModel.EditOrderCommand.CanExecute(null));

        var order = MakeOrder();
        viewModel.SelectedOrder = order;
        Assert.True(viewModel.EditOrderCommand.CanExecute(null));
        await viewModel.EditOrderCommand.ExecuteAsync(null);

        Assert.Equal(typeof(OrderEditViewModel), Assert.Single(navigation.Destinations));
        Assert.Equal(new OrderEditArgs(order.Id), navigation.LastArgs);
    }
}
