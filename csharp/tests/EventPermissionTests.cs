using Xunit;
using UniverseDemo.Core;
using UniverseDemo.Modules.Inventory;
using UniverseDemo.Modules.Notifier;
using UniverseDemo.Modules.Sales;

namespace UniverseDemo.Tests;

/// <summary>AllowedPublishes and AllowedSubscribes, checked by the bus from ModuleRegistry.EventBusFor.</summary>
public class EventPermissionTests
{
    private readonly ModuleRegistry _registry = new();

    [Fact]
    public void UndeclaredEvent_IsRefused_AndNotDelivered()
    {
        var bus = BusOf(new Secure("m", publishes: ["Allowed"], subscribes: ["Other"]));
        var delivered = 0;
        _registry.EventBus.Subscribe<Allowed>(_ => delivered++);
        _registry.EventBus.Subscribe<Other>(_ => delivered += 100);

        bus.Publish(new Allowed());
        var error = Assert.Throws<ModulePermissionException>(() => bus.Publish(new Other()));

        Assert.Equal(1, delivered);
        Assert.Contains("'m'", error.Message);
        Assert.Contains("Other", error.Message);
    }

    [Fact]
    public void UndeclaredSubscription_IsRefused_AndReceivesNothing()
    {
        var bus = BusOf(new Secure("m", publishes: ["Other"], subscribes: ["Allowed"]));
        var received = 0;

        bus.Subscribe<Allowed>(_ => received++);
        Assert.Throws<ModulePermissionException>(() => bus.Subscribe<Other>(_ => received += 100));

        _registry.EventBus.Publish(new Allowed());
        _registry.EventBus.Publish(new Other());
        Assert.Equal(1, received);
    }

    [Fact]
    public void EmptyPolicy_AllowsNothing()
    {
        var bus = BusOf(new Secure("m"));
        Assert.Throws<ModulePermissionException>(() => bus.Publish(new Allowed()));
        Assert.Throws<ModulePermissionException>(() => bus.Subscribe<Allowed>(_ => { }));
    }

    [Theory]
    [InlineData("*", true)]
    [InlineData("UniverseDemo.Tests.EventPermissionTests+Allowed", true)]
    [InlineData("Another.Namespace.Allowed", false)]
    [InlineData("allowed", false)]
    public void Names_MatchExactly(string declared, bool permitted)
    {
        var bus = BusOf(new Secure("m", publishes: [declared]));
        var error = Record.Exception(() => bus.Publish(new Allowed()));
        Assert.Equal(permitted, error is null);
    }

    [Fact]
    public void ModuleWithoutPolicy_IsNotRestricted()
    {
        var received = 0;
        var bus = BusOf(new Plain("m"));
        bus.Subscribe<Allowed>(_ => received++);
        bus.Publish(new Allowed());
        Assert.Equal(1, received);
    }

    [Fact]
    public async Task ModuleThatIsNotRegistered_CanOnlyUnsubscribe()
    {
        var bus = _registry.EventBusFor("m");
        var received = 0;
        void Handler(Allowed _) => received++;

        Assert.Throws<InvalidOperationException>(() => bus.Subscribe<Allowed>(Handler));

        _registry.Register(new Plain("M")); // names ignore case
        bus.Subscribe<Allowed>(Handler);
        await _registry.UnregisterAsync("m");
        Assert.Throws<InvalidOperationException>(() => bus.Publish(new Allowed()));

        bus.Unsubscribe<Allowed>(Handler);
        _registry.EventBus.Publish(new Allowed());
        Assert.Equal(0, received);
    }

    [Fact]
    public async Task Policy_CannotGrowWhileTheModuleRuns_ButANewModuleHasItsOwn()
    {
        var module = new Secure("m");
        var bus = BusOf(module);
        Assert.Throws<ModulePermissionException>(() => bus.Publish(new Allowed()));

        module.Publishes = ["*"];
        Assert.Throws<ModulePermissionException>(() => bus.Publish(new Allowed()));

        await _registry.UnregisterAsync("m");
        _registry.Register(new Secure("m", publishes: ["Allowed"]));
        bus.Publish(new Allowed());
    }

    [Fact]
    public async Task DemoModules_DeclareEveryEventThatTheyUse()
    {
        await _registry.RegisterAsync(new NotifierModule(_registry.EventBusFor("notifier")));
        await _registry.RegisterAsync(new InventoryModule(_registry.EventBusFor("inventory")));
        _registry.Register(new SalesModule(_registry.EventBusFor("sales")));

        Assert.Contains("created", _registry.Dispatch("sales", "create-order", ["PROD-001", "5"]));
        Assert.Contains("rejected", _registry.Dispatch("sales", "create-order", ["PROD-001", "9999"]));
        Assert.Contains("Added", _registry.Dispatch("inventory", "add", ["PROD-001", "1"]));
        Assert.Contains("96 units", _registry.Dispatch("inventory", "check", ["PROD-001"]));
        Assert.Contains("3 notification", _registry.Dispatch("notifier", "count", []));

        await _registry.ShutdownAsync();
        Assert.Equal(0, _registry.EventBus.HandlerCount);
    }

    private IEventBus BusOf(IModule module)
    {
        _registry.Register(module);
        return _registry.EventBusFor(module.Name);
    }

    private sealed class Allowed;

    private sealed class Other;

    private class Plain(string name) : IModule
    {
        public string Name => name;
        public string Description => name;
        public IReadOnlyList<string> Commands => [];
        public string Execute(string command, string[] args) => "";
    }

    private sealed class Secure(string name, string[]? publishes = null, string[]? subscribes = null) : Plain(name), ISecureModule
    {
        public string[] Publishes { get; set; } = publishes ?? [];

        public ModulePermissionPolicy GetPolicy() =>
            new() { AllowedPublishes = Publishes, AllowedSubscribes = subscribes ?? [] };
    }
}
