using System.Collections;
using System.ComponentModel;
using System.Globalization;
using App.Contracts;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Sales.Core.Orders;

namespace Sales.Wpf.Orders;

/// <summary>
/// Ô số được giữ dạng text: nếu bind thẳng vào int/decimal, text sai sẽ không tới ViewModel
/// và nút Save sẽ lưu giá trị cũ.
/// </summary>
public sealed partial class OrderEditViewModel(
    IOrderService orders, INavigationService navigation, IDialogService dialogs)
    : ObservableObject, IScreen<OrderEditArgs>, INotifyDataErrorInfo
{
    private readonly Dictionary<string, string> _errors = [];
    private Guid? _orderId;
    private bool _isSaving;

    // Giá trị ban đầu của form, để biết người dùng đã sửa gì chưa.
    private (string, string, string, string) _original = ("", "", "1", "");

    [ObservableProperty] private string _customer = "";
    [ObservableProperty] private string _product = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Total))]
    private string _quantity = "1";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Total))]
    private string _unitPrice = "";

    [ObservableProperty] private string? _error;
    [ObservableProperty] private string _title = "New order";

    /// <summary>False khi đơn cần sửa chưa tải xong hoặc không tải được: không cho nhập và lưu đè.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    private bool _isReady = true;

    /// <summary>Null khi số chưa hợp lệ.</summary>
    public decimal? Total
    {
        get
        {
            var parseErrors = new List<RuleError>();
            var draft = ReadDraft(parseErrors);
            var invalid = parseErrors.Concat(OrderRules.Validate(draft))
                .Any(e => e.Field is nameof(Quantity) or nameof(UnitPrice));
            return invalid ? null : draft.Quantity * draft.UnitPrice;
        }
    }

    private bool HasChanges => (Customer, Product, Quantity, UnitPrice) != _original;

    public void Initialize(OrderEditArgs args)
    {
        _orderId = args.OrderId;
        if (_orderId is null)
            return;

        Title = "Edit order";
        IsReady = false;
    }

    public Task OpenAsync() => _orderId is null ? Task.CompletedTask : LoadCommand.ExecuteAsync(null);

    public async Task<bool> CanCloseAsync()
    {
        // Đang lưu thì chờ kết quả, không để người dùng rời đi mà không biết đơn đã lưu hay chưa.
        if (_isSaving)
            return false;

        return !HasChanges || await dialogs.ConfirmAsync("Discard changes", "The order is not saved. Discard your changes?");
    }

    // Không cần chờ việc lưu: CanCloseAsync đã bảo đảm nó xong rồi.
    public Task CloseAsync()
    {
        LoadCommand.Cancel();
        return LoadCommand.ExecutionTask ?? Task.CompletedTask;
    }

    [RelayCommand]
    private async Task LoadAsync(CancellationToken cancellationToken)
    {
        Error = null;
        try
        {
            if (await orders.FindAsync(_orderId!.Value, cancellationToken) is not { } order)
            {
                Error = "The order does not exist any more.";
                return;
            }

            Customer = order.Customer;
            Product = order.Product;
            Quantity = order.Quantity.ToString(CultureInfo.CurrentCulture);
            UnitPrice = order.UnitPrice.ToString(CultureInfo.CurrentCulture);
            _original = (Customer, Product, Quantity, UnitPrice);
            IsReady = true;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Người dùng đã rời màn hình.
        }
        catch (Exception ex)
        {
            Error = $"Could not load the order. {ex.Message}";
        }
    }

    [RelayCommand(CanExecute = nameof(IsReady))]
    private async Task SaveAsync()
    {
        Error = null;

        var parseErrors = new List<RuleError>();
        var draft = ReadDraft(parseErrors);
        if (parseErrors.Count > 0)
        {
            // Lỗi parse thay cho lỗi rule của cùng ô, các ô còn lại vẫn được kiểm tra.
            var others = OrderRules.Validate(draft).Where(e => parseErrors.All(p => p.Field != e.Field));
            SetErrors([.. parseErrors, .. others]);
            return;
        }

        var submitted = (Customer, Product, Quantity, UnitPrice);
        var saved = false;
        _isSaving = true;
        try
        {
            var result = _orderId is { } id
                ? await orders.UpdateAsync(id, draft, CancellationToken.None)
                : await orders.PlaceAsync(draft, CancellationToken.None);
            SetErrors(result.Errors);
            if (result.Order is { } order)
            {
                // Từ đây là đơn đã có: nếu không rời được màn hình, lưu lần nữa phải là sửa, không tạo đơn trùng.
                _orderId = order.Id;
                _original = submitted;
                Title = "Edit order";
                saved = true;
            }
        }
        catch (Exception ex)
        {
            Error = $"Could not save the order. {ex.Message}";
        }
        finally
        {
            _isSaving = false;
        }

        if (saved)
            await navigation.NavigateAsync<OrderListViewModel>();
    }

    [RelayCommand]
    private Task CancelAsync() => navigation.NavigateAsync<OrderListViewModel>();

    private OrderDraft ReadDraft(List<RuleError> parseErrors)
    {
        // Không nhận dấu phân cách hàng nghìn: "1.5" trong vi-VN sẽ bị đọc thành 15.
        if (!int.TryParse(Quantity, NumberStyles.Integer, CultureInfo.CurrentCulture, out var quantity))
            parseErrors.Add(new(nameof(Quantity), "Enter a whole number."));

        const NumberStyles decimalStyle = NumberStyles.Integer | NumberStyles.AllowDecimalPoint;
        if (!decimal.TryParse(UnitPrice, decimalStyle, CultureInfo.CurrentCulture, out var unitPrice))
            parseErrors.Add(new(nameof(UnitPrice), "Enter a number without thousands separators."));

        return new OrderDraft(Customer, Product, quantity, unitPrice);
    }

    // ═══════════════ INotifyDataErrorInfo ═══════════════

    public bool HasErrors => _errors.Count > 0;

    public event EventHandler<DataErrorsChangedEventArgs>? ErrorsChanged;

    public IEnumerable GetErrors(string? propertyName) =>
        string.IsNullOrEmpty(propertyName) ? _errors.Values.ToArray()
        : _errors.TryGetValue(propertyName, out var message) ? new[] { message }
        : Array.Empty<string>();

    /// <summary>Tên field của <see cref="OrderDraft"/> trùng với tên property của ViewModel này.</summary>
    private void SetErrors(IReadOnlyList<RuleError> errors)
    {
        var changed = _errors.Keys.Union(errors.Select(e => e.Field)).ToArray();

        _errors.Clear();
        foreach (var error in errors)
            _errors.TryAdd(error.Field, error.Message);

        foreach (var field in changed)
            ErrorsChanged?.Invoke(this, new(field));
    }

    protected override void OnPropertyChanged(PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);

        // Sửa ô nào thì xóa lỗi của ô đó.
        if (e.PropertyName is { } name && _errors.Remove(name))
            ErrorsChanged?.Invoke(this, new(name));
    }
}
