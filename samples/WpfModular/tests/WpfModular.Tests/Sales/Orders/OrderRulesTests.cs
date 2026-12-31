using Sales.Core.Orders;

namespace WpfModular.Tests.Sales.Orders;

public sealed class OrderRulesTests
{
    [Theory]
    [InlineData(0, 1)]
    [InlineData(1, 0)]
    [InlineData(100000, 0)]
    [InlineData(100001, 1)]
    public void Validate_checks_quantity_boundaries(int quantity, int expectedErrors)
    {
        var errors = OrderRules.Validate(new OrderDraft("Customer", "Product", quantity, 1m));

        Assert.Equal(expectedErrors, errors.Count);
        Assert.Equal(expectedErrors == 0, errors.All(e => e.Field != nameof(OrderDraft.Quantity)));
    }

    [Theory]
    [InlineData("0", 0, 1)]
    [InlineData("0.01", 0.01, 0)]
    [InlineData("1000000000", 1000000000, 0)]
    [InlineData("1000000000.01", 1000000000.01, 1)]
    public void Validate_checks_unit_price_boundaries(string _, decimal price, int expectedErrors)
    {
        var errors = OrderRules.Validate(new OrderDraft("Customer", "Product", 1, price));

        Assert.Equal(expectedErrors, errors.Count);
        Assert.Equal(expectedErrors == 0, errors.All(e => e.Field != nameof(OrderDraft.UnitPrice)));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Validate_rejects_blank_customer_and_product(string value)
    {
        var errors = OrderRules.Validate(new OrderDraft(value, value, 1, 1m));

        Assert.Equal(new[] { nameof(OrderDraft.Customer), nameof(OrderDraft.Product) }, errors.Select(e => e.Field));
    }

    [Fact]
    public void Validate_returns_all_errors_together()
    {
        var errors = OrderRules.Validate(new OrderDraft(" ", "", 0, 0m));

        Assert.Equal(
            new[] { nameof(OrderDraft.Customer), nameof(OrderDraft.Product), nameof(OrderDraft.Quantity), nameof(OrderDraft.UnitPrice) },
            errors.Select(e => e.Field));
    }
}
