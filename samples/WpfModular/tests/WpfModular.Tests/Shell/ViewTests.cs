using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Threading;
using App.Contracts;
using App.Shell;
using Microsoft.Extensions.DependencyInjection;

namespace WpfModular.Tests.Shell;

/// <summary>
/// Test dựng View: listener binding và switch của trace là toàn cục, nên chạy tuần tự.
/// Không tạo Application (mỗi process chỉ có 1); resource được nạp riêng trên thread STA của từng test.
/// </summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class WpfViewCollection
{
    public const string Name = "WPF views";
}

[Collection(WpfViewCollection.Name)]
public sealed class ViewTests
{
    private static readonly Uri ThemeUri = new("/App.Shell;component/Theme.xaml", UriKind.Relative);

    public static TheoryData<string> Modules()
    {
        var data = new TheoryData<string>();
        foreach (var module in ModuleCatalog.All)
            data.Add(module.Name);
        return data;
    }

    private static IDesktopModule Module(string name) => ModuleCatalog.All.Single(m => m.Name == name);

    private static IReadOnlyList<Type> ScreenTypes(IDesktopModule module) =>
    [
        .. module.GetType().Assembly.GetTypes()
            .Where(t => typeof(IScreen).IsAssignableFrom(t) && t is { IsClass: true, IsAbstract: false }),
    ];

    /// <summary>Nạp đúng như ShellApp: Theme rồi tới ViewResources của module.</summary>
    private static ResourceDictionary LoadResources(params IDesktopModule[] modules)
    {
        var resources = new ResourceDictionary();
        resources.MergedDictionaries.Add((ResourceDictionary)Application.LoadComponent(ThemeUri));
        foreach (var uri in modules.SelectMany(m => m.ViewResources))
            resources.MergedDictionaries.Add((ResourceDictionary)Application.LoadComponent(uri));
        return resources;
    }

    private static bool ContainsKey(ResourceDictionary dictionary, object key) =>
        dictionary.Contains(key) || dictionary.MergedDictionaries.Any(d => ContainsKey(d, key));

    private static ContentControl Render(ResourceDictionary resources, object content)
    {
        var host = new ContentControl { Resources = resources, Content = content };
        host.Measure(new Size(1080, 680));
        host.Arrange(new Rect(0, 0, 1080, 680));
        host.UpdateLayout();
        return host;
    }

    private static T? FindDescendant<T>(DependencyObject root) where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T match)
                return match;
            if (FindDescendant<T>(child) is { } deeper)
                return deeper;
        }

        return null;
    }

    private static IEnumerable<T> FindDescendants<T>(DependencyObject root) where T : DependencyObject =>
        Enumerable.Range(0, VisualTreeHelper.GetChildrenCount(root))
            .Select(i => VisualTreeHelper.GetChild(root, i))
            .SelectMany(child => child is T match ? [match] : FindDescendants<T>(child));

    [Theory]
    [MemberData(nameof(Modules))]
    public Task Every_screen_has_a_DataTemplate(string moduleName) => Sta.RunAsync(() =>
    {
        var module = Module(moduleName);
        var screens = ScreenTypes(module);
        Assert.NotEmpty(screens);

        var resources = LoadResources(module);
        var missing = screens.Where(t => !ContainsKey(resources, new DataTemplateKey(t))).Select(t => t.FullName);

        Assert.Empty(missing);
    });

    [Theory]
    [MemberData(nameof(Modules))]
    public Task Every_view_renders_without_binding_errors(string moduleName) => Sta.RunAsync(async () =>
    {
        var module = Module(moduleName);
        var resources = LoadResources(module);
        using var host = ShellHost.Build(ModuleCatalog.All, Dispatcher.CurrentDispatcher);
        using var listener = new BindingErrorListener();

        foreach (var type in ScreenTypes(module))
        {
            await using var scope = host.Services.CreateAsyncScope();
            var screen = (IScreen)(scope.ServiceProvider.GetService(type)
                ?? ActivatorUtilities.CreateInstance(scope.ServiceProvider, type));

            // Giống Shell: hiện View trước, rồi mới OpenAsync.
            var view = Render(resources, screen);
            await Sta.DrainAsync();

            var presenter = FindDescendant<ContentPresenter>(view);
            Assert.NotNull(presenter);
            var root = Assert.Single(Enumerable.Range(0, VisualTreeHelper.GetChildrenCount(presenter))
                .Select(i => VisualTreeHelper.GetChild(presenter, i)));
            Assert.IsNotType<TextBlock>(root);
            Assert.Same(type.Assembly, root.GetType().Assembly);
            Assert.All(FindDescendants<TextBox>(view), box => Assert.NotEqual("", AutomationProperties.GetName(box)));

            await screen.OpenAsync().Within(5);
            view.UpdateLayout();
            await Sta.DrainAsync();

            await screen.CloseAsync().Within();
        }

        Assert.Empty(listener.Errors);
    }, TimeSpan.FromSeconds(20));

    [Fact]
    public Task Binding_error_detection_works() => Sta.RunAsync(async () =>
    {
        using var listener = new BindingErrorListener();

        var text = new TextBlock();
        text.SetBinding(TextBlock.TextProperty, new Binding("NoSuchProperty"));
        Render(LoadResources(), new Border { Child = text, DataContext = new { Name = "x" } });
        await Sta.DrainAsync();

        Assert.Contains(listener.Errors, e => e.Contains("NoSuchProperty", StringComparison.Ordinal));
    });
}
