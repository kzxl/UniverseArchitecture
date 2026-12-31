using Microsoft.Extensions.DependencyInjection;

namespace App.Contracts;

/// <summary>Hợp đồng duy nhất giữa Shell và một module.</summary>
public interface IDesktopModule
{
    string Name { get; }

    /// <summary>Các màn hình module đưa lên menu. Màn hình không có trong menu vẫn mở được qua <see cref="INavigationService"/>.</summary>
    IReadOnlyList<NavItem> Navigation { get; }

    /// <summary>Các ResourceDictionary chứa DataTemplate ghép ViewModel với View.</summary>
    IReadOnlyList<Uri> ViewResources { get; }

    void Register(IServiceCollection services);
}
