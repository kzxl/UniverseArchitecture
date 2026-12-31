using App.Contracts;
using Microsoft.Extensions.DependencyInjection;
using Sales.Core;
using Sales.Core.Orders;

namespace WpfModular.Tests.Sales.Orders;

public sealed class AuthorizedOrderServiceTests
{
    [Fact]
    public async Task Missing_read_permission_rejects_without_calling_inner_service()
    {
        var inner = new TestOrderService();
        var service = new AuthorizedOrderService(inner, new TestCurrentUser());

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.GetOrdersAsync(CancellationToken.None));

        Assert.Equal(0, inner.GetCount);
    }

    [Fact]
    public async Task Missing_create_permission_rejects_without_calling_inner_service()
    {
        var inner = new TestOrderService();
        var service = new AuthorizedOrderService(inner, new TestCurrentUser());

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            service.PlaceAsync(new OrderDraft("Buyer", "Widget", 1, 1m), CancellationToken.None));

        Assert.Equal(0, inner.PlaceCount);
    }

    [Fact]
    public async Task Registration_resolves_the_authorized_service()
    {
        var services = new ServiceCollection();
        services.AddSingleton<ICurrentUser>(new TestCurrentUser(SalesPermissions.ReadOrders));
        services.AddSingleton<IEventPublisher>(new TestEventPublisher());
        services.AddSalesCore();
        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();

        var service = scope.ServiceProvider.GetRequiredService<IOrderService>();

        // Chỉ có quyền đọc: đường đi qua DI cũng phải bị chặn khi tạo đơn.
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            service.PlaceAsync(new OrderDraft("Buyer", "Widget", 1, 1m), CancellationToken.None));
    }

    [Fact]
    public async Task Edit_and_find_need_their_own_permissions()
    {
        var inner = new TestOrderService();
        var draft = new OrderDraft("Buyer", "Widget", 1, 1m);

        // Quyền tạo đơn không cho phép sửa đơn.
        var creator = new AuthorizedOrderService(inner, new TestCurrentUser(SalesPermissions.CreateOrders));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => creator.UpdateAsync(Guid.NewGuid(), draft, CancellationToken.None));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => creator.FindAsync(Guid.NewGuid(), CancellationToken.None));
        Assert.Empty(inner.Updates);
        Assert.Equal(0, inner.FindCount);

        var editor = new AuthorizedOrderService(inner, new TestCurrentUser(SalesPermissions.EditOrders));
        await editor.UpdateAsync(Guid.NewGuid(), draft, CancellationToken.None);
        Assert.Single(inner.Updates);
    }
}
