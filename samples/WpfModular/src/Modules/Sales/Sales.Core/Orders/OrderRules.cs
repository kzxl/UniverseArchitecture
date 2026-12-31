namespace Sales.Core.Orders;

/// <param name="Field">Tên property của <see cref="OrderDraft"/> bị lỗi.</param>
public sealed record RuleError(string Field, string Message);

/// <summary>Nơi duy nhất chứa rule của đơn hàng. ViewModel chỉ hiển thị kết quả.</summary>
public static class OrderRules
{
    public const int MaxQuantity = 100_000;
    public const decimal MaxUnitPrice = 1_000_000_000m;

    public static IReadOnlyList<RuleError> Validate(OrderDraft draft)
    {
        var errors = new List<RuleError>();

        if (string.IsNullOrWhiteSpace(draft.Customer))
            errors.Add(new(nameof(OrderDraft.Customer), "Customer is required."));

        if (string.IsNullOrWhiteSpace(draft.Product))
            errors.Add(new(nameof(OrderDraft.Product), "Product is required."));

        if (draft.Quantity is < 1 or > MaxQuantity)
            errors.Add(new(nameof(OrderDraft.Quantity), $"Quantity must be from 1 to {MaxQuantity:N0}."));

        if (draft.UnitPrice is <= 0 or > MaxUnitPrice)
            errors.Add(new(nameof(OrderDraft.UnitPrice), $"Unit price must be above 0 and at most {MaxUnitPrice:N0}."));

        return errors;
    }
}
