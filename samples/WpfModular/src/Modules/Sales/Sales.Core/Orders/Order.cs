namespace Sales.Core.Orders;

public sealed record Order(
    Guid Id,
    string Customer,
    string Product,
    int Quantity,
    decimal UnitPrice,
    DateTimeOffset PlacedAt)
{
    public decimal Total => Quantity * UnitPrice;
}

/// <summary>Dữ liệu người dùng nhập, chưa qua kiểm tra.</summary>
public sealed record OrderDraft(string Customer, string Product, int Quantity, decimal UnitPrice);
