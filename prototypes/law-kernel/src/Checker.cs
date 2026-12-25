using System.Collections.Concurrent;

namespace LawKernel;

/// <summary>Decides whether a system is admissible under a placement. See docs/specification/law-kernel.md.</summary>
public sealed class Checker
{
    private readonly record struct Node(string Path, Unit Unit, string? Parent);

    private readonly Dictionary<string, Node> _units = [];
    private readonly Dictionary<string, (string UnitPath, Operation Op)> _operations = [];
    private readonly ConcurrentDictionary<string, IReadOnlySet<string>> _reach = [];

    public Checker(Unit root)
    {
        Index(root, null);
        Obligations = [.. _units.Values.SelectMany(n => n.Unit.Laws.Invariants.Select(i => (n.Path, i))).Where(o => o.i.Strength > Strength.None)];
    }

    /// <summary>All invariants that bind the code, with the unit that declares each one.</summary>
    public IReadOnlyList<(string DeclaredBy, Invariant Invariant)> Obligations { get; }

    public IReadOnlyDictionary<string, (string UnitPath, Operation Op)> Operations => _operations;

    /// <summary>Guarantee of one interaction (specification, section 5). The evidence lab must confirm this table.</summary>
    public static Strength GuaranteeOf(Interaction via, bool sameHost, bool sameStore, bool safeTarget) => via switch
    {
        Interaction.Call when sameHost && sameStore => Strength.Strict,
        Interaction.Reserve or Interaction.Outbox when safeTarget => Strength.Compensable,
        _ => Strength.None
    };

    /// <summary>
    /// A retry must be harmless. Also, the compensator of a reservation must always reverse <paramref name="state"/>,
    /// and an outbox target must never refuse, because the sender has already committed.
    /// </summary>
    public bool IsSafeTarget(string address, Interaction via, string state)
    {
        var (unit, op) = _operations[address];
        if (via == Interaction.Outbox) return op.Idempotent && op.NeverRefuses;
        return op.Idempotent && op.CompensatedBy is { } name
            && _operations.TryGetValue($"{unit}/{name}", out var undo) && undo.Op.Idempotent && undo.Op.NeverRefuses
            && Reach($"{unit}/{name}").Contains(state);
    }

    /// <summary>States that an operation writes, directly or through the operations that it uses.</summary>
    public IReadOnlySet<string> Reach(string address) => _reach.GetOrAdd(address, start =>
    {
        var (states, visited, open) = (new HashSet<string>(), new HashSet<string> { start }, new Stack<string>([start]));
        while (open.TryPop(out var next))
        {
            if (!_operations.TryGetValue(next, out var entry)) continue;
            states.UnionWith(entry.Op.Writes);
            foreach (var use in entry.Op.Uses.Where(u => visited.Add(u.Target))) open.Push(use.Target);
        }
        return states;
    });

    /// <summary>Claims of the unit and all of its ancestors (Law 2: union).</summary>
    public IReadOnlySet<string> EffectiveClaims(string unitPath) =>
        Lineage(unitPath).SelectMany(n => n.Unit.Laws.Claims).ToHashSet(StringComparer.Ordinal);

    /// <summary>Claims of the unit alone. Only the ablation of Law 2 uses this.</summary>
    internal IReadOnlySet<string> OwnClaims(string unitPath) => _units[unitPath].Unit.Laws.Claims.ToHashSet(StringComparer.Ordinal);

    public IReadOnlyList<Violation> Check(Placement placement)
    {
        var found = new List<Violation>();
        CheckReferences(found);
        if (found.Count > 0) return found; // The graph is not usable, so later checks have no meaning.

        CheckOwnership(found);
        CheckMechanisms(found);
        CheckTightening(found);
        CheckLatency(placement, found);
        CheckInvariants(placement, found);
        return found;
    }

    private void Index(Unit unit, string? parent)
    {
        var path = parent is null ? unit.Name : $"{parent}.{unit.Name}";
        if (!_units.TryAdd(path, new Node(path, unit, parent)))
            throw new ArgumentException($"Duplicate unit '{path}'.");
        foreach (var op in unit.Operations)
            if (!_operations.TryAdd($"{path}/{op.Name}", (path, op)))
                throw new ArgumentException($"Duplicate operation '{path}/{op.Name}'.");
        foreach (var child in unit.Children) Index(child, path);
    }

    private IEnumerable<Node> Lineage(string unitPath)
    {
        for (string? p = unitPath; p is not null; p = _units[p].Parent) yield return _units[p];
    }

    private void CheckReferences(List<Violation> found)
    {
        foreach (var (address, (unit, op)) in _operations)
            foreach (var use in op.Uses.Where(u => !_operations.ContainsKey(u.Target)))
                found.Add(new("reference", unit, address, $"uses unknown operation '{use.Target}'."));
    }

    private void CheckOwnership(List<Violation> found)
    {
        foreach (var (address, (unit, op)) in _operations)
            foreach (var state in op.Writes.Union(op.Reads).Where(s => OwnerOf(s) != unit))
                found.Add(new("ownership", OwnerOf(state), address, $"touches '{state}', which it does not own."));
    }

    private void CheckMechanisms(List<Violation> found)
    {
        foreach (var (address, (unit, op)) in _operations)
        {
            if (op.IsFlow && op.Uses.Any(u => u.Via == Interaction.Call))
                found.Add(new("mechanism", unit, address, "uses both Reserve and Call."));
            if (op.CompensatedBy is { } undo && !_operations.ContainsKey($"{unit}/{undo}"))
                found.Add(new("reference", unit, address, $"names an unknown compensator '{undo}'."));
        }
    }

    private void CheckTightening(List<Violation> found)
    {
        foreach (var node in _units.Values)
        {
            foreach (var inv in node.Unit.Laws.Invariants)
            {
                foreach (var state in new[] { inv.When, inv.Requires }.Where(s => !IsInside(OwnerOf(s), node.Path)))
                    found.Add(new("jurisdiction", node.Path, inv.Name, $"covers '{state}', which is outside the declaring unit."));

                var looser = Lineage(node.Path).Skip(1)
                    .FirstOrDefault(a => a.Unit.Laws.Invariants.Any(i => i.Name == inv.Name && i.Strength > inv.Strength));
                if (looser.Unit is not null)
                    found.Add(new("tightening", looser.Path, node.Path, $"loosens invariant '{inv.Name}'."));
            }

            if (node.Unit.Laws.LatencyBudgetMs is not { } own) continue;
            var stricter = Lineage(node.Path).Skip(1).FirstOrDefault(a => a.Unit.Laws.LatencyBudgetMs < own);
            if (stricter.Unit is not null)
                found.Add(new("tightening", stricter.Path, node.Path, "loosens the latency budget."));
        }
    }

    private void CheckLatency(Placement placement, List<Violation> found)
    {
        foreach (var (address, (unit, _)) in _operations)
        {
            var law = Lineage(unit).Where(n => n.Unit.Laws.LatencyBudgetMs is not null)
                .OrderBy(n => n.Unit.Laws.LatencyBudgetMs).FirstOrDefault();
            if (law.Unit is null) continue;
            var cost = SyncCost(address, placement, []);
            if (cost > law.Unit.Laws.LatencyBudgetMs)
                found.Add(new("latency", law.Path, address, $"needs {cost} ms of network time, budget is {law.Unit.Laws.LatencyBudgetMs} ms."));
        }
    }

    private int SyncCost(string address, Placement placement, HashSet<string> active)
    {
        if (!active.Add(address)) return 0;
        var (unit, op) = _operations[address];
        var cost = op.Uses.Where(u => u.Via is not (Interaction.Event or Interaction.Outbox)).Sum(u =>
            (placement.HostOf(unit) == placement.HostOf(_operations[u.Target].UnitPath) ? 0 : placement.RemoteHopMs)
            + SyncCost(u.Target, placement, active));
        active.Remove(address);
        return cost;
    }

    private void CheckInvariants(Placement placement, List<Violation> found)
    {
        foreach (var node in _units.Values)
            foreach (var inv in node.Unit.Laws.Invariants)
                foreach (var (address, (_, op)) in _operations.Where(o => o.Value.Op.Writes.Contains(inv.When)))
                {
                    if (op.Writes.Contains(inv.Requires)) continue; // One unit and one transaction.
                    var chains = Chains(address, inv.Requires, placement, [], [address]).ToList();
                    if (chains.Count == 0)
                        found.Add(new($"invariant:{inv.Name}", node.Path, address, $"writes '{inv.When}' but never reaches a write of '{inv.Requires}'."));
                    foreach (var chain in chains)
                    {
                        var (strength, weakest) = Combine(chain);
                        if (strength < inv.Strength)
                            found.Add(new($"invariant:{inv.Name}", node.Path, address, $"needs {inv.Strength}, but {weakest} gives {strength}."));
                    }
                }
    }

    private readonly record struct Link(Interaction Via, Strength Strength, bool TargetNeverRefuses, string Text);

    /// <summary>
    /// Chain rules of section 5: all Strict, or one compensable reservation followed by Strict links,
    /// or Strict and outbox links in which no target after the first outbox can refuse.
    /// </summary>
    private static (Strength Strength, string Weakest) Combine(IReadOnlyList<Link> chain)
    {
        Link? compensable = null;
        foreach (var link in chain)
        {
            var isFirst = link == chain[0];
            var broken = link.Strength == Strength.None
                || (link.Via == Interaction.Reserve && !isFirst)
                || (link.Via == Interaction.Outbox && compensable?.Via == Interaction.Reserve)
                || (compensable?.Via == Interaction.Outbox && !link.TargetNeverRefuses);
            if (broken) return (Strength.None, link.Text);
            if (link.Strength == Strength.Compensable) compensable ??= link;
        }
        return compensable is { } weakest ? (Strength.Compensable, weakest.Text) : (Strength.Strict, chain[0].Text);
    }

    /// <summary>All use chains that reach a writer of <paramref name="state"/>.</summary>
    private IEnumerable<IReadOnlyList<Link>> Chains(
        string address, string state, Placement placement, IReadOnlyList<Link> soFar, HashSet<string> visited)
    {
        var (unit, op) = _operations[address];
        foreach (var use in op.Uses.Where(u => !visited.Contains(u.Target)))
        {
            var (targetUnit, target) = _operations[use.Target];
            var sameHost = placement.HostOf(unit) == placement.HostOf(targetUnit);
            var sameStore = placement.StoreOf(unit) == placement.StoreOf(targetUnit);
            var safe = IsSafeTarget(use.Target, use.Via, state);
            Link[] chain = [.. soFar, new(use.Via, GuaranteeOf(use.Via, sameHost, sameStore, safe), target.NeverRefuses,
                $"{use.Via} {address} -> {use.Target} (same host: {sameHost}, same store: {sameStore}, safe target: {safe}, never refuses: {target.NeverRefuses})")];

            if (target.Writes.Contains(state)) yield return chain;
            foreach (var longer in Chains(use.Target, state, placement, chain, [.. visited, use.Target]))
                yield return longer;
        }
    }

    public static string OwnerOf(string state) => state[..state.LastIndexOf('.')];
    private static bool IsInside(string path, string ancestor) => path == ancestor || path.StartsWith(ancestor + ".", StringComparison.Ordinal);
}
