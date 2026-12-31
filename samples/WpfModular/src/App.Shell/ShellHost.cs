using System.Windows.Threading;
using App.Contracts;
using App.Shell.Services;
using CommunityToolkit.Mvvm.Messaging;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace App.Shell;

/// <summary>Composition root, tách khỏi Application để test được.</summary>
public static class ShellHost
{
    public static IHost Build(IReadOnlyList<IDesktopModule> modules, Dispatcher dispatcher)
    {
        var builder = Host.CreateApplicationBuilder();
        builder.Logging.ClearProviders().AddDebug();

        // Sai lifetime hoặc thiếu đăng ký thì lỗi ngay khi khởi động, không đợi tới lúc mở màn hình.
        builder.ConfigureContainer(new DefaultServiceProviderFactory(
            new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true }));

        var services = builder.Services;
        services.AddSingleton(modules);
        services.AddSingleton(dispatcher);
        services.AddSingleton<IMessenger, WeakReferenceMessenger>();
        services.AddSingleton<IEventPublisher, EventPublisher>();
        services.AddSingleton<IDialogService, DialogService>();
        services.AddSingleton<ICurrentUser, DemoUser>();
        services.AddSingleton<NavigationService>();
        services.AddSingleton<INavigationService>(sp => sp.GetRequiredService<NavigationService>());
        services.AddSingleton<ShellViewModel>();
        services.AddSingleton<MainWindow>();

        foreach (var module in modules)
            module.Register(services);

        return builder.Build();
    }
}
