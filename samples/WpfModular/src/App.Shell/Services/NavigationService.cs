using App.Contracts;
using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace App.Shell.Services;

/// <summary>Mỗi màn hình có 1 DI scope. Chỉ dùng trên UI thread.</summary>
public sealed partial class NavigationService(IServiceScopeFactory scopes, ILogger<NavigationService> logger)
    : ObservableObject, INavigationService
{
    private AsyncServiceScope? _scope;
    private bool _switching;

    [ObservableProperty] private IScreen? _current;

    /// <summary>Tham số của <see cref="Current"/>, null nếu màn hình không cần tham số.</summary>
    public object? CurrentArgs { get; private set; }

    public Task<bool> NavigateAsync<TScreen>() where TScreen : IScreen
    {
        // Compiler không chặn được trường hợp này, còn bỏ qua thì màn hình sẽ mở với dữ liệu rỗng.
        if (typeof(TScreen).GetInterfaces().Any(i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IScreen<>)))
            throw new InvalidOperationException($"{typeof(TScreen).Name} needs arguments. Use NavigateAsync<TScreen, TArgs>.");

        return SwitchAsync(typeof(TScreen), null, _ => { });
    }

    public Task<bool> NavigateAsync<TScreen, TArgs>(TArgs args)
        where TScreen : IScreen<TArgs>
        where TArgs : notnull =>
        SwitchAsync(typeof(TScreen), args, screen => ((IScreen<TArgs>)screen).Initialize(args));

    private async Task<bool> SwitchAsync(Type screenType, object? args, Action<IScreen> initialize)
    {
        // Người dùng bấm tiếp trong lúc màn hình cũ đang hỏi "có bỏ dữ liệu không?".
        if (_switching)
            return false;

        IScreen next;
        Task retired;

        _switching = true;
        try
        {
            if (Current is { } current && !await current.CanCloseAsync())
                return false;

            var scope = scopes.CreateAsyncScope();
            try
            {
                next = (IScreen)scope.ServiceProvider.GetRequiredService(screenType);
                initialize(next);
            }
            catch
            {
                // Màn hình mới không tạo được: giữ nguyên màn hình cũ.
                await scope.DisposeAsync();
                throw;
            }

            var (oldScreen, oldScope) = (Current, _scope);
            _scope = scope;
            CurrentArgs = args; // Trước Current, vì bên nghe Current sẽ đọc giá trị này.
            Current = next;
            retired = RetireAsync(oldScreen, oldScope);
        }
        finally
        {
            _switching = false;
        }

        // Ngoài vùng khóa: người dùng rời đi được trong lúc màn hình mới còn đang tải.
        await Task.WhenAll(next.OpenAsync(), retired);
        return true;
    }

    /// <summary>Dùng khi đóng app. Trả false nếu màn hình hiện tại từ chối đóng.</summary>
    public async Task<bool> TryCloseCurrentAsync()
    {
        if (_switching)
            return false;

        _switching = true;
        try
        {
            if (Current is { } current && !await current.CanCloseAsync())
                return false;

            var (oldScreen, oldScope) = (Current, _scope);
            _scope = null;
            CurrentArgs = null;
            Current = null;
            try
            {
                await RetireAsync(oldScreen, oldScope);
            }
            catch (Exception ex)
            {
                // Màn hình đã được gỡ, nên app vẫn phải đóng được thay vì để lại cửa sổ trống.
                logger.LogError(ex, "The screen {Screen} failed to close", oldScreen?.GetType().Name);
            }

            return true;
        }
        finally
        {
            _switching = false;
        }
    }

    private static async Task RetireAsync(IScreen? screen, AsyncServiceScope? scope)
    {
        try
        {
            if (screen is not null)
                await screen.CloseAsync();
        }
        finally
        {
            if (scope is { } s)
                await s.DisposeAsync();
        }
    }
}
