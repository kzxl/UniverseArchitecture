using Xunit;

namespace LawKernel.Tests;

/// <summary>Experiment 4: code that leaves out what a law obliges. See docs/specification/law-kernel.md, section 11.2.</summary>
public sealed class OmissionTests : IDisposable
{
    private const string Order = "r.sales/order";
    private const string Reserve = "r.stock/reserve";
    private const string Release = "r.stock/release";
    private const string Orders = "r.sales.orders";
    private const string Used = "r.stock.used";
    private const string SenderRefuses = "sender-refuses";
    private const string TargetRefuses = "target-refuses";

    private readonly string _directory = Directory.CreateTempSubdirectory("ua-test-").FullName;

    public void Dispose()
    {
        Runtime.ReleaseFiles(_directory, Split, Model(Interaction.Reserve));
        Directory.Delete(_directory, recursive: true);
    }

    private static readonly Placement Split = new() { Stores = new Dictionary<string, string> { ["r.stock"] = "other" } };

    private static Unit Model(Interaction via) => new("r")
    {
        Laws = new() { Invariants = [new("order-uses-stock", Orders, Used, via == Interaction.Call ? Strength.Strict : Strength.Compensable)] },
        Children =
        [
            new("sales") { Operations = [new("order") { Writes = [Orders], Uses = [new(Reserve, via)] }] },
            new("stock")
            {
                Operations =
                [
                    new("reserve") { Writes = [Used], Idempotent = true, CompensatedBy = "release", NeverRefuses = via == Interaction.Outbox },
                    new("release") { Writes = [Used], Idempotent = true, NeverRefuses = true }
                ]
            }
        ]
    };

    private static Dictionary<string, Handler> Correct(Interaction via) => new()
    {
        [Order] = c =>
        {
            var reserved = c.Use(Reserve, via, c.Input);
            if (!reserved.Ok) return reserved;
            if (c.Input == SenderRefuses) return new Reply(false, "no credit");
            c.Add(Orders, c.Input, 1);
            return new Reply(true);
        },
        [Reserve] = c =>
        {
            c.Add(Used, c.Input, 1);
            return new Reply(c.Input != TargetRefuses);
        },
        [Release] = c => { c.Add(Used, c.Input, -1); return new Reply(true); }
    };

    private sealed record Fault(string Operation, string Input, Func<Interaction, Handler> Code);

    private static readonly Handler WritesNothing = _ => new Reply(true);

    private static readonly Dictionary<string, Fault> Faults = new()
    {
        ["sender forgets the use"] = new(Order, "a", _ => c => { c.Add(Orders, c.Input, 1); return new Reply(true); }),
        ["sender ignores a refusal"] = new(Order, TargetRefuses, via => c =>
        {
            c.Use(Reserve, via, c.Input);
            c.Add(Orders, c.Input, 1);
            return new Reply(true);
        }),
        ["target writes nothing"] = new(Reserve, "a", _ => WritesNothing),
        ["compensator writes nothing"] = new(Release, SenderRefuses, _ => WritesNothing),
        ["compensator refuses"] = new(Release, SenderRefuses, _ => _ => new Reply(false, "locked")),
    };

    private Runtime Start(Interaction via, Dictionary<string, Handler> handlers, Ablation? ablation = null) =>
        Start(Model(via), via == Interaction.Call ? new() : Split, handlers, ablation);

    private Runtime Start(Unit root, Placement place, Dictionary<string, Handler> handlers, Ablation? ablation = null)
    {
        Runtime.CreateStores(root, place, _directory);
        return new(root, place, handlers, _directory, ablation: ablation);
    }

    /// <summary>Runs one request and one relay pass. Returns true if the runtime gave a signal about the code.</summary>
    private static bool Signals(Runtime runtime, string operation, string input)
    {
        var refused = false;
        try { runtime.Execute(operation, [], input); }
        catch (LawViolationException) { refused = true; }
        runtime.Relay();
        return refused || runtime.Undelivered().Any(m => m.Error is not null);
    }

    [Theory]
    [InlineData("sender forgets the use", Interaction.Call)]
    [InlineData("sender forgets the use", Interaction.Reserve)]
    [InlineData("sender forgets the use", Interaction.Outbox)]
    [InlineData("sender ignores a refusal", Interaction.Call)]
    [InlineData("sender ignores a refusal", Interaction.Reserve)]
    [InlineData("target writes nothing", Interaction.Call)]
    [InlineData("target writes nothing", Interaction.Reserve)]
    [InlineData("target writes nothing", Interaction.Outbox)]
    [InlineData("compensator writes nothing", Interaction.Reserve)]
    [InlineData("compensator refuses", Interaction.Reserve)]
    public void Criteria1And2_Omission_breaks_the_law_only_without_the_check(string name, Interaction via)
    {
        var fault = Faults[name];
        foreach (var check in new[] { true, false })
        {
            var handlers = Correct(via);
            handlers[fault.Operation] = fault.Code(via);
            Assert.Equal(check, Signals(Start(via, handlers, new() { SkipFidelity = !check }), Order, fault.Input));

            var corrected = Start(via, Correct(via));
            corrected.Recover();
            Assert.Equal(check, corrected.Sum(Orders) == corrected.Sum(Used));
            if (!check) continue;

            var before = corrected.Sum(Orders);
            Assert.False(Signals(corrected, Order, "next")); // The fault did not block later work.
            Assert.Equal((before + 1, before + 1), (corrected.Sum(Orders), corrected.Sum(Used)));
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Hidden_exception_of_a_nested_call_does_not_leave_partial_work(bool check)
    {
        var handlers = Correct(Interaction.Call);
        handlers[Reserve] = c => { c.Add(Used, c.Input, 5); throw new FormatException("after a write"); };
        handlers[Order] = c =>
        {
            c.Add(Orders, c.Input, 1);
            try { c.Use(Reserve, Interaction.Call, c.Input); } catch (FormatException) { /* The fault under test. */ }
            return new Reply(true);
        };
        var sales = Start(Interaction.Call, handlers, new() { SkipFidelity = !check });
        Assert.Equal(check, Signals(sales, Order, "a"));
        Assert.Equal((check ? 0 : 1, 0), (sales.Sum(Orders), sales.Sum(Used)));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Owner_of_both_states_must_write_both(bool check)
    {
        var root = new Unit("r")
        {
            Laws = new() { Invariants = [new("i", "r.x", "r.y", Strength.Strict)] },
            Operations = [new("go") { Writes = ["r.x", "r.y"] }]
        };
        var runtime = Start(root, new(), new() { ["r/go"] = c => { c.Add("r.x", "k", 1); return new Reply(true); } }, new() { SkipFidelity = !check });
        Assert.Equal(check, Signals(runtime, "r/go", ""));
        Assert.Equal((check ? 0 : 1, 0), (runtime.Sum("r.x"), runtime.Sum("r.y")));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Obligation_passes_through_an_intermediate_target(bool check)
    {
        var root = new Unit("r")
        {
            Laws = new() { Invariants = [new("i", "r.a.x", "r.c.z", Strength.Compensable)] },
            Children =
            [
                new("a") { Operations = [new("go") { Writes = ["r.a.x"], Uses = [new("r.b/mid", Interaction.Outbox)] }] },
                new("b") { Operations = [new("mid") { Idempotent = true, NeverRefuses = true, Uses = [new("r.c/do", Interaction.Outbox)] }] },
                new("c") { Operations = [new("do") { Writes = ["r.c.z"], Idempotent = true, NeverRefuses = true }] }
            ]
        };
        Dictionary<string, Handler> handlers = new()
        {
            ["r.a/go"] = c => { c.Add("r.a.x", "k", 1); return c.Use("r.b/mid", Interaction.Outbox, ""); },
            ["r.b/mid"] = WritesNothing, // Forgets the next step.
            ["r.c/do"] = c => { c.Add("r.c.z", "k", 1); return new Reply(true); }
        };
        Assert.Equal(check, Signals(Start(root, new(), handlers, new() { SkipFidelity = !check }), "r.a/go", ""));

        handlers["r.b/mid"] = c => c.Use("r.c/do", Interaction.Outbox, "");
        var corrected = Start(root, new(), handlers);
        corrected.Recover();
        corrected.Relay();
        Assert.Equal(check ? 1 : 0, corrected.Sum("r.c.z"));
    }

    [Theory]
    [InlineData(Interaction.Call)]
    [InlineData(Interaction.Reserve)]
    [InlineData(Interaction.Outbox)]
    public void Criterion3_Correct_code_is_never_refused(Interaction via)
    {
        var sales = Start(via, Correct(via));
        string[] inputs = via == Interaction.Outbox ? ["a", SenderRefuses, "b"] : ["a", SenderRefuses, TargetRefuses, "b"];
        foreach (var input in inputs) Assert.False(Signals(sales, Order, input));
        Assert.Equal((2, 2), (sales.Sum(Orders), sales.Sum(Used)));
    }

    [Fact]
    public void Operation_that_changes_nothing_owes_nothing() =>
        Assert.False(Signals(Start(Interaction.Call, new(Correct(Interaction.Call)) { [Order] = WritesNothing }), Order, "a"));

    [Fact]
    public void One_flow_that_cannot_finish_does_not_stop_the_recovery_of_the_others()
    {
        var handlers = Correct(Interaction.Reserve);
        handlers[Release] = _ => new Reply(false, "locked");
        // The keys decide the order of recovery, so the flow that cannot finish comes first.
        Assert.Throws<LawViolationException>(() => Start(Interaction.Reserve, handlers).Execute(Order, [], SenderRefuses, key: "1"));

        var order = handlers[Order];
        handlers[Order] = c => c.Input == "interrupted" ? throw new IOException("stands for a crash") : order(c);
        Assert.Throws<IOException>(() => Start(Interaction.Reserve, handlers).Execute(Order, [], "interrupted", key: "2"));

        handlers[Order] = order;
        var restarted = Start(Interaction.Reserve, handlers);
        Assert.Contains("locked", Assert.Throws<LawViolationException>(restarted.Recover).Message);
        Assert.Equal((1, 2), (restarted.Sum(Orders), restarted.Sum(Used))); // One order, and one hold that is still reported.
    }

    [Fact]
    public void Flow_that_breaks_a_law_reverses_its_reservation_at_once()
    {
        var handlers = Correct(Interaction.Reserve);
        handlers[Order] = c =>
        {
            c.Use(Reserve, Interaction.Reserve, c.Input);
            c.Add(Used, c.Input, 1); // Undeclared.
            return new Reply(true);
        };
        var sales = Start(Interaction.Reserve, handlers);
        Assert.True(Signals(sales, Order, "a"));
        Assert.Equal((0, 0), (sales.Sum(Orders), sales.Sum(Used)));
        sales.Recover(); // Nothing is left to report.
    }

    /// <summary>A transport reports a violation of the target as a refusal, as the pipes of the demo do.</summary>
    private sealed class Link(Func<Runtime> target) : IRemote
    {
        public Reply Send(string host, string address, string? key, IReadOnlyCollection<string> claims, string input, IReadOnlyCollection<string> owes)
        {
            try { return target().Execute(address, claims, input, key, owes); }
            catch (LawViolationException e) { return new Reply(false, e.Message); }
        }
    }

    [Fact]
    public void Remote_compensator_that_refuses_keeps_the_flow_open()
    {
        var place = Split with { Hosts = Split.Stores };
        var (root, handlers) = (Model(Interaction.Reserve), Correct(Interaction.Reserve));
        Runtime.CreateStores(root, place, _directory);
        var sales = new Runtime(root, place, handlers, _directory, remote: new Link(() => new(root, place, handlers, _directory, "other")));

        handlers[Release] = _ => new Reply(false, "locked");
        Assert.True(Signals(sales, Order, SenderRefuses));
        Assert.Equal(1, sales.Sum(Used)); // Held, and reported at each recovery.
        Assert.Throws<LawViolationException>(sales.Recover);

        handlers[Release] = Correct(Interaction.Reserve)[Release];
        sales.Recover();
        Assert.Equal((0, 0), (sales.Sum(Orders), sales.Sum(Used)));
    }

    [Fact]
    public void Checker_needs_a_compensator_that_never_refuses_and_reverses_the_state()
    {
        Unit With(Operation release) => new("r")
        {
            Laws = Model(Interaction.Reserve).Laws,
            Children =
            [
                new("sales") { Operations = [new("order") { Writes = [Orders], Uses = [new(Reserve, Interaction.Reserve)] }] },
                new("stock") { Operations = [new("reserve") { Writes = [Used], Idempotent = true, CompensatedBy = "release" }, release] }
            ]
        };
        var good = new Operation("release") { Writes = [Used], Idempotent = true, NeverRefuses = true };
        Assert.Empty(new Checker(With(good)).Check(Split));
        Assert.Single(new Checker(With(good with { NeverRefuses = false })).Check(Split));
        Assert.Single(new Checker(With(good with { Writes = [] })).Check(Split));
    }

    /// <summary>The check works at the level of a state. This test records what it does not detect.</summary>
    [Fact]
    public void Known_limit_A_forgotten_second_line_is_not_detected()
    {
        var handlers = Correct(Interaction.Call);
        handlers[Order] = c =>
        {
            c.Add(Orders, "line-1", 1);
            c.Add(Orders, "line-2", 1);
            return c.Use(Reserve, Interaction.Call, "line-1");
        };
        var sales = Start(Interaction.Call, handlers);
        Assert.False(Signals(sales, Order, ""));
        Assert.Equal((2, 1), (sales.Sum(Orders), sales.Sum(Used)));
    }
}
