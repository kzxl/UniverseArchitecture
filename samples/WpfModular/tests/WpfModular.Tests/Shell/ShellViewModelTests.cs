using System.Windows.Threading;
using App.Contracts;
using App.Shell;
using App.Shell.Services;
using CommunityToolkit.Mvvm.Messaging;
using Microsoft.Extensions.DependencyInjection;
using Sales.Contracts;

namespace WpfModular.Tests.Shell;

internal sealed class FakeUser : ICurrentUser
{
    public string Name => "tester";

    public bool HasPermission(string permission) => true;
}

internal sealed class FakeModule(string name, params NavItem[] navigation) : IDesktopModule
{
    public string Name => name;

    public IReadOnlyList<NavItem> Navigation => navigation;

    public IReadOnlyList<Uri> ViewResources => [];

    public void Register(IServiceCollection services)
    {
    }
}

public sealed class ShellViewModelTests
{
    private static ShellViewModel CreateShell(ServiceProvider sp, IMessenger messenger) =>
        new(
            [
                new FakeModule("Second", NavItem.For<ScreenC>("C", 30), NavItem.For<ScreenA>("A", 10)),
                new FakeModule("First", NavItem.For<ScreenB>("B", 20)),
            ],
            sp.GetRequiredService<NavigationService>(),
            new FakeUser(),
            messenger);

    [Fact]
    public Task Menu_is_sorted_by_Order_across_modules() => Sta.RunAsync(() =>
    {
        using var sp = NavigationRig.BuildServices();
        var shell = CreateShell(sp, new WeakReferenceMessenger());

        Assert.Equal(new[] { "A", "B", "C" }, shell.Menu.Select(m => m.Title));
        Assert.Equal("tester", shell.UserName);
        Assert.All(shell.Menu, m => Assert.False(m.IsActive));
    });

    [Fact]
    public Task IsActive_follows_navigation() => Sta.RunAsync(async () =>
    {
        using var sp = NavigationRig.BuildServices();
        var shell = CreateShell(sp, new WeakReferenceMessenger());
        string Active() => string.Join(",", shell.Menu.Where(m => m.IsActive).Select(m => m.Title));

        await shell.OpenCommand.ExecuteAsync(shell.Menu[1]).Within();
        Assert.Equal("B", Active());

        await shell.Navigation.NavigateAsync<ScreenC>().Within();
        Assert.Equal("C", Active());

        // Màn hình không có trong menu: không mục nào sáng.
        var opening = shell.Navigation.NavigateAsync<SlowOpenScreen>();
        await Sta.DrainAsync();
        Assert.IsType<SlowOpenScreen>(shell.Navigation.Current);
        Assert.Equal("", Active());

        sp.GetRequiredService<OpenGate>().Open.SetResult();
        await opening.Within();

        await shell.OpenCommand.ExecuteAsync(shell.Menu[0]).Within();
        Assert.Equal("A", Active());

        await shell.Navigation.TryCloseCurrentAsync().Within();
        Assert.Equal("", Active());
    });

    [Fact]
    public Task IsActive_compares_arguments() => Sta.RunAsync(async () =>
    {
        using var sp = NavigationRig.BuildServices();
        var shell = new ShellViewModel(
            [new FakeModule("M", NavItem.For<ArgsScreen, string>("New", 10, "new"))],
            sp.GetRequiredService<NavigationService>(), new FakeUser(), new WeakReferenceMessenger());
        var entry = Assert.Single(shell.Menu);

        await shell.OpenCommand.ExecuteAsync(entry).Within();
        Assert.True(entry.IsActive);

        // Cùng màn hình nhưng mở cho đơn khác: không phải mục menu này.
        await shell.Navigation.NavigateAsync<ArgsScreen, string>("order 7").Within();
        Assert.False(entry.IsActive);
    });

    [Fact]
    public Task OrderPlaced_changes_Notice() => Sta.RunAsync(() =>
    {
        using var sp = NavigationRig.BuildServices();
        var messenger = new WeakReferenceMessenger();
        var shell = CreateShell(sp, messenger);
        Assert.Equal("Ready", shell.Notice);

        var changed = new List<string?>();
        shell.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        messenger.Send(new OrderPlaced(Guid.NewGuid(), "Acme", 12.5m));

        Assert.Contains("Acme", shell.Notice);
        Assert.NotEqual("Ready", shell.Notice);
        Assert.Contains(nameof(ShellViewModel.Notice), changed);
        GC.KeepAlive(shell);
    });
}

public sealed class EventPublisherTests
{
    // Internal vì code do CommunityToolkit sinh ra phải thấy được class này.
    internal sealed class Recipient : IRecipient<OrderPlaced>
    {
        public TaskCompletionSource<int> Received { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public void Receive(OrderPlaced message) => Received.TrySetResult(Environment.CurrentManagedThreadId);
    }

    [Fact]
    public Task Publish_from_a_background_thread_is_received_on_the_UI_thread() => Sta.RunAsync(async () =>
    {
        var uiThread = Environment.CurrentManagedThreadId;
        var messenger = new WeakReferenceMessenger();
        var recipient = new Recipient();
        messenger.Register(recipient);
        var publisher = new EventPublisher(messenger, Dispatcher.CurrentDispatcher);

        var publisherThread = await Task.Run(() =>
        {
            publisher.Publish(new OrderPlaced(Guid.NewGuid(), "Acme", 1m));
            return Environment.CurrentManagedThreadId;
        }).Within();

        Assert.NotEqual(uiThread, publisherThread);
        Assert.Equal(uiThread, await recipient.Received.Task.Within());
        GC.KeepAlive(recipient);
    });

    [Fact]
    public Task Publish_returns_before_the_receiver_runs() => Sta.RunAsync(async () =>
    {
        var messenger = new WeakReferenceMessenger();
        var recipient = new Recipient();
        messenger.Register(recipient);
        var publisher = new EventPublisher(messenger, Dispatcher.CurrentDispatcher);

        // Gọi ngay trên UI thread: nếu gửi trực tiếp thì bên nhận đã chạy trước khi Publish trả về.
        publisher.Publish(new OrderPlaced(Guid.NewGuid(), "Acme", 1m));
        Assert.False(recipient.Received.Task.IsCompleted);

        await recipient.Received.Task.Within();
        GC.KeepAlive(recipient);
    });
}
