using App.Contracts;
using Microsoft.Extensions.DependencyInjection;
using Sales.Core;
using Sales.Wpf.Orders;

namespace Sales.Wpf;

public sealed class SalesModule : IDesktopModule
{
    public string Name => "Sales";

    public IReadOnlyList<NavItem> Navigation { get; } =
    [
        NavItem.For<OrderListViewModel>("Orders", 100),
        NavItem.For<OrderEditViewModel, OrderEditArgs>("New order", 110, OrderEditArgs.New),
    ];

    public IReadOnlyList<Uri> ViewResources { get; } =
        [new("/Sales.Wpf;component/SalesViews.xaml", UriKind.Relative)];

    public void Register(IServiceCollection services)
    {
        services.AddSalesCore();
        services.AddScoped<OrderListViewModel>();
        services.AddScoped<OrderEditViewModel>();
    }
}
