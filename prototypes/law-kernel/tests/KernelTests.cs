using Xunit;

namespace LawKernel.Tests;

public sealed class KernelTests : IDisposable
{
    private readonly string _directory = Directory.CreateTempSubdirectory("ua-test-").FullName;

    public void Dispose()
    {
        Runtime.ReleaseFiles(_directory, new(), Erp.Valid);
        Directory.Delete(_directory, recursive: true);
    }

    private Runtime Start(Unit root, Dictionary<string, Handler> handlers, Ablation? ablation = null)
    {
        Runtime.CreateStores(root, new(), _directory);
        return new Runtime(root, new(), handlers, _directory, ablation: ablation);
    }

    private static Unit Pair(Interaction via, Laws laws) => new("r")
    {
        Laws = laws,
        Children =
        [
            new("a") { Operations = [new("go") { Writes = ["r.a.x"], Uses = [new("r.b/do", via)] }] },
            new("b") { Operations = [new("do") { Writes = ["r.b.y"] }] }
        ]
    };

    private static Laws Law(Strength s) => new() { Invariants = [new("i", "r.a.x", "r.b.y", s)] };

    [Fact]
    public void Refusal_names_the_law_its_owner_and_the_interaction()
    {
        var h2 = Erp.All.Single(c => c.Id == "H2");
        var v = Assert.Single(new Checker(h2.Root).Check(h2.Placement));
        Assert.Equal(("invariant:order-has-stock", "erp.commerce", Erp.CreateOrder), (v.Law, v.DeclaredBy, v.Subject));
        Assert.Contains($"Call {Erp.CreateOrder} -> erp.commerce.inventory/reserve", v.Message);
    }

    [Fact]
    public void Ablation_Law2_Without_inheritance_a_nested_unit_leaks()
    {
        var handlers = new Dictionary<string, Handler> { [Erp.Salary] = _ => new Reply(true, "salary") };
        var kernel = Start(Erp.Valid, handlers);
        Assert.Equal("salary", kernel.Execute(Erp.Salary, ["hr.read"], "").Value);
        Assert.Throws<LawViolationException>(() => kernel.Execute(Erp.Salary, [], ""));
        Assert.Equal("salary", Start(Erp.Valid, handlers, new() { SkipInheritance = true }).Execute(Erp.Salary, [], "").Value);
    }

    [Fact]
    public void Ablation_Law3_Without_fidelity_undeclared_code_breaks_the_invariant()
    {
        // The model declares the call, but the code writes only its own state through an undeclared operation.
        var root = Pair(Interaction.Call, Law(Strength.Strict)) with { };
        var sneaky = new Dictionary<string, Handler>
        {
            ["r.a/go"] = c => { c.Add("r.a.x", "k", 1); return c.Use("r.b/do", Interaction.Event, "lost"); },
            ["r.b/do"] = _ => new Reply(false)
        };
        Assert.Throws<LawViolationException>(() => Start(root, sneaky).Execute("r.a/go", [], ""));
        var unguarded = Start(root, sneaky, new() { SkipFidelity = true });
        Assert.Equal((0, 0), (unguarded.Sum("r.a.x"), unguarded.Sum("r.b.y"))); // The refusal above changed nothing.
        unguarded.Execute("r.a/go", [], "");
        Assert.Equal((1, 0), (unguarded.Sum("r.a.x"), unguarded.Sum("r.b.y")));
    }

    [Fact]
    public void Ablation_Law1_An_undeclared_invariant_is_not_protected() =>
        Assert.Empty(new Checker(Pair(Interaction.Event, Laws.None)).Check(new()));

    [Fact]
    public void Refused_nested_call_reverses_only_the_work_of_the_target()
    {
        var kernel = Start(Pair(Interaction.Call, Laws.None), new()
        {
            ["r.a/go"] = c => { c.Add("r.a.x", "k", 1); c.Use("r.b/do", Interaction.Call, ""); return new Reply(true); },
            ["r.b/do"] = c => { c.Add("r.b.y", "k", 1); return new Reply(false); }
        });
        Assert.True(kernel.Execute("r.a/go", [], "").Ok);
        Assert.Equal((1, 0), (kernel.Sum("r.a.x"), kernel.Sum("r.b.y")));
    }

    [Fact]
    public void Latency_budget_counts_remote_synchronous_hops_only()
    {
        var remote = new Placement { Hosts = new Dictionary<string, string> { ["r.b"] = "other" }, RemoteHopMs = 20 };
        var budget = new Laws { LatencyBudgetMs = 10 };
        Assert.Equal("latency", Assert.Single(new Checker(Pair(Interaction.Call, budget)).Check(remote)).Law);
        Assert.Empty(new Checker(Pair(Interaction.Event, budget)).Check(remote));
        Assert.Empty(new Checker(Pair(Interaction.Call, budget)).Check(new()));
    }

    [Fact]
    public void Unit_cannot_declare_an_invariant_outside_its_subtree()
    {
        var root = new Unit("r") { Children = [new("a") { Laws = Law(Strength.Strict) }, new("b")] };
        Assert.Equal("jurisdiction", Assert.Single(new Checker(root).Check(new())).Law);
    }

    [Theory]
    [InlineData(Strength.None, 1)]
    [InlineData(Strength.Strict, 0)]
    public void Descendant_can_tighten_but_not_loosen_an_invariant(Strength child, int violations)
    {
        var law = new Invariant("i", "r.a.x", "r.a.y", Strength.Compensable);
        var root = new Unit("r")
        {
            Laws = new() { Invariants = [law] },
            Children = [new("a") { Laws = new() { Invariants = [law with { Strength = child }] } }]
        };
        Assert.Equal(violations, new Checker(root).Check(new()).Count(v => v.Law == "tightening"));
    }

    [Fact]
    public void Flow_cannot_mix_reserve_and_call()
    {
        var root = new Unit("r")
        {
            Operations = [new("go") { Uses = [new("r/x", Interaction.Reserve), new("r/y", Interaction.Call)] }, new("x"), new("y")]
        };
        Assert.Equal("mechanism", Assert.Single(new Checker(root).Check(new())).Law);
    }

    [Fact]
    public void Cyclic_uses_terminate()
    {
        var root = new Unit("r")
        {
            Laws = Law(Strength.Strict) with { LatencyBudgetMs = 1 },
            Children =
            [
                new("a") { Operations = [new("go") { Writes = ["r.a.x"], Uses = [new("r.b/do", Interaction.Call)] }] },
                new("b") { Operations = [new("do") { Uses = [new("r.a/go", Interaction.Call)] }] }
            ]
        };
        Assert.Contains("never reaches", Assert.Single(new Checker(root).Check(new())).Message);
    }
}
