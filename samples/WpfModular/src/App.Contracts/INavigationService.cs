namespace App.Contracts;

/// <summary>
/// Đóng màn hình hiện tại rồi mở màn hình mới. Trả false nếu màn hình hiện tại từ chối đóng.
/// </summary>
public interface INavigationService
{
    /// <exception cref="InvalidOperationException">Màn hình cần tham số (<see cref="IScreen{TArgs}"/>).</exception>
    Task<bool> NavigateAsync<TScreen>() where TScreen : IScreen;

    /// <param name="args">Nên là record: menu so sánh tham số để biết mục nào đang mở.</param>
    Task<bool> NavigateAsync<TScreen, TArgs>(TArgs args)
        where TScreen : IScreen<TArgs>
        where TArgs : notnull;
}
