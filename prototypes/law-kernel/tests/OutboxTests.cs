using Xunit;

namespace LawKernel.Tests;

/// <summary>Obligations R8 to R12 of docs/specification/law-kernel.md, section 6.1.</summary>
public sealed class OutboxTests : IDisposable
{
    private const string Order = "r.sales/order";
    private const string Post = "r.ledger/post";
    private const string Orders = "r.sales.orders";
    private const string Entries = "r.ledger.entries";

    private static readonly Placement Remote = new()
    {
        Hosts = new Dictionary<string, string> { ["r.ledger"] = "other" },
        Stores = new Dictionary<string, string> { ["r.ledger"] = "other" }
    };

    private readonly string _directory = Directory.CreateTempSubdirectory("ua-test-").FullName;

    public void Dispose()
    {
        Runtime.ReleaseFiles(_directory, Remote, Model());
        Directory.Delete(_directory, recursive: true);
    }

    /// <summary>Passes requests to another runtime, unless the host is down.</summary>
    private sealed class Link : IRemote
    {
        public Runtime? Target { get; set; }

        public Reply Send(string host, string address, string? key, IReadOnlyCollection<string> claims, string input, IReadOnlyCollection<string> owes) =>
            Target?.Execute(address, claims, input, key, owes) ?? throw new HostUnreachableException(host, new IOException("down"));
    }

    private static Unit Model(bool idempotent = true, bool neverRefuses = true, Interaction via = Interaction.Outbox,
        Strength law = Strength.Compensable, string[]? ledgerClaims = null, int? budget = null) => new("r")
    {
        Laws = new() { Invariants = [new("order-has-entry", Orders, Entries, law)], LatencyBudgetMs = budget },
        Children =
        [
            new("sales") { Operations = [new("order") { Writes = [Orders], Uses = [new(Post, via)] }] },
            new("ledger")
            {
                Laws = new() { Claims = ledgerClaims ?? [] },
                Operations = [new("post") { Writes = [Entries], Idempotent = idempotent, NeverRefuses = neverRefuses }]
            }
        ]
    };

    private static Dictionary<string, Handler> Handlers(Func<bool>? orderOk = null, Func<bool>? postOk = null) => new()
    {
        [Order] = c =>
        {
            c.Add(Orders, c.Input, 1);
            c.Use(Post, Interaction.Outbox, c.Input);
            return new Reply(orderOk?.Invoke() ?? true);
        },
        [Post] = c =>
        {
            c.Add(Entries, c.Input, 1);
            return postOk?.Invoke() ?? true ? new Reply(true) : new Reply(false, "period closed");
        }
    };

    private Runtime Start(Unit root, Placement place, Dictionary<string, Handler> handlers, string host = "default", IRemote? remote = null)
    {
        Runtime.CreateStores(root, place, _directory);
        return new(root, place, handlers, _directory, host, remote);
    }

    private static (long Orders, long Entries, int Waiting) Look(Runtime r) => (r.Sum(Orders), r.Sum(Entries), r.Undelivered().Count);

    [Fact]
    public void Criterion3_Sender_works_while_the_target_host_is_down()
    {
        var link = new Link();
        var sales = Start(Model(), Remote, Handlers(), remote: link);
        Assert.True(sales.Execute(Order, [], "a").Ok);
        Assert.True(sales.Execute(Order, [], "b").Ok);
        sales.Relay();
        Assert.Equal((2, 0, 2), Look(sales));

        link.Target = Start(Model(), Remote, Handlers(), "other");
        sales.Relay();
        sales.Relay();
        Assert.Equal((2, 2, 0), Look(sales));
    }

    [Fact]
    public void Execute_does_not_deliver()
    {
        var sales = Start(Model(), new(), Handlers());
        sales.Execute(Order, [], "a");
        Assert.Equal((1, 0, 1), Look(sales));
    }

    [Fact]
    public void Refusal_by_the_sender_removes_the_message()
    {
        var sales = Start(Model(), new(), Handlers(orderOk: () => false));
        Assert.False(sales.Execute(Order, [], "a").Ok);
        Assert.Equal((0, 0, 0), Look(sales));
    }

    [Fact]
    public void Broken_promise_keeps_the_message_and_its_reason_until_the_target_is_corrected()
    {
        var open = false;
        var sales = Start(Model(), new(), Handlers(postOk: () => open));
        sales.Execute(Order, [], "a");
        sales.Relay();
        Assert.Equal((1, 0, 1), Look(sales)); // The refused delivery also rolled back its own write.
        Assert.Contains("period closed", Assert.Single(sales.Undelivered()).Error);

        open = true;
        sales.Relay();
        Assert.Equal((1, 1, 0), Look(sales));
    }

    [Fact]
    public void One_bad_message_does_not_stop_the_others()
    {
        var handlers = Handlers();
        var good = handlers[Post];
        handlers[Post] = c => c.Input == "bad" ? throw new FormatException("poison") : good(c);
        var sales = Start(Model(), new(), handlers);
        sales.Execute(Order, [], "bad");
        sales.Execute(Order, [], "good");
        sales.Relay();
        Assert.Equal((2, 1, 1), Look(sales));
    }

    [Fact]
    public void Missing_claim_is_refused_before_the_sender_commits()
    {
        var sales = Start(Model(ledgerClaims: ["ledger.post"]), new(), Handlers());
        Assert.Throws<LawViolationException>(() => sales.Execute(Order, [], "a"));
        Assert.Equal((0, 0, 0), Look(sales));

        sales.Execute(Order, ["ledger.post"], "a");
        sales.Relay();
        Assert.Equal((1, 1, 0), Look(sales));
    }

    [Fact]
    public void Host_leaves_messages_of_another_host_in_a_shared_store()
    {
        // Both hosts send by outbox and share one store.
        var root = Model() with { Operations = [new("audit") { Uses = [new(Post, Interaction.Outbox)] }] };
        var place = new Placement { Hosts = new Dictionary<string, string> { ["r"] = "other", ["r.sales"] = "default" } };
        var sales = Start(root, place, Handlers(), remote: new Link());
        sales.Execute(Order, [], "a");
        Assert.Single(sales.Undelivered());
        Assert.Empty(Start(root, place, Handlers(), "other").Undelivered());
    }

    [Theory]
    [InlineData(true, true, true)]
    [InlineData(false, true, false)]
    [InlineData(true, false, false)]
    public void Checker_needs_a_target_that_is_idempotent_and_never_refuses(bool idempotent, bool neverRefuses, bool admitted) =>
        Assert.Equal(admitted, new Checker(Model(idempotent, neverRefuses)).Check(Remote).Count == 0);

    [Fact]
    public void Checker_refuses_a_target_behind_the_outbox_that_can_refuse()
    {
        Unit Chain(bool last) => new("r")
        {
            Laws = new() { Invariants = [new("i", "r.a.x", "r.c.z", Strength.Compensable)] },
            Children =
            [
                new("a") { Operations = [new("go") { Writes = ["r.a.x"], Uses = [new("r.b/mid", Interaction.Outbox)] }] },
                new("b") { Operations = [new("mid") { Idempotent = true, NeverRefuses = true, Uses = [new("r.c/do", Interaction.Call)] }] },
                new("c") { Operations = [new("do") { Writes = ["r.c.z"], NeverRefuses = last }] }
            ]
        };
        Assert.Empty(new Checker(Chain(true)).Check(new()));
        Assert.Contains("r.b/mid -> r.c/do", Assert.Single(new Checker(Chain(false)).Check(new())).Message);
    }

    [Fact]
    public void Outbox_is_not_strict_and_uses_no_latency_budget()
    {
        Assert.StartsWith("invariant", Assert.Single(new Checker(Model(law: Strength.Strict)).Check(Remote)).Law);
        Assert.Empty(new Checker(Model(budget: 1)).Check(Remote));
    }
}
