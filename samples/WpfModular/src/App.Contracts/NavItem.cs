namespace App.Contracts;

/// <summary>Một mục trên menu. Màn hình phải được đăng ký scoped.</summary>
public sealed class NavItem
{
    private readonly Func<INavigationService, Task<bool>> _open;

    private NavItem(string title, int order, Type screenType, object? args, Func<INavigationService, Task<bool>> open)
    {
        Title = title;
        Order = order;
        ScreenType = screenType;
        Args = args;
        _open = open;
    }

    public string Title { get; }

    public int Order { get; }

    public Type ScreenType { get; }

    public object? Args { get; }

    public static NavItem For<TScreen>(string title, int order) where TScreen : IScreen =>
        new(title, order, typeof(TScreen), null, navigation => navigation.NavigateAsync<TScreen>());

    public static NavItem For<TScreen, TArgs>(string title, int order, TArgs args)
        where TScreen : IScreen<TArgs>
        where TArgs : notnull =>
        new(title, order, typeof(TScreen), args, navigation => navigation.NavigateAsync<TScreen, TArgs>(args));

    public Task<bool> OpenAsync(INavigationService navigation) => _open(navigation);
}
