using System.Globalization;
using Sales.Core.Orders;
using Sales.Wpf.Orders;

namespace WpfModular.Tests.Sales.Orders;

public sealed class OrderEditViewModelTests
{
    [Fact]
    public async Task Invalid_number_sets_field_error_without_calling_service()
    {
        var service = new TestOrderService();
        var viewModel = CreateViewModel(service);
        viewModel.Customer = "Buyer";
        viewModel.Product = "Widget";
        viewModel.Quantity = "not a number";
        viewModel.UnitPrice = "2";

        await viewModel.SaveCommand.ExecuteAsync(null);

        Assert.True(viewModel.HasErrors);
        Assert.NotEmpty(viewModel.GetErrors(nameof(viewModel.Quantity)));
        Assert.Empty(viewModel.GetErrors(nameof(viewModel.UnitPrice)));
        Assert.Equal(0, service.PlaceCount);
    }

    [Fact]
    public async Task Number_parse_error_and_other_fields_are_validated_together()
    {
        var viewModel = CreateViewModel(new TestOrderService());
        viewModel.Customer = " ";
        viewModel.Product = "";
        viewModel.Quantity = "bad";
        viewModel.UnitPrice = "0";

        await viewModel.SaveCommand.ExecuteAsync(null);

        Assert.NotEmpty(viewModel.GetErrors(nameof(viewModel.Customer)));
        Assert.NotEmpty(viewModel.GetErrors(nameof(viewModel.Product)));
        Assert.NotEmpty(viewModel.GetErrors(nameof(viewModel.Quantity)));
        Assert.NotEmpty(viewModel.GetErrors(nameof(viewModel.UnitPrice)));
    }

    [Fact]
    public async Task Editing_a_field_clears_only_its_error_and_raises_event()
    {
        var viewModel = CreateViewModel(new TestOrderService());
        viewModel.Quantity = "bad";
        viewModel.UnitPrice = "bad";
        await viewModel.SaveCommand.ExecuteAsync(null);
        var changed = new List<string?>();
        viewModel.ErrorsChanged += (_, args) => changed.Add(args.PropertyName);

        viewModel.Quantity = "4";

        Assert.Empty(viewModel.GetErrors(nameof(viewModel.Quantity)));
        Assert.NotEmpty(viewModel.GetErrors(nameof(viewModel.UnitPrice)));
        Assert.Contains(nameof(viewModel.Quantity), changed);
        Assert.DoesNotContain(nameof(viewModel.UnitPrice), changed);
    }

    [Fact]
    public void Total_is_null_while_a_number_is_invalid()
    {
        var viewModel = CreateViewModel(new TestOrderService());
        viewModel.Quantity = "bad";
        viewModel.UnitPrice = "2";

        Assert.Null(viewModel.Total);

        viewModel.Quantity = "3";
        Assert.Equal(6m, viewModel.Total);
    }

    [Fact]
    public async Task Parsing_uses_vi_vn_decimal_separator_without_thousands_separator()
    {
        var previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("vi-VN");
            var service = new TestOrderService
            {
                PlaceHandler = (draft, _) => Task.FromResult(new SaveOrderResult(
                    new Order(Guid.NewGuid(), draft.Customer, draft.Product, draft.Quantity, draft.UnitPrice, DateTimeOffset.UtcNow), []))
            };
            var viewModel = CreateViewModel(service);
            viewModel.Customer = "Buyer";
            viewModel.Product = "Widget";
            viewModel.Quantity = "1";
            viewModel.UnitPrice = "1.5";

            await viewModel.SaveCommand.ExecuteAsync(null);

            Assert.Equal(0, service.PlaceCount);
            Assert.NotEmpty(viewModel.GetErrors(nameof(viewModel.UnitPrice)));
            Assert.Null(viewModel.Total);

            viewModel.UnitPrice = "1,5";
            await viewModel.SaveCommand.ExecuteAsync(null);

            Assert.Equal(1, service.PlaceCount);
            Assert.Equal(1.5m, service.LastDraft?.UnitPrice);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Fact]
    public async Task Success_navigates_to_order_list_once()
    {
        var service = new TestOrderService
        {
            PlaceHandler = (draft, _) => Task.FromResult(new SaveOrderResult(
                new Order(Guid.NewGuid(), draft.Customer, draft.Product, draft.Quantity, draft.UnitPrice, DateTimeOffset.UtcNow), []))
        };
        var navigation = new TestNavigationService();
        var viewModel = CreateViewModel(service, navigation);
        FillValid(viewModel);

        await viewModel.SaveCommand.ExecuteAsync(null);

        Assert.Equal(new[] { typeof(OrderListViewModel) }, navigation.Destinations);
    }

    [Fact]
    public async Task Failure_shows_error_stays_and_keeps_input()
    {
        var service = new TestOrderService
        {
            PlaceHandler = (_, _) => Task.FromException<SaveOrderResult>(new IOException("offline"))
        };
        var navigation = new TestNavigationService();
        var viewModel = CreateViewModel(service, navigation);
        FillValid(viewModel);

        await viewModel.SaveCommand.ExecuteAsync(null);

        Assert.Equal("Could not save the order. offline", viewModel.Error);
        Assert.Equal("Buyer", viewModel.Customer);
        Assert.Equal("Widget", viewModel.Product);
        Assert.Equal("2", viewModel.Quantity);
        Assert.Equal("3", viewModel.UnitPrice);
        Assert.Empty(navigation.Destinations);
    }

    [Fact]
    public async Task Can_close_is_immediate_when_untouched_and_asks_when_dirty()
    {
        var dialogs = new TestDialogService { ConfirmResult = false };
        var viewModel = CreateViewModel(new TestOrderService(), dialogs: dialogs);

        Assert.True(await viewModel.CanCloseAsync());
        Assert.Equal(0, dialogs.ConfirmCount);

        viewModel.Customer = "Buyer";
        Assert.False(await viewModel.CanCloseAsync());
        Assert.Equal(1, dialogs.ConfirmCount);
    }

    [Fact]
    public async Task Can_close_is_false_while_saving_and_true_after_success()
    {
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var finishSave = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var service = new TestOrderService
        {
            PlaceHandler = async (draft, _) =>
            {
                started.SetResult();
                await finishSave.Task;
                return new SaveOrderResult(
                    new Order(Guid.NewGuid(), draft.Customer, draft.Product, draft.Quantity, draft.UnitPrice, DateTimeOffset.UtcNow), []);
            }
        };
        var viewModel = CreateViewModel(service);
        FillValid(viewModel);

        var save = viewModel.SaveCommand.ExecuteAsync(null);
        await started.Task;
        Assert.False(await viewModel.CanCloseAsync());

        finishSave.SetResult();
        await save;
        Assert.True(await viewModel.CanCloseAsync());
    }

    [Theory]
    [InlineData("en-US")]
    [InlineData("vi-VN")]
    public async Task Existing_order_is_loaded_and_saved_as_an_update(string culture)
    {
        var previous = CultureInfo.CurrentCulture;
        try
        {
            // Giá phải đi một vòng số -> text -> số mà không đổi, với dấu thập phân của mọi culture.
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
            var order = MakeOrder(unitPrice: 12345.5m);
            var service = new TestOrderService { FindHandler = (_, _) => Task.FromResult<Order?>(order) };
            var dialogs = new TestDialogService();
            var navigation = new TestNavigationService();
            var viewModel = CreateViewModel(service, navigation, dialogs);

            viewModel.Initialize(new OrderEditArgs(order.Id));
            Assert.False(viewModel.SaveCommand.CanExecute(null));
            await viewModel.OpenAsync();

            Assert.Equal("Edit order", viewModel.Title);
            Assert.Equal(order.Customer, viewModel.Customer);
            Assert.True(viewModel.SaveCommand.CanExecute(null));
            Assert.True(await viewModel.CanCloseAsync()); // Chưa sửa gì thì không hỏi.
            Assert.Equal(0, dialogs.ConfirmCount);

            viewModel.Customer = "Changed";
            Assert.False(await viewModel.CanCloseAsync());
            await viewModel.SaveCommand.ExecuteAsync(null);

            var update = Assert.Single(service.Updates);
            Assert.Equal(order.Id, update.Id);
            Assert.Equal(new OrderDraft("Changed", order.Product, order.Quantity, 12345.5m), update.Draft);
            Assert.Equal(0, service.PlaceCount);
            Assert.Equal(typeof(OrderListViewModel), Assert.Single(navigation.Destinations));
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Fact]
    public async Task Saved_order_that_stays_open_is_edited_and_not_created_twice()
    {
        var id = Guid.NewGuid();
        var service = new TestOrderService
        {
            PlaceHandler = (draft, _) => Task.FromResult(new SaveOrderResult(
                new Order(id, draft.Customer, draft.Product, draft.Quantity, draft.UnitPrice, DateTimeOffset.UtcNow), []))
        };
        var dialogs = new TestDialogService { ConfirmResult = false };
        var viewModel = CreateViewModel(service, new TestNavigationService { Result = false }, dialogs);
        FillValid(viewModel);

        // Lưu xong nhưng không rời được màn hình.
        await viewModel.SaveCommand.ExecuteAsync(null);
        Assert.True(await viewModel.CanCloseAsync());

        viewModel.Customer = "Changed";
        Assert.False(await viewModel.CanCloseAsync());
        Assert.Equal(1, dialogs.ConfirmCount);

        await viewModel.SaveCommand.ExecuteAsync(null);
        Assert.Equal(1, service.PlaceCount);
        Assert.Equal(id, Assert.Single(service.Updates).Id);
    }

    [Fact]
    public async Task Input_typed_while_saving_is_not_lost_silently()
    {
        var finishSave = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var service = new TestOrderService
        {
            PlaceHandler = async (draft, _) =>
            {
                await finishSave.Task;
                return new SaveOrderResult(
                    new Order(Guid.NewGuid(), draft.Customer, draft.Product, draft.Quantity, draft.UnitPrice, DateTimeOffset.UtcNow), []);
            }
        };
        var dialogs = new TestDialogService { ConfirmResult = false };
        var viewModel = CreateViewModel(service, dialogs: dialogs);
        FillValid(viewModel);

        var save = viewModel.SaveCommand.ExecuteAsync(null);
        viewModel.Customer = "Typed later";
        finishSave.SetResult();
        await save;

        Assert.False(await viewModel.CanCloseAsync());
        Assert.Equal(1, dialogs.ConfirmCount);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Order_that_cannot_be_loaded_cannot_be_saved(bool throws)
    {
        var service = new TestOrderService
        {
            FindHandler = (_, _) => throws ? Task.FromException<Order?>(new IOException("offline")) : Task.FromResult<Order?>(null)
        };
        var viewModel = CreateViewModel(service);
        viewModel.Initialize(new OrderEditArgs(Guid.NewGuid()));

        await viewModel.OpenAsync();

        Assert.NotNull(viewModel.Error);
        Assert.False(viewModel.IsReady);
        Assert.False(viewModel.SaveCommand.CanExecute(null));
        Assert.True(await viewModel.CanCloseAsync());
    }

    [Fact]
    public async Task Close_cancels_a_running_load_and_waits_for_it()
    {
        var cancelled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var stop = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var service = new TestOrderService
        {
            FindHandler = async (_, token) =>
            {
                using var registration = token.Register(() => cancelled.TrySetResult());
                await stop.Task;
                throw new OperationCanceledException(token);
            }
        };
        var viewModel = CreateViewModel(service);
        viewModel.Initialize(new OrderEditArgs(Guid.NewGuid()));
        var open = viewModel.OpenAsync();

        var close = viewModel.CloseAsync();
        await cancelled.Task;
        Assert.False(close.IsCompleted);

        stop.SetResult();
        await close;
        await open;
        Assert.Null(viewModel.Error);
    }

    private static Order MakeOrder(decimal unitPrice) =>
        new(Guid.NewGuid(), "Buyer", "Widget", 2, unitPrice, DateTimeOffset.UtcNow);

    private static OrderEditViewModel CreateViewModel(
        TestOrderService service,
        TestNavigationService? navigation = null,
        TestDialogService? dialogs = null) =>
        new(service, navigation ?? new TestNavigationService(), dialogs ?? new TestDialogService());

    private static void FillValid(OrderEditViewModel viewModel)
    {
        viewModel.Customer = "Buyer";
        viewModel.Product = "Widget";
        viewModel.Quantity = "2";
        viewModel.UnitPrice = "3";
    }
}
