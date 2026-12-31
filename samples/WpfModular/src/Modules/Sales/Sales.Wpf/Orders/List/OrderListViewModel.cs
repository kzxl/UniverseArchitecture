using App.Contracts;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Sales.Core.Orders;

namespace Sales.Wpf.Orders;

public sealed partial class OrderListViewModel(IOrderService orders, INavigationService navigation)
    : ObservableObject, IScreen
{
    [ObservableProperty] private IReadOnlyList<Order> _items = [];
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(EditOrderCommand))]
    private Order? _selectedOrder;

    [ObservableProperty] private string? _error;
    [ObservableProperty] private string _status = "";

    public Task OpenAsync() => LoadCommand.ExecuteAsync(null);

    public Task<bool> CanCloseAsync() => Task.FromResult(true);

    public Task CloseAsync()
    {
        LoadCommand.Cancel();
        return LoadCommand.ExecutionTask ?? Task.CompletedTask;
    }

    [RelayCommand(IncludeCancelCommand = true)]
    private async Task LoadAsync(CancellationToken cancellationToken)
    {
        Error = null;
        Status = "Loading...";
        try
        {
            Items = await orders.GetOrdersAsync(cancellationToken);
            Status = Items.Count == 1 ? "1 order" : $"{Items.Count} orders";
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            Status = "Loading was cancelled.";
        }
        catch (Exception ex)
        {
            // Danh sách cũ vẫn còn trên màn hình, người dùng có thể thử lại.
            Status = "";
            Error = $"Could not load the orders. {ex.Message}";
        }
    }

    [RelayCommand]
    private Task NewOrderAsync() => navigation.NavigateAsync<OrderEditViewModel, OrderEditArgs>(OrderEditArgs.New);

    [RelayCommand(CanExecute = nameof(HasSelection))]
    private Task EditOrderAsync() =>
        navigation.NavigateAsync<OrderEditViewModel, OrderEditArgs>(new OrderEditArgs(SelectedOrder!.Id));

    private bool HasSelection => SelectedOrder is not null;
}
