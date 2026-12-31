namespace Sales.Wpf.Orders;

/// <param name="OrderId">Null để tạo đơn mới.</param>
public sealed record OrderEditArgs(Guid? OrderId)
{
    public static OrderEditArgs New { get; } = new((Guid?)null);
}
