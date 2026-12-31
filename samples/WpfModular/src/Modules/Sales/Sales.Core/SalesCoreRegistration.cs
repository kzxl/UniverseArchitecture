using App.Contracts;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Sales.Core.Orders;

namespace Sales.Core;

public static class SalesCoreRegistration
{
    public static IServiceCollection AddSalesCore(this IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<IOrderRepository>(sp => new InMemoryOrderRepository(
            TimeSpan.FromMilliseconds(600), DemoOrders(sp.GetRequiredService<TimeProvider>().GetUtcNow())));

        services.AddScoped<OrderService>();
        services.AddScoped<IOrderService>(sp => new AuthorizedOrderService(
            sp.GetRequiredService<OrderService>(), sp.GetRequiredService<ICurrentUser>()));

        return services;
    }

    private static Order[] DemoOrders(DateTimeOffset now) =>
    [
        new(Guid.NewGuid(), "An Phat Store", "Keyboard", 12, 450_000m, now.AddDays(-2)),
        new(Guid.NewGuid(), "Minh Long Trading", "Monitor 27\"", 4, 5_200_000m, now.AddDays(-1)),
        new(Guid.NewGuid(), "Binh Minh School", "Mouse", 40, 180_000m, now.AddHours(-3)),
    ];
}
