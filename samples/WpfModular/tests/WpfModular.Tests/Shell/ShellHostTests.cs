using System.Windows.Threading;
using App.Contracts;
using App.Shell;
using App.Shell.Services;
using Microsoft.Extensions.DependencyInjection;

namespace WpfModular.Tests.Shell;

public sealed class ShellHostTests
{
    [Fact]
    public Task Container_builds_with_ValidateOnBuild_and_every_menu_screen_resolves_from_a_scope() => Sta.RunAsync(() =>
    {
        // ValidateOnBuild: thiếu đăng ký hoặc sai lifetime thì Build ném lỗi ngay tại đây.
        using var host = ShellHost.Build(ModuleCatalog.All, Dispatcher.CurrentDispatcher);

        var items = ModuleCatalog.All.SelectMany(m => m.Navigation).ToList();
        Assert.NotEmpty(items);

        foreach (var item in items)
        {
            Assert.True(typeof(IScreen).IsAssignableFrom(item.ScreenType), $"{item.ScreenType} does not implement IScreen.");

            using var scope = host.Services.CreateScope();
            var screen = scope.ServiceProvider.GetRequiredService(item.ScreenType);
            Assert.IsAssignableFrom<IScreen>(screen);
            Assert.IsType(item.ScreenType, screen);

            // Scoped: cùng scope thì cùng instance, scope khác thì instance khác.
            Assert.Same(screen, scope.ServiceProvider.GetRequiredService(item.ScreenType));
            using var other = host.Services.CreateScope();
            Assert.NotSame(screen, other.ServiceProvider.GetRequiredService(item.ScreenType));
        }
    });

    [Fact]
    public Task Every_menu_item_opens_its_screen() => Sta.RunAsync(async () =>
    {
        using var host = ShellHost.Build(ModuleCatalog.All, Dispatcher.CurrentDispatcher);
        var navigation = host.Services.GetRequiredService<NavigationService>();

        // Bắt lỗi khai báo NavItem.For<TScreen> cho màn hình cần tham số.
        foreach (var item in ModuleCatalog.All.SelectMany(m => m.Navigation))
        {
            Assert.True(await item.OpenAsync(navigation).Within(5));
            Assert.IsType(item.ScreenType, navigation.Current);
        }
    });
}
