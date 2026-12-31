using System.Reflection;
using App.Contracts;
using App.Shell;
using Sales.Wpf;

namespace WpfModular.Tests.Shell;

/// <summary>Luật kiến trúc kiểm qua tham chiếu assembly, tự áp dụng cho module mới thêm vào ModuleCatalog.</summary>
internal static class ArchitectureRules
{
    public static readonly string[] WpfAssemblies = ["PresentationFramework", "PresentationCore", "WindowsBase"];

    public const string ShellAssembly = "App.Shell";

    /// <summary>Tiền tố trước dấu chấm đầu tiên, ví dụ "Sales.Core" thành "Sales".</summary>
    public static string Prefix(string assemblyName)
    {
        var dot = assemblyName.IndexOf('.');
        return dot < 0 ? assemblyName : assemblyName[..dot];
    }

    /// <summary>Mọi assembly của từng module: assembly chứa module và các assembly cùng tiền tố mà nó tham chiếu (đệ quy).</summary>
    public static IReadOnlyDictionary<string, IReadOnlyList<Assembly>> ModuleAssemblies(IEnumerable<Assembly> moduleRoots)
    {
        var result = new Dictionary<string, IReadOnlyList<Assembly>>(StringComparer.OrdinalIgnoreCase);
        foreach (var group in moduleRoots.Distinct().GroupBy(a => Prefix(a.GetName().Name!), StringComparer.OrdinalIgnoreCase))
        {
            var found = new Dictionary<string, Assembly>(StringComparer.OrdinalIgnoreCase);
            var pending = new Stack<Assembly>(group);
            while (pending.TryPop(out var assembly))
            {
                if (!found.TryAdd(assembly.GetName().Name!, assembly))
                    continue;

                foreach (var reference in assembly.GetReferencedAssemblies())
                {
                    if (string.Equals(Prefix(reference.Name!), group.Key, StringComparison.OrdinalIgnoreCase))
                        pending.Push(Assembly.Load(reference));
                }
            }

            result[group.Key] = [.. found.Values];
        }

        return result;
    }

    public static bool IsContracts(string assemblyName) => assemblyName.EndsWith(".Contracts", StringComparison.OrdinalIgnoreCase);

    /// <summary>Theo quy ước tên, để bắt được cả module chưa có trong ModuleCatalog.</summary>
    private static bool LooksLikeModule(string assemblyName) =>
        Prefix(assemblyName) is not ("System" or "Microsoft")
        && (assemblyName.EndsWith(".Core", StringComparison.OrdinalIgnoreCase)
            || assemblyName.EndsWith(".Wpf", StringComparison.OrdinalIgnoreCase));

    /// <summary>Module chỉ được tham chiếu *.Contracts của module khác, và không được tham chiếu Shell.</summary>
    public static IReadOnlyList<string> ModuleIsolationViolations(IEnumerable<Assembly> moduleRoots)
    {
        var modules = ModuleAssemblies(moduleRoots);
        var violations = new List<string>();

        foreach (var (prefix, assemblies) in modules)
        {
            foreach (var assembly in assemblies)
            {
                foreach (var reference in assembly.GetReferencedAssemblies())
                {
                    var name = reference.Name!;
                    var refPrefix = Prefix(name);
                    var otherModule = !string.Equals(refPrefix, prefix, StringComparison.OrdinalIgnoreCase)
                        && (modules.ContainsKey(refPrefix) || LooksLikeModule(name))
                        && !IsContracts(name);
                    var shell = string.Equals(name, ShellAssembly, StringComparison.OrdinalIgnoreCase);

                    if (otherModule || shell)
                        violations.Add($"{assembly.GetName().Name} -> {name}");
                }
            }
        }

        return violations;
    }

    /// <summary>Assembly không được tham chiếu trực tiếp WPF.</summary>
    public static IReadOnlyList<string> WpfViolations(IEnumerable<Assembly> assemblies) =>
    [
        .. from assembly in assemblies
           from reference in assembly.GetReferencedAssemblies()
           where WpfAssemblies.Contains(reference.Name!, StringComparer.OrdinalIgnoreCase)
           select $"{assembly.GetName().Name} -> {reference.Name}",
    ];

    public static IEnumerable<Assembly> CatalogModuleRoots() => ModuleCatalog.All.Select(m => m.GetType().Assembly);

    /// <summary>App.Contracts và mọi assembly *.Core, *.Contracts của các module.</summary>
    public static IReadOnlyList<Assembly> UiFreeAssemblies() =>
    [
        typeof(IScreen).Assembly,
        .. ModuleAssemblies(CatalogModuleRoots()).Values
            .SelectMany(a => a)
            .Where(a => a.GetName().Name is { } name
                && (name.EndsWith(".Core", StringComparison.OrdinalIgnoreCase) || IsContracts(name))),
    ];
}

public sealed class ArchitectureTests
{
    [Fact]
    public void Core_and_Contracts_do_not_reference_WPF()
    {
        var assemblies = ArchitectureRules.UiFreeAssemblies();

        Assert.Contains(assemblies, a => a.GetName().Name == "App.Contracts");
        Assert.Contains(assemblies, a => a.GetName().Name == "Sales.Contracts");
        Assert.Contains(assemblies, a => a.GetName().Name!.EndsWith(".Core", StringComparison.Ordinal));
        Assert.Empty(ArchitectureRules.WpfViolations(assemblies));
    }

    [Fact]
    public void Modules_reference_only_the_Contracts_of_other_modules()
    {
        var modules = ArchitectureRules.ModuleAssemblies(ArchitectureRules.CatalogModuleRoots());

        Assert.Equal(ModuleCatalog.All.Count, modules.Count);
        Assert.Contains("Sales.Core", modules["Sales"].Select(a => a.GetName().Name));
        Assert.Empty(ArchitectureRules.ModuleIsolationViolations(ArchitectureRules.CatalogModuleRoots()));
    }

    [Fact]
    public void App_Contracts_does_not_know_any_module()
    {
        var references = typeof(IScreen).Assembly.GetReferencedAssemblies().Select(a => ArchitectureRules.Prefix(a.Name!));
        var modules = ArchitectureRules.ModuleAssemblies(ArchitectureRules.CatalogModuleRoots()).Keys;

        Assert.Empty(references.Intersect(modules, StringComparer.OrdinalIgnoreCase));
    }

    // Tự kiểm tra: luật phải bắt được vi phạm, không thì test trên luôn xanh.

    [Fact]
    public void Wpf_rule_detects_a_WPF_reference()
    {
        var violations = ArchitectureRules.WpfViolations([typeof(SalesModule).Assembly]);

        Assert.Contains("Sales.Wpf -> PresentationFramework", violations);
    }

    [Fact]
    public void Isolation_rule_detects_a_module_that_is_not_in_the_catalog()
    {
        // Chỉ đưa Shell vào: luật không được biết trước rằng Sales là một module.
        var violations = ArchitectureRules.ModuleIsolationViolations([typeof(ModuleCatalog).Assembly]);

        Assert.Contains("App.Shell -> Sales.Wpf", violations);
    }

    [Fact]
    public void Isolation_rule_detects_cross_module_and_Shell_references()
    {
        // Coi Shell như module "App" và assembly test như module "WpfModular" (nó tham chiếu App.Shell).
        var violations = ArchitectureRules.ModuleIsolationViolations(
        [
            typeof(ModuleCatalog).Assembly,
            typeof(SalesModule).Assembly,
            typeof(ArchitectureTests).Assembly,
        ]);

        Assert.Contains("App.Shell -> Sales.Wpf", violations);
        Assert.Contains("WpfModular.Tests -> App.Shell", violations);

        // Shell có dùng OrderPlaced, nhưng qua Contracts thì hợp lệ.
        Assert.Contains("Sales.Contracts", typeof(ModuleCatalog).Assembly.GetReferencedAssemblies().Select(a => a.Name));
        Assert.DoesNotContain(violations, v => v.EndsWith(".Contracts", StringComparison.Ordinal));
    }
}
