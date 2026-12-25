using Xunit;
using UniverseDemo.Core;
using UniverseDemo.Core.Middleware;
using UniverseDemo.Modules.Inventory;
using UniverseDemo.Modules.Organization;
using UniverseDemo.Modules.Sales;

namespace UniverseDemo.Tests;

/// <summary>Nested routes combined with middleware, access control, and claims.</summary>
public class NestedDispatchTests
{
    [Fact]
    public void ParentPolicy_ProtectsNestedModule()
    {
        var root = SecuredRoot(out _);
        Assert.Contains("403", root.Dispatch("hr", "x", []));
        Assert.Contains("403", root.Dispatch("hr.salary", "read", []));
        Assert.Contains("403", root.Dispatch("HR.Salary", "read", []));
    }

    [Fact]
    public void NestedPolicy_IsCheckedByRootAccessControl()
    {
        var root = new ModuleRegistry();
        root.AddMiddleware(new AccessControlMiddleware(root));
        root.Register(new DepartmentModule()); // "hr" is open, "hr.john" requires "admin"

        Assert.Contains("employees", root.Dispatch("hr", "list", []));
        Assert.DoesNotContain("CONFIDENTIAL", root.Dispatch("hr.john", "salary", []));
    }

    [Fact]
    public void CallerWithClaims_ReachesNestedModule()
    {
        var root = SecuredRoot(out var hr, "hr.read");
        Assert.Equal("salary:read", root.Dispatch("hr.salary", "read", []));

        // Access control inside the nested registry sees the same caller.
        hr.SubRegistry.AddMiddleware(new AccessControlMiddleware(hr.SubRegistry));
        hr.SubRegistry.Register(new Leaf("audit", "hr.read"));
        hr.SubRegistry.Register(new Leaf("payroll", "payroll.run"));
        Assert.Equal("audit:x", root.Dispatch("hr.audit", "x", []));
        Assert.Contains("403", root.Dispatch("hr.payroll", "x", []));
    }

    [Fact]
    public async Task EveryLevel_RunsItsMiddlewareOnce()
    {
        var seen = new List<string>();
        var root = new ModuleRegistry();
        var a = new Branch("a");
        var b = new Branch("b");
        root.Register(a);
        a.SubRegistry.Register(b);
        b.SubRegistry.Register(new Leaf("c"));
        root.AddMiddleware(new Recorder("root", seen));
        a.SubRegistry.AddMiddleware(new Recorder("a", seen));
        b.SubRegistry.AddMiddleware(new Recorder("b", seen));

        Assert.Equal("c:x", await root.DispatchAsync("a.b.c", "x", []));
        Assert.Equal(["root:a.b.c", "a:b.c", "b:c"], seen);
    }

    [Fact]
    public async Task RefusalInNestedRegistry_IsVisibleToRootMiddleware()
    {
        var root = new ModuleRegistry();
        var hr = new Branch("hr");
        root.Register(hr);
        hr.SubRegistry.Register(new Leaf("salary", "hr.read"));
        hr.SubRegistry.AddMiddleware(new AccessControlMiddleware(hr.SubRegistry));
        var status = new StatusProbe();
        root.AddMiddleware(status);

        Assert.Contains("403", await root.DispatchAsync("hr.salary", "read", []));
        Assert.Equal(403, status.StatusCode);
    }

    [Fact]
    public async Task NestedRegistry_CannotGiveClaimsToItsParent()
    {
        var root = new ModuleRegistry();
        var hr = new Branch("hr");
        root.Register(hr);
        hr.SubRegistry.Register(new Leaf("salary"));
        hr.SubRegistry.AddMiddleware(new Identity(["admin"]));
        var status = new StatusProbe();
        root.AddMiddleware(status);

        await root.DispatchAsync("hr.salary", "read", []);
        Assert.Empty(status.Claims);
    }

    [Fact]
    public async Task UnknownNestedRoute_StillThrows_EvenWithErrorHandling()
    {
        var root = new ModuleRegistry();
        root.AddMiddleware(new ErrorHandlingMiddleware());
        root.Register(new DepartmentModule());
        root.Register(new Leaf("flat"));

        await Assert.ThrowsAsync<KeyNotFoundException>(() => root.DispatchAsync("hr.ghost", "x", []));
        await Assert.ThrowsAsync<InvalidOperationException>(() => root.DispatchAsync("flat.x", "x", []));
        await Assert.ThrowsAsync<InvalidOperationException>(() => root.DispatchAsync("hr.john.x", "x", []));
    }

    private static ModuleRegistry SecuredRoot(out Branch hr, params string[] callerClaims)
    {
        var root = new ModuleRegistry();
        root.AddMiddleware(new Identity(callerClaims));
        root.AddMiddleware(new AccessControlMiddleware(root));
        hr = new Branch("hr", "hr.read");
        hr.SubRegistry.Register(new Leaf("salary"));
        root.Register(hr);
        return root;
    }

    private class Leaf(string name, params string[] claims) : ISecureModule
    {
        public string Name => name;
        public string Description => name;
        public IReadOnlyList<string> Commands => [];
        public string Execute(string command, string[] args) => $"{name}:{command}";
        public ModulePermissionPolicy GetPolicy() => new() { RequiredClaims = claims };
    }

    private sealed class Branch(string name, params string[] claims) : Leaf(name, claims), INestedModule
    {
        public ModuleRegistry SubRegistry { get; } = new();
    }

    private sealed class Identity(string[] claims) : IMiddleware
    {
        public Task InvokeAsync(ModuleContext context, Func<Task> next)
        {
            context.Claims.UnionWith(claims);
            return next();
        }
    }

    private sealed class Recorder(string level, List<string> seen) : IMiddleware
    {
        public Task InvokeAsync(ModuleContext context, Func<Task> next)
        {
            seen.Add($"{level}:{context.ModuleName}");
            return next();
        }
    }

    private sealed class StatusProbe : IMiddleware
    {
        public int StatusCode { get; private set; }
        public string[] Claims { get; private set; } = [];

        public async Task InvokeAsync(ModuleContext context, Func<Task> next)
        {
            await next();
            StatusCode = context.StatusCode;
            Claims = [.. context.Claims];
        }
    }
}

/// <summary>Several runs of one workflow, failures, and crashes.</summary>
public sealed class WorkflowEngineTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ua-wf-" + Guid.NewGuid().ToString("N"));
    private readonly List<string> _log = [];

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
    }

    [Fact]
    public async Task SecondRun_ExecutesEveryStep()
    {
        var engine = new WorkflowEngine(_dir);
        await engine.RunAsync(new Flow(_log));
        _log.Clear();

        var second = await engine.RunAsync(new Flow(_log));

        Assert.Equal(["reserve", "pay", "ship"], _log);
        Assert.Equal(WorkflowStatus.Completed, second.Status);
        Assert.Equal(["reserve", "pay", "ship"], second.CompletedSteps);
    }

    [Fact]
    public async Task RunAfterFailure_StartsAgainFromTheFirstStep()
    {
        var engine = new WorkflowEngine(_dir);
        var failed = await engine.RunAsync(new Flow(_log) { FailAt = "ship" });
        Assert.Equal(WorkflowStatus.Failed, failed.Status);
        Assert.Equal(["reserve", "pay", "ship", "undo-ship", "undo-pay", "undo-reserve"], _log);
        _log.Clear();

        var retry = await engine.RunAsync(new Flow(_log));

        Assert.Equal(["reserve", "pay", "ship"], _log);
        Assert.Equal(WorkflowStatus.Completed, retry.Status);
        Assert.Null(retry.ErrorMessage);
    }

    [Fact]
    public async Task CrashInStep_ResumesFromThatStep()
    {
        await new WorkflowEngine(_dir).RunAsync(new Flow(_log) { OnAction = a => CopyStateWhen(a == "ship") });
        RestoreCopy();
        _log.Clear();

        var state = await new WorkflowEngine(_dir).RunAsync(new Flow(_log));

        Assert.Equal(["ship"], _log);
        Assert.Equal(WorkflowStatus.Completed, state.Status);
    }

    [Fact]
    public async Task CrashInCompensation_ContinuesCompensation_AndNeverGoesForward()
    {
        await new WorkflowEngine(_dir).RunAsync(
            new Flow(_log) { FailAt = "ship", OnAction = a => CopyStateWhen(a == "undo-pay") });
        RestoreCopy();
        _log.Clear();

        var state = await new WorkflowEngine(_dir).RunAsync(new Flow(_log));

        Assert.Equal(["undo-pay", "undo-reserve"], _log);
        Assert.Equal(WorkflowStatus.Failed, state.Status);
    }

    [Fact]
    public async Task FailedCompensation_IsReported()
    {
        var state = await new WorkflowEngine(_dir).RunAsync(new Flow(_log) { FailAt = "ship", UndoFailsAt = "pay" });

        Assert.Equal(WorkflowStatus.Failed, state.Status);
        Assert.Contains("undo-reserve", _log);
        Assert.Contains("'pay'", state.ErrorMessage);
    }

    [Fact]
    public async Task Instances_RunIndependently_AndEachRunsOnce()
    {
        var engine = new WorkflowEngine(_dir);
        var orders = Enumerable.Range(1, 20).Select(i => engine.RunAsync(new Flow(_log), $"ORD-{i}"));
        Assert.All(await Task.WhenAll(orders), s => Assert.Equal(WorkflowStatus.Completed, s.Status));
        Assert.All(new[] { "reserve", "pay", "ship" }, step => Assert.Equal(20, _log.Count(x => x == step)));
        _log.Clear();

        var again = await new WorkflowEngine(_dir).RunAsync(new Flow(_log), "ORD-1");
        Assert.Equal(WorkflowStatus.Completed, again.Status);
        Assert.Equal("ORD-1", again.InstanceId);
        Assert.Empty(_log);

        engine.ClearState("flow", "ORD-1");
        await engine.RunAsync(new Flow(_log), "ORD-1");
        Assert.Equal(["reserve", "pay", "ship"], _log);
    }

    [Fact]
    public async Task SameRunTwiceAtOnce_IsRefused()
    {
        var gate = new TaskCompletionSource();
        var engine = new WorkflowEngine(_dir);
        var first = engine.RunAsync(new Flow(_log) { Gate = gate.Task });

        await Assert.ThrowsAsync<InvalidOperationException>(() => new WorkflowEngine(_dir).RunAsync(new Flow(_log)));

        gate.SetResult();
        Assert.Equal(WorkflowStatus.Completed, (await first).Status);
        Assert.Equal(["reserve", "pay", "ship"], _log);
        await engine.RunAsync(new Flow(_log)); // free again
    }

    [Theory]
    [InlineData("")]
    [InlineData("../x")]
    [InlineData("a/b")]
    [InlineData("C:x")]
    public async Task InstanceId_CannotLeaveTheStateDirectory(string id)
    {
        await Assert.ThrowsAsync<ArgumentException>(() => new WorkflowEngine(_dir).RunAsync(new Flow(_log), id));
        Assert.Empty(_log);
    }

    [Fact]
    public async Task FailedRunSavedByV41_IsNotCompensatedAgain()
    {
        var engine = new WorkflowEngine(_dir);
        File.WriteAllText(Path.Combine(_dir, "flow.json"),
            """{"WorkflowName":"flow","CurrentStepIndex":2,"Status":4,"Payload":{},"CompletedSteps":["reserve","pay"],"ErrorMessage":"x"}""");

        await engine.RunAsync(new Flow(_log));

        Assert.Equal(["reserve", "pay", "ship"], _log);
    }

    /// <summary>Keeps the state file as it is on disk at this moment: what a crash here leaves behind.</summary>
    private void CopyStateWhen(bool now)
    {
        if (now) File.Copy(Path.Combine(_dir, "flow.json"), Path.Combine(_dir, "copy"), true);
    }

    private void RestoreCopy() => File.Copy(Path.Combine(_dir, "copy"), Path.Combine(_dir, "flow.json"), true);

    private sealed class Flow(List<string> log) : IWorkflowModule
    {
        public string? FailAt { get; init; }
        public string? UndoFailsAt { get; init; }
        public Action<string>? OnAction { get; init; }
        public Task Gate { get; init; } = Task.CompletedTask;
        public string Name => "flow";
        public string Description => "flow";
        public IReadOnlyList<string> Commands => [];
        public string Execute(string command, string[] args) => "";
        public IReadOnlyList<WorkflowStep> DefineSteps() => [Step("reserve"), Step("pay"), Step("ship")];

        private void Act(string action)
        {
            lock (log) log.Add(action);
            OnAction?.Invoke(action);
        }

        private WorkflowStep Step(string name) => new()
        {
            Name = name,
            Execute = async _ =>
            {
                await Task.Yield();
                await Gate;
                Act(name);
                return name != FailAt;
            },
            Compensate = _ =>
            {
                Act("undo-" + name);
                return name == UndoFailsAt ? throw new InvalidOperationException("refused") : Task.CompletedTask;
            }
        };
    }
}

/// <summary>The rule "stock is never oversold" across Sales and Inventory.</summary>
public class OrderStockTests
{
    [Fact]
    public async Task OrderAboveStock_IsRefused_AndChangesNothing()
    {
        var shop = await Shop();
        var events = 0;
        shop.EventBus.Subscribe<OrderCreatedEvent>(_ => events++);
        shop.EventBus.Subscribe<StockChangedEvent>(_ => events++);

        var result = shop.Dispatch("sales", "create-order", ["PROD-001", "9999"]);

        Assert.DoesNotContain("created", result);
        Assert.Contains("Insufficient", result);
        Assert.Contains("No orders", shop.Dispatch("sales", "list-orders", []));
        Assert.Equal(100, Stock(shop, "PROD-001"));
        Assert.Equal(0, events);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-50")]
    public async Task QuantityBelowOne_IsRefusedEverywhere(string quantity)
    {
        var shop = await Shop();
        Assert.StartsWith("Error:", shop.Dispatch("sales", "create-order", ["PROD-001", quantity]));
        Assert.StartsWith("Error:", shop.Dispatch("inventory", "deduct", ["PROD-001", quantity]));
        Assert.StartsWith("Error:", shop.Dispatch("inventory", "add", ["PROD-001", quantity]));
        Assert.Equal(100, Stock(shop, "PROD-001"));
    }

    [Fact]
    public async Task AcceptedOrder_DeductsOnce_AndPublishesBothEvents()
    {
        var events = new List<string>();
        var shop = new ModuleRegistry();
        shop.EventBus.Subscribe<OrderCreatedEvent>(e => events.Add($"order {e.Quantity}"));
        shop.EventBus.Subscribe<StockChangedEvent>(e => events.Add($"{e.Action} {e.Quantity}"));
        await AddModules(shop);

        shop.Dispatch("sales", "create-order", ["PROD-001", "100"]);

        Assert.Equal(0, Stock(shop, "PROD-001"));
        Assert.Equal(["order 100", "deducted 100"], events);
    }

    [Fact]
    public async Task FailingSubscriber_DoesNotSeparateOrderFromStock()
    {
        var shop = new ModuleRegistry();
        shop.EventBus.Subscribe<OrderCreatedEvent>(_ => throw new InvalidOperationException("notifier down"));
        await AddModules(shop);

        Assert.Throws<InvalidOperationException>(() => shop.Dispatch("sales", "create-order", ["PROD-001", "5"]));

        Assert.Contains("5x PROD-001", shop.Dispatch("sales", "list-orders", []));
        Assert.Equal(95, Stock(shop, "PROD-001"));
    }

    [Fact]
    public async Task ParallelOrders_NeverOversell()
    {
        var shop = await Shop();
        var accepted = 0;
        Parallel.For(0, 2000, _ =>
        {
            if (shop.Dispatch("sales", "create-order", ["PROD-003", "1"]).Contains("created"))
                Interlocked.Increment(ref accepted);
        });

        Assert.Equal(200, accepted);
        Assert.Equal(200, shop.Dispatch("sales", "list-orders", []).Split('\n').Length);
        Assert.Equal(0, Stock(shop, "PROD-003"));
    }

    [Fact]
    public async Task OrderCreatedFromAnotherPublisher_StillDeductsStock()
    {
        var shop = await Shop();
        shop.EventBus.Publish(new OrderCreatedEvent { OrderId = "EXT-1", ProductId = "PROD-001", Quantity = 5 });
        Assert.Equal(95, Stock(shop, "PROD-001"));
    }

    [Fact]
    public async Task RejectionByAnotherModule_ReturnsReservedStock()
    {
        var shop = await Shop(); // Inventory subscribes first, so it reserves before the veto
        shop.EventBus.Subscribe<OrderPlacingEvent>(e => e.Reject("credit limit"));

        Assert.Contains("credit limit", shop.Dispatch("sales", "create-order", ["PROD-001", "5"]));
        Assert.Equal(100, Stock(shop, "PROD-001"));
    }

    [Fact]
    public async Task FailingCheck_CreatesNoOrder_AndReturnsReservedStock()
    {
        var shop = await Shop();
        shop.EventBus.Subscribe<OrderPlacingEvent>(_ => throw new InvalidOperationException("check down"));

        Assert.Throws<InvalidOperationException>(() => shop.Dispatch("sales", "create-order", ["PROD-001", "5"]));
        Assert.Contains("No orders", shop.Dispatch("sales", "list-orders", []));
        Assert.Equal(100, Stock(shop, "PROD-001"));
    }

    private static async Task<ModuleRegistry> Shop()
    {
        var registry = new ModuleRegistry();
        await AddModules(registry);
        return registry;
    }

    private static async Task AddModules(ModuleRegistry registry)
    {
        await registry.RegisterAsync(new InventoryModule(registry.EventBus));
        registry.Register(new SalesModule(registry.EventBus));
    }

    private static int Stock(ModuleRegistry shop, string product) =>
        int.Parse(shop.Dispatch("inventory", "check", [product]).Split(": ")[1].Split(' ')[0]);
}
