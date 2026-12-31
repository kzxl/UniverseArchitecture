using System.ComponentModel;
using App.Contracts;
using App.Shell.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using Sales.Contracts;

namespace App.Shell;

public sealed partial class ShellViewModel : ObservableObject, IRecipient<OrderPlaced>
{
    [ObservableProperty] private string _notice = "Ready";

    public ShellViewModel(
        IReadOnlyList<IDesktopModule> modules, NavigationService navigation, ICurrentUser user, IMessenger messenger)
    {
        Navigation = navigation;
        UserName = user.Name;
        Menu = [.. modules.SelectMany(m => m.Navigation).OrderBy(n => n.Order).Select(n => new MenuEntry(n))];

        navigation.PropertyChanged += OnNavigationChanged;
        messenger.Register(this);
    }

    public NavigationService Navigation { get; }

    public string UserName { get; }

    public IReadOnlyList<MenuEntry> Menu { get; }

    public void Receive(OrderPlaced message) =>
        Notice = $"Order for {message.Customer} was saved ({message.Total:#,0.##}).";

    [RelayCommand]
    private Task OpenAsync(MenuEntry entry) => entry.OpenAsync(Navigation);

    private void OnNavigationChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(NavigationService.Current))
            return;

        foreach (var entry in Menu)
            entry.IsActive = entry.IsFor(Navigation.Current, Navigation.CurrentArgs);
    }
}

public sealed partial class MenuEntry(NavItem item) : ObservableObject
{
    [ObservableProperty] private bool _isActive;

    public string Title => item.Title;

    public Task<bool> OpenAsync(INavigationService navigation) => item.OpenAsync(navigation);

    /// <summary>So cả tham số: sửa một đơn có sẵn không được làm sáng mục "New order".</summary>
    public bool IsFor(IScreen? screen, object? args) => screen?.GetType() == item.ScreenType && Equals(args, item.Args);
}
