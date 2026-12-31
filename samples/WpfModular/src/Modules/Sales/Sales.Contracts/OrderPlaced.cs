namespace Sales.Contracts;

public sealed record OrderPlaced(Guid OrderId, string Customer, decimal Total);
