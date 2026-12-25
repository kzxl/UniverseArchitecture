using Xunit;
using UniverseDemo.Core;

namespace UniverseDemo.Tests;

/// <summary>What WorkflowEngine does with its state file: damaged files and the types of the payload.</summary>
public sealed class WorkflowStateTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ua-state-" + Guid.NewGuid().ToString("N"));
    private readonly List<string> _log = [];

    private string StateFile => Path.Combine(_dir, "flow.json");

    public WorkflowStateTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
    }

    [Theory]
    [InlineData("")]
    [InlineData("null")]
    [InlineData("{}")]
    [InlineData("{\"WorkflowName\":\"flow\",\"CurrentStepIndex\":1,\"Sta")]
    [InlineData("{\"WorkflowName\":\"other\",\"CurrentStepIndex\":1,\"Status\":1}")]
    [InlineData("{\"WorkflowName\":\"flow\",\"CurrentStepIndex\":7,\"Status\":1}")]
    [InlineData("{\"WorkflowName\":\"flow\",\"CurrentStepIndex\":-1,\"Status\":1}")]
    [InlineData("{\"WorkflowName\":\"flow\",\"CurrentStepIndex\":1,\"Status\":4,\"CompensationIndex\":7}")]
    public async Task DamagedState_StopsTheRun_AndKeepsTheFile(string content)
    {
        File.WriteAllText(StateFile, content);
        var engine = new WorkflowEngine(_dir);

        var error = await Assert.ThrowsAsync<InvalidDataException>(() => engine.RunAsync(PayFlow()));

        Assert.Empty(_log); // nothing is paid twice
        Assert.Contains(StateFile, error.Message);
        Assert.Equal(content, File.ReadAllText(StateFile));

        engine.ClearState("flow"); // the operator decides to start again
        Assert.Equal(WorkflowStatus.Completed, (await engine.RunAsync(PayFlow())).Status);
        Assert.Equal(["pay", "ship"], _log);
    }

    [Fact]
    public async Task UnreadableState_StopsTheRun()
    {
        File.WriteAllText(StateFile, "{\"WorkflowName\":\"flow\",\"CurrentStepIndex\":1,\"Status\":1}");
        using (new FileStream(StateFile, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            await Assert.ThrowsAsync<IOException>(() => new WorkflowEngine(_dir).RunAsync(PayFlow()));
        Assert.Empty(_log);
    }

    [Fact]
    public async Task CrashDuringSave_KeepsTheLastState()
    {
        // An interrupted save leaves a partial temporary file next to the last complete state.
        File.WriteAllText(StateFile, "{\"WorkflowName\":\"flow\",\"CurrentStepIndex\":1,\"Status\":1}");
        File.WriteAllText(StateFile + ".tmp", "{\"Workfl");

        await new WorkflowEngine(_dir).RunAsync(PayFlow());

        Assert.Equal(["ship"], _log);
        Assert.False(File.Exists(StateFile + ".tmp"));
    }

    public static TheoryData<object> SimpleValues => new()
    {
        "text", "2026-12-25", true, 5, 5L, (short)5, (byte)5, 5u, 5ul, 5.0, 0.1, 5f, 10.50m, 5m, 'c',
        new DateTime(2026, 12, 25, 8, 30, 0, DateTimeKind.Utc), new DateTimeOffset(2026, 12, 25, 8, 30, 0, TimeSpan.FromHours(7)),
        new DateOnly(2026, 12, 25), new TimeOnly(8, 30), TimeSpan.FromMinutes(90), Guid.Parse("5f0c1c3e-3b0a-4c39-9a51-0d7f3f1f2a11")
    };

    [Theory]
    [MemberData(nameof(SimpleValues))]
    public async Task SimpleValue_KeepsItsTypeAfterCrash(object value)
    {
        var restored = await ReadAfterCrash(value);
        Assert.Equal(value.GetType(), restored.GetType());
        Assert.Equal(value, restored);
    }

    [Fact]
    public async Task Bytes_KeepTheirTypeAfterCrash() =>
        Assert.Equal(new byte[] { 1, 2, 3 }, Assert.IsType<byte[]>(await ReadAfterCrash(new byte[] { 1, 2, 3 })));

    [Fact]
    public async Task ComplexValue_IsReadWithGet_BeforeAndAfterCrash()
    {
        var order = new Order("ORD-1", 10.5m, ["a", "b"]);
        Assert.Same(order, new Dictionary<string, object> { ["x"] = order }.Get<Order>("x"));

        var payload = new Dictionary<string, object> { ["x"] = await ReadAfterCrash(order), ["n"] = 5 };
        var restored = payload.Get<Order>("x");
        Assert.Equal((order.Id, order.Total), (restored.Id, restored.Total));
        Assert.Equal(order.Lines, restored.Lines);

        restored.Lines.Add("c"); // a change is not lost
        Assert.Equal(3, payload.Get<Order>("x").Lines.Count);

        Assert.Throws<InvalidCastException>(() => payload.Get<long>("n"));
        Assert.Throws<KeyNotFoundException>(() => payload.Get<int>("missing"));
    }

    [Fact]
    public async Task StateSavedByV41_CanBeResumed()
    {
        File.WriteAllText(StateFile, "{\"WorkflowName\":\"flow\",\"CurrentStepIndex\":1,\"Status\":1,\"CompletedSteps\":[\"set\"],"
            + "\"Payload\":{\"s\":\"ORD-1\",\"b\":true,\"n\":5,\"z\":null}}");
        var seen = "";

        await new WorkflowEngine(_dir).RunAsync(new Flow(("set", _ => _log.Add("set")),
            ("use", p => seen = $"{(string)p["s"]} {(bool)p["b"]} {p.Get<int>("n")} {p["z"] is null}")));

        Assert.Equal("ORD-1 True 5 True", seen);
        Assert.Empty(_log);
    }

    private sealed record Order(string Id, decimal Total, List<string> Lines);

    /// <summary>Sets a value in step 1, "crashes" in step 2, and returns what step 2 reads in the next run.</summary>
    private async Task<object> ReadAfterCrash(object value)
    {
        object? read = null;
        var crash = true;
        var flow = new Flow(
            ("set", p => p["x"] = value),
            ("use", p =>
            {
                if (crash) File.Copy(StateFile, StateFile + ".copy");
                read = p["x"];
            }));
        await new WorkflowEngine(_dir).RunAsync(flow);
        Assert.Same(value, read);

        crash = false;
        File.Move(StateFile + ".copy", StateFile, true);
        Assert.Equal(WorkflowStatus.Completed, (await new WorkflowEngine(_dir).RunAsync(flow)).Status);
        return read!;
    }

    private Flow PayFlow() => new(("pay", _ => _log.Add("pay")), ("ship", _ => _log.Add("ship")));

    private sealed class Flow(params (string Name, Action<Dictionary<string, object>> Do)[] steps) : IWorkflowModule
    {
        public string Name => "flow";
        public string Description => "flow";
        public IReadOnlyList<string> Commands => [];
        public string Execute(string command, string[] args) => "";

        public IReadOnlyList<WorkflowStep> DefineSteps() =>
        [
            .. steps.Select(s => new WorkflowStep
            {
                Name = s.Name,
                Execute = payload =>
                {
                    s.Do(payload);
                    return Task.FromResult(true);
                }
            })
        ];
    }
}
