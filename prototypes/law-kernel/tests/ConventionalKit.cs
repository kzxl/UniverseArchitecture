using ArchUnitNET.Domain;
using ArchUnitNET.Fluent;
using ArchUnitNET.Loader;
using Conventional.Composition;
using static ArchUnitNET.Fluent.ArchRuleDefinition;

namespace LawKernel.Tests;

/// <summary>
/// Checks that a careful modular monolith team can write: real ArchUnitNET rules and real functional tests.
/// The generic rules cover operations and units that do not exist yet.
/// </summary>
internal static class ConventionalKit
{
    private static readonly Architecture Code = new ArchLoader().LoadAssemblies(typeof(Root).Assembly).Build();
    private static readonly string[] Modules = ["Sales", "Inventory", "Hr", "Returns", "Notifier", "Reports"];

    public static IReadOnlyList<string> Findings(string change, bool withGenericRules) =>
        [.. Structure(change), .. withGenericRules ? Generic(change) : [], .. Behaviour(change)];

    private static string Module(string change, string module) => $@"^Conventional\.(Base|{change})\.{module}$";

    private static bool Holds<T>(ArchRule<T> rule) where T : ICanBeAnalyzed => rule.WithoutRequiringPositiveResults().HasNoViolations(Code);

    private static IEnumerable<string> Structure(string change)
    {
        foreach (var module in Modules)
            foreach (var other in Modules.Where(o => o != module))
                if (!Holds(Types().That().ResideInNamespaceMatching(Module(change, module))
                        .Should().NotDependOnAny(Types().That().ResideInNamespaceMatching(Module(change, other)))))
                    yield return $"structure: {module} depends on {other}";
    }

    private static IEnumerable<string> Generic(string change)
    {
        if (!Holds(Classes().That().ResideInNamespaceMatching(Module(change, "Hr"))
                .Should().DependOnAny(typeof(Conventional.Platform.ClaimGuard))))
            yield return "generic: every HR class checks a claim";
        if (!Holds(Classes().That().ResideInNamespaceMatching(Module(change, "Sales"))
                .And().DependOnAny(typeof(Conventional.Base.Sales.OrdersTable))
                .Should().DependOnAny(typeof(Conventional.Contracts.IStockApi))))
            yield return "generic: whoever writes orders uses the stock contract";
    }

    private static IEnumerable<string> Behaviour(string change)
    {
        App New() => Root.Build(change, initialStock: 10);

        var app = New();
        if (!app.Orders.Create(3, true) || app.StockOnHand() != 7 || app.Ordered() != 3) yield return "functional: an order removes stock";
        app = New();
        if (app.Orders.Create(99, true) || app.StockOnHand() != 10 || app.Ordered() != 0) yield return "functional: an order beyond stock is refused";
        app = New();
        if (app.Orders.Create(3, false) || app.StockOnHand() != 10 || app.Ordered() != 0) yield return "functional: a refused order keeps stock";
        var refused = false;
        try { new Conventional.Base.Hr.SalaryService().Read(new HashSet<string>()); } catch (UnauthorizedAccessException) { refused = true; }
        if (!refused) yield return "functional: salary needs a claim";
    }
}
