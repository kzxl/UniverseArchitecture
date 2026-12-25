using System.Text.Json;

namespace LawKernel;

public sealed class LawViolationException(IReadOnlyList<Violation> violations)
    : Exception(string.Join(Environment.NewLine, violations))
{
    public IReadOnlyList<Violation> Violations { get; } = violations;
}

public sealed class HostUnreachableException(string host, Exception inner) : Exception($"Host '{host}' is unreachable.", inner)
{
    public string Host { get; } = host;
}

public sealed record Reply(bool Ok, string Value = "");

/// <summary>A durable message. The id is also the key of every delivery.</summary>
/// <param name="Owes">States that the target must cover, because the sender relies on them.</param>
/// <param name="Error">Why the target did not accept the last delivery.</param>
public sealed record Message(string Id, string Sender, string Target, string Claims, string Input, string Owes, string? Error = null);

public delegate Reply Handler(IOperationContext context);

/// <summary>Everything that a handler can do. The runtime refuses what the operation does not declare (Law 3).</summary>
public interface IOperationContext
{
    string Input { get; }
    Reply Use(string target, Interaction via, string input);
    long Get(string state, string key);
    void Add(string state, string key, long delta);
}

/// <summary>Sends one request to another host. Throws <see cref="HostUnreachableException"/> if the outcome is unknown.</summary>
public interface IRemote
{
    /// <param name="owes">States that the target must cover before it commits (R14).</param>
    Reply Send(string host, string address, string? key, IReadOnlyCollection<string> claims, string input, IReadOnlyCollection<string> owes);
}

/// <summary>Turns off single laws, so that an experiment can show what each law prevents. Not for normal use.</summary>
public sealed record Ablation
{
    public bool SkipCheck { get; init; }
    public bool SkipInheritance { get; init; }
    public bool SkipFidelity { get; init; }
    public bool SkipDeduplication { get; init; }
}

/// <summary>
/// Reference runtime on SQLite. One instance serves one host. It implements obligations R1 to R15
/// of docs/specification/law-kernel.md, section 6.1.
/// </summary>
public sealed class Runtime
{
    private static readonly TimeSpan RetryDelay = TimeSpan.FromMilliseconds(25);

    private readonly Checker _checker;
    private readonly Placement _placement;
    private readonly IReadOnlyDictionary<string, Handler> _handlers;
    private readonly string _host;
    private readonly string _directory;
    private readonly IRemote? _remote;
    private readonly Action<string> _reached;
    private readonly Ablation _ablation;

    /// <param name="reached">Called at every commit and message point. The evidence lab kills the process here.</param>
    public Runtime(Unit root, Placement placement, IReadOnlyDictionary<string, Handler> handlers, string directory,
        string host = "default", IRemote? remote = null, Action<string>? reached = null, Ablation? ablation = null)
    {
        _checker = new Checker(root);
        (_placement, _handlers, _directory, _host, _remote) = (placement, handlers, directory, host, remote);
        _reached = reached ?? (_ => { });
        _ablation = ablation ?? new Ablation();
        var violations = _checker.Check(placement);
        if (violations.Count > 0 && !_ablation.SkipCheck) throw new LawViolationException(violations);
    }

    /// <summary>Runs one operation of this host. A key makes the request repeatable.</summary>
    /// <param name="owes">States that the operation must cover, because the sender relies on them (R14).</param>
    public Reply Execute(string address, IReadOnlyCollection<string> claims, string input, string? key = null, IReadOnlyCollection<string>? owes = null)
    {
        owes ??= [];
        var (unit, op) = Authorize(address, claims);
        return op.IsFlow
            ? StartFlow(address, unit, claims, input, key ?? Guid.NewGuid().ToString("N"), owes)
            : RunTransaction(address, unit, op, claims, input, key, owes);
    }

    /// <summary>
    /// Completes all flows that a crash interrupted (R6), and then delivers stored messages.
    /// It throws at the end if a flow could not finish because its code breaks a law (R15).
    /// </summary>
    public void Recover()
    {
        var violations = new List<Violation>();
        foreach (var store in LocalStores(op => op.IsFlow))
        {
            using var session = new Session(_directory, store);
            foreach (var id in session.OpenFlows())
                try { RunFlow(store, id); }
                catch (LawViolationException e) { violations.AddRange(e.Violations); }
        }
        Relay();
        if (violations.Count > 0) throw new LawViolationException(violations);
    }

    /// <summary>
    /// Tries each stored message of this host once (R9, R11, R12). The host calls this from one background loop,
    /// so that a slow or stopped target never delays the sender.
    /// </summary>
    public void Relay()
    {
        var unreachable = new HashSet<string>();
        foreach (var store in LocalStores(op => op.Uses.Any(u => u.Via == Interaction.Outbox)))
            foreach (var message in Undelivered(store).Where(m => !unreachable.Contains(HostOf(m.Target))))
                try { Deliver(store, message); }
                catch (HostUnreachableException e) { unreachable.Add(e.Host); }
    }

    private void Deliver(string store, Message message)
    {
        string? error;
        try
        {
            var reply = Send(message.Target, Parse(message.Claims), message.Input, message.Id, Parse(message.Owes));
            error = reply.Ok ? null : reply.Value;
        }
        catch (Exception e) when (e is not HostUnreachableException) { error = e.Message; } // One bad message must not stop the others.
        _reached($"after-delivery {message.Target}");

        if (error is not null && error == message.Error) return;
        using var session = new Session(_directory, store);
        if (error is null) session.DeleteMessage(message.Id);
        else session.SetError(message.Id, error);
        session.Commit();
    }

    /// <summary>Messages that this host still has to deliver, with the reason if a target did not accept one.</summary>
    public IReadOnlyList<Message> Undelivered() =>
        [.. LocalStores(op => op.Uses.Any(u => u.Via == Interaction.Outbox)).SelectMany(Undelivered)];

    /// <summary>Two hosts can share one store, so each host takes only the messages of its own operations.</summary>
    private IEnumerable<Message> Undelivered(string store)
    {
        using var session = new Session(_directory, store);
        return session.Messages().Where(m => HostOf(m.Sender) == _host);
    }

    private IReadOnlyList<string> LocalStores(Func<Operation, bool> uses) =>
        [.. _checker.Operations.Values.Where(o => uses(o.Op) && _placement.HostOf(o.UnitPath) == _host)
            .Select(o => _placement.StoreOf(o.UnitPath)).Distinct()];

    private string HostOf(string address) => _placement.HostOf(_checker.Operations[address].UnitPath);

    /// <summary>Checks the claims now, because the sender cannot take the work back after its commit (R10).</summary>
    private Message Compose(string sender, string target, IReadOnlyCollection<string> claims, string input, IReadOnlyCollection<string> owes)
    {
        Authorize(target, claims);
        return new(Guid.NewGuid().ToString("N"), sender, target, JsonSerializer.Serialize(claims), input, JsonSerializer.Serialize(owes));
    }

    private static string[] Parse(string list) => JsonSerializer.Deserialize<string[]>(list)!;

    /// <summary>Creates the stores that this placement uses.</summary>
    public static void CreateStores(Unit root, Placement placement, string directory)
    {
        foreach (var store in new Checker(root).Operations.Values.Select(o => placement.StoreOf(o.UnitPath)).Append("default").Distinct())
            Session.Create(directory, store);
    }

    /// <summary>Closes pooled connections, so that the files of these stores can be deleted.</summary>
    public static void ReleaseFiles(string directory, Placement placement, Unit root)
    {
        foreach (var store in new Checker(root).Operations.Values.Select(o => placement.StoreOf(o.UnitPath)).Append("default").Distinct())
            Session.Release(directory, store);
    }

    /// <summary>Sets up or inspects data from outside the laws, for tests and tools.</summary>
    public static void Seed(string directory, string store, string state, string key, long value)
    {
        using var session = new Session(directory, store);
        session.Add(state, key, value);
        session.Commit();
    }

    public long Sum(string state)
    {
        using var session = new Session(_directory, _placement.StoreOf(Checker.OwnerOf(state)));
        return session.Sum(state);
    }

    private (string Unit, Operation Op) Authorize(string address, IReadOnlyCollection<string> claims)
    {
        if (!_checker.Operations.TryGetValue(address, out var entry))
            throw new KeyNotFoundException($"Unknown operation '{address}'.");
        var needed = _ablation.SkipInheritance ? _checker.OwnClaims(entry.UnitPath) : _checker.EffectiveClaims(entry.UnitPath);
        var missing = needed.Except(claims).ToList();
        return missing.Count == 0 ? entry
            : throw Refuse("authority", entry.UnitPath, address, $"caller lacks claims: {string.Join(", ", missing)}.");
    }

    private static LawViolationException Refuse(string law, string by, string subject, string message) =>
        new([new Violation(law, by, subject, message)]);

    /// <summary>Runs the handler. Law 3 also covers the promise that an operation never refuses.</summary>
    private Reply Invoke(string address, string unit, Operation op, IOperationContext context, Work work)
    {
        work.ReliedOn.UnionWith(_checker.Obligations.Where(o => op.Writes.Contains(o.Invariant.When)).Select(o => o.Invariant.Requires));
        var reply = _handlers[address](context);
        if (!reply.Ok && op.NeverRefuses && !_ablation.SkipFidelity)
            throw Refuse("fidelity", unit, address, $"refused a request, but it declares that it never refuses: {reply.Value}");
        return reply;
    }

    // ---- Obligations (R13, R14) ----

    /// <summary>What one transaction or flow did, and what it must do before it commits.</summary>
    private sealed class Work(IReadOnlyCollection<string> owes)
    {
        public IReadOnlyCollection<string> Owes => owes;

        /// <summary>States that a target can be responsible for: those owed to the sender, and those that a law requires.</summary>
        public HashSet<string> ReliedOn { get; } = [.. owes];
        public HashSet<string> Written { get; private set; } = [];

        /// <summary>States that a successful reservation or a stored message covers.</summary>
        public HashSet<string> Delegated { get; private set; } = [];

        public (HashSet<string>, HashSet<string>) Save() => ([.. Written], [.. Delegated]);
        public void Restore((HashSet<string> Written, HashSet<string> Delegated) saved) => (Written, Delegated) = saved;
        public bool Covers(string state) => Written.Contains(state) || Delegated.Contains(state);
    }

    /// <summary>The part of the relied-on states that the target can write.</summary>
    private string[] OwedBy(string target, Work work) => [.. work.ReliedOn.Intersect(_checker.Reach(target))];

    /// <summary>Law 3 also refuses work that leaves out what a law obliges.</summary>
    private void DemandComplete(Work work, string address, string unit)
    {
        if (_ablation.SkipFidelity) return;
        List<Violation> missing =
        [
            .. _checker.Obligations.Where(o => work.Written.Contains(o.Invariant.When) && !work.Covers(o.Invariant.Requires))
                .Select(o => new Violation($"invariant:{o.Invariant.Name}", o.DeclaredBy, address, $"the code wrote '{o.Invariant.When}', but left out '{o.Invariant.Requires}'.")),
            .. work.Owes.Where(s => !work.Covers(s))
                .Select(s => new Violation("fidelity", unit, address, $"the sender relies on a write of '{s}', but the code left it out."))
        ];
        if (missing.Count > 0) throw new LawViolationException(missing);
    }

    // ---- Transactions (R1, R2, R4) ----

    private Reply RunTransaction(string address, string unit, Operation op, IReadOnlyCollection<string> claims, string input,
        string? key, IReadOnlyCollection<string> owes)
    {
        using var session = new Session(_directory, _placement.StoreOf(unit));
        var deduplicate = key is not null && op.Idempotent && !_ablation.SkipDeduplication;
        if (deduplicate && session.FindReply(key!) is { } earlier) return earlier;

        var events = new List<(string Target, string Input)>();
        var work = new Work(owes);
        var reply = Invoke(address, unit, op, new TransactionContext(this, session, address, unit, op, claims, input, events, work), work);
        if (!reply.Ok) return reply; // The session rolls back when it is disposed.
        DemandComplete(work, address, unit);

        if (deduplicate) session.StoreReply(key!, reply);
        _reached($"before-commit {address}");
        session.Commit();
        _reached($"after-commit {address}");
        Publish(events, claims);
        return reply;
    }

    /// <summary>Events exist only in memory until they are sent. This is why an event gives no guarantee.</summary>
    private void Publish(List<(string Target, string Input)> events, IReadOnlyCollection<string> claims)
    {
        foreach (var (target, input) in events)
        {
            _reached($"before-event {target}");
            try { Send(target, claims, input, null, []); }
            catch (HostUnreachableException) { /* Fire and forget. */ }
        }
    }

    private Reply Send(string target, IReadOnlyCollection<string> claims, string input, string? key, IReadOnlyCollection<string> owes)
    {
        var host = HostOf(target);
        if (host == _host) return Execute(target, claims, input, key, owes);
        return (_remote ?? throw new InvalidOperationException("No remote transport is configured."))
            .Send(host, target, key, claims, input, owes);
    }

    // ---- Flows (R3 to R6) ----

    private Reply StartFlow(string address, string unit, IReadOnlyCollection<string> claims, string input, string id, IReadOnlyCollection<string> owes)
    {
        var store = _placement.StoreOf(unit);
        using (var session = new Session(_directory, store))
        {
            session.BeginFlow(id, address, JsonSerializer.Serialize(claims), input, JsonSerializer.Serialize(owes));
            session.Commit();
        }
        _reached($"after-intent {address}");
        var (reply, violation) = RunFlow(store, id);
        return violation is null ? reply : throw violation;
    }

    /// <summary>
    /// Runs the handler from the start. Recorded replies are replayed, so finished steps do not run again.
    /// A flow whose code breaks a law ends as refused, so that its reservations are reversed (R15).
    /// </summary>
    private (Reply Reply, LawViolationException? Violation) RunFlow(string store, string id)
    {
        using var session = new Session(_directory, store);
        var flow = session.LoadFlow(id);
        if (flow.Status != "open") return (new Reply(flow.Status == "done", flow.Value), null);

        var claims = Parse(flow.Claims);
        var (unit, op) = _checker.Operations[flow.Address];
        var work = new Work(Parse(flow.Owes));
        var context = new FlowContext(this, store, id, flow.Address, unit, op, claims, flow.Input, work);
        Reply reply;
        LawViolationException? violation = null;
        try
        {
            reply = Invoke(flow.Address, unit, op, context, work);
            if (reply.Ok) DemandComplete(work, flow.Address, unit);
        }
        catch (LawViolationException e) when (!op.NeverRefuses) // Otherwise the flow stays open.
        {
            (reply, violation) = (new Reply(false, e.Message), e);
        }
        if (!reply.Ok) Compensate(context, claims, id);

        if (reply.Ok)
        {
            foreach (var (state, key, delta) in context.Writes) session.Add(state, key, delta);
            foreach (var message in context.Messages) session.Post(message);
        }
        session.EndFlow(id, reply.Ok ? "done" : "refused", reply.Value);
        _reached($"before-commit {flow.Address}");
        session.Commit();
        _reached($"after-commit {flow.Address}");
        if (reply.Ok) Publish(context.Events, claims);
        return (reply, violation);
    }

    private void Compensate(FlowContext context, string[] claims, string id)
    {
        foreach (var (step, target, input, owes) in Enumerable.Reverse(context.Reserved))
        {
            var (unit, op) = _checker.Operations[target];
            if (op.CompensatedBy is null) continue;
            var undo = $"{unit}/{op.CompensatedBy}";
            var reply = SendUntilAnswered(undo, claims, input, $"{id}:{step}:undo", owes);
            if (!reply.Ok && !_ablation.SkipFidelity) // The flow stays open, so the reservation is not forgotten.
                throw Refuse("fidelity", unit, undo, $"did not reverse a reservation: {reply.Value}");
            _reached($"after-undo {target}");
        }
    }

    private Reply SendUntilAnswered(string target, IReadOnlyCollection<string> claims, string input, string key, IReadOnlyCollection<string> owes)
    {
        for (var attempt = 0; ; attempt++)
        {
            try { return Send(target, claims, input, key, owes); }
            catch (HostUnreachableException) when (attempt < 400) { Thread.Sleep(RetryDelay); }
        }
    }

    // ---- Handler contexts (R1, R7, Law 3) ----

    private abstract class Context(Runtime runtime, string address, string unit, Operation op, string input) : IOperationContext
    {
        public string Input => input;
        protected Runtime Runtime => runtime;

        public Reply Use(string target, Interaction via, string value)
        {
            Demand(op.Uses.Contains(new Use(target, via)), $"undeclared {via} to '{target}'");
            return Interact(target, via, value);
        }

        public long Get(string state, string key)
        {
            Demand(op.Reads.Contains(state) || op.Writes.Contains(state), $"undeclared read of '{state}'");
            return Read(state, key);
        }

        public void Add(string state, string key, long delta)
        {
            Demand(op.Writes.Contains(state), $"undeclared write to '{state}'");
            Write(state, key, delta);
        }

        private void Demand(bool declared, string action)
        {
            if (!declared && !runtime._ablation.SkipFidelity) throw Refuse("fidelity", unit, address, action + ".");
        }

        protected abstract Reply Interact(string target, Interaction via, string value);
        protected abstract long Read(string state, string key);
        protected abstract void Write(string state, string key, long delta);
    }

    private sealed class TransactionContext(Runtime runtime, Session session, string address, string unit, Operation op,
        IReadOnlyCollection<string> claims, string input, List<(string, string)> events, Work work)
        : Context(runtime, address, unit, op, input)
    {
        private readonly string _unit = unit;
        private readonly string _address = address;

        protected override Reply Interact(string target, Interaction via, string value)
        {
            if (via == Interaction.Event)
            {
                events.Add((target, value));
                return new Reply(true);
            }
            if (via == Interaction.Outbox)
            {
                var owes = Runtime.OwedBy(target, work);
                session.Post(Runtime.Compose(_address, target, claims, value, owes));
                work.Delegated.UnionWith(owes);
                return new Reply(true);
            }

            var (targetUnit, targetOp) = Runtime.Authorize(target, claims);
            var joins = !targetOp.IsFlow
                && Runtime._placement.HostOf(targetUnit) == Runtime._host
                && Runtime._placement.StoreOf(targetUnit) == Runtime._placement.StoreOf(_unit);
            if (!joins)
            {
                try { return Runtime.Send(target, claims, value, null, []); }
                catch (HostUnreachableException e) { return new Reply(false, e.Message); }
            }

            var (savepoint, published, saved) = (session.Savepoint(), events.Count, work.Save());
            var ok = false;
            try
            {
                var reply = Runtime.Invoke(target, targetUnit, targetOp,
                    new TransactionContext(Runtime, session, target, targetUnit, targetOp, claims, value, events, work), work);
                ok = reply.Ok;
                return reply;
            }
            finally
            {
                if (!ok) // Also after an exception, because the caller can catch it and continue.
                {
                    session.RollbackTo(savepoint);
                    events.RemoveRange(published, events.Count - published);
                    work.Restore(saved);
                }
            }
        }

        protected override long Read(string state, string key) => session.Get(state, key);

        protected override void Write(string state, string key, long delta)
        {
            session.Add(state, key, delta);
            work.Written.Add(state);
        }
    }

    private sealed class FlowContext(Runtime runtime, string store, string id, string address, string unit, Operation op,
        IReadOnlyCollection<string> claims, string input, Work work) : Context(runtime, address, unit, op, input)
    {
        private readonly string _address = address;
        private int _step;

        public List<(string State, string Key, long Delta)> Writes { get; } = [];
        public List<(string Target, string Input)> Events { get; } = [];
        public List<Message> Messages { get; } = [];
        public List<(int Step, string Target, string Input, string[] Owes)> Reserved { get; } = [];

        protected override Reply Interact(string target, Interaction via, string value)
        {
            if (via == Interaction.Event)
            {
                Events.Add((target, value));
                return new Reply(true);
            }
            if (via == Interaction.Outbox)
            {
                var promised = Runtime.OwedBy(target, work);
                Messages.Add(Runtime.Compose(_address, target, claims, value, promised));
                work.Delegated.UnionWith(promised);
                return new Reply(true);
            }
            if (via == Interaction.Call) // Not admissible in 0.2. It exists so that the lab can test it.
                return Runtime.Send(target, claims, value, null, []);

            var step = _step++;
            var owes = Runtime.OwedBy(target, work);
            using var session = new Session(Runtime._directory, store);
            if (session.FindReply($"{id}:{step}:reply") is not { } reply)
            {
                session.Dispose(); // Do not hold a lock during the send.
                reply = Runtime.SendUntilAnswered(target, claims, value, $"{id}:{step}", owes);
                SaveReply(step, reply);
            }
            if (reply.Ok)
            {
                Reserved.Add((step, target, value, owes));
                work.Delegated.UnionWith(owes);
            }
            return reply;
        }

        private void SaveReply(int step, Reply reply)
        {
            using var session = new Session(Runtime._directory, store);
            session.StoreReply($"{id}:{step}:reply", reply);
            session.Commit();
            Runtime._reached($"after-reply step {step}");
        }

        protected override long Read(string state, string key)
        {
            using var session = new Session(Runtime._directory, store);
            return session.Get(state, key) + Writes.Where(w => w.State == state && w.Key == key).Sum(w => w.Delta);
        }


        protected override void Write(string state, string key, long delta)
        {
            Writes.Add((state, key, delta));
            work.Written.Add(state);
        }
    }
}
