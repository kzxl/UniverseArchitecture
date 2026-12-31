using System.Globalization;
using System.Windows;
using System.Windows.Markup;
using System.Windows.Threading;
using App.Contracts;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace App.Shell;

/// <summary>Không đặt tên class là App: nó sẽ che mất namespace App.</summary>
public partial class ShellApp : Application
{
    private IHost? _host;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // Mặc định XAML format theo en-US. Dòng này cho StringFormat theo culture của máy.
        FrameworkElement.LanguageProperty.OverrideMetadata(
            typeof(FrameworkElement),
            new FrameworkPropertyMetadata(XmlLanguage.GetLanguage(CultureInfo.CurrentCulture.IetfLanguageTag)));

        var modules = ModuleCatalog.All;
        foreach (var uri in modules.SelectMany(m => m.ViewResources))
            Resources.MergedDictionaries.Add(new ResourceDictionary { Source = uri });

        _host = ShellHost.Build(modules, Dispatcher);
        _host.Start();

        MainWindow = _host.Services.GetRequiredService<MainWindow>();
        MainWindow.Show();

        // Đăng ký sau khi cửa sổ đã hiện: lỗi khởi động phải làm app dừng, không để lại process không có cửa sổ.
        DispatcherUnhandledException += OnUnhandledException;

        var shell = _host.Services.GetRequiredService<ShellViewModel>();
        if (shell.Menu.Count > 0)
            shell.OpenCommand.Execute(shell.Menu[0]);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _host?.Dispose();
        base.OnExit(e);
    }

    private void OnUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        e.Handled = true;

        var services = _host!.Services;
        services.GetRequiredService<ILogger<ShellApp>>().LogError(e.Exception, "Unhandled exception on the UI thread");
        _ = services.GetRequiredService<IDialogService>().ShowErrorAsync("Unexpected error", e.Exception.Message);
    }
}
