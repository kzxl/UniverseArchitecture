using App.Contracts;
using Sales.Wpf;

namespace App.Shell;

/// <summary>Thêm module = thêm 1 ProjectReference và 1 dòng ở đây.</summary>
public static class ModuleCatalog
{
    public static IReadOnlyList<IDesktopModule> All { get; } =
    [
        new SalesModule(),
    ];
}
