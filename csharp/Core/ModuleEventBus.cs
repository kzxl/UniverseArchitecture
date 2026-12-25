using System;
using System.Collections.Generic;

namespace UniverseDemo.Core;

/// <summary>
/// Event bus của riêng 1 module: chỉ cho publish/subscribe những event mà policy của module khai báo.
/// Host tạo bằng <see cref="ModuleRegistry.EventBusFor"/>, nên module không thể tự nhận là module khác.
/// </summary>
internal sealed class ModuleEventBus(ModuleRegistry registry, IEventBus inner, string moduleName) : IEventBus
{
    private Grant? _grant;

    public void Publish<TEvent>(TEvent @event) where TEvent : class
    {
        Demand<TEvent>("publish", CurrentGrant().Publishes);
        inner.Publish(@event);
    }

    public void Subscribe<TEvent>(Action<TEvent> handler) where TEvent : class
    {
        Demand<TEvent>("subscribe", CurrentGrant().Subscribes);
        inner.Subscribe(handler);
    }

    /// <summary>Luôn được phép, kể cả khi module đã bị gỡ.</summary>
    public void Unsubscribe<TEvent>(Action<TEvent> handler) where TEvent : class => inner.Unsubscribe(handler);

    private void Demand<TEvent>(string action, HashSet<string> allowed)
    {
        var type = typeof(TEvent);
        if (!allowed.Contains("*") && !allowed.Contains(type.Name) && !allowed.Contains(type.FullName ?? type.Name))
            throw new ModulePermissionException(moduleName, action, type.FullName ?? type.Name);
    }

    /// <summary>
    /// Policy được đọc 1 lần cho mỗi module instance: module không thể tự nới quyền khi đang chạy.
    /// Chưa đăng ký hoặc đã bị gỡ → chưa biết policy → từ chối.
    /// </summary>
    private Grant CurrentGrant()
    {
        if (!registry.GetAll().TryGetValue(moduleName, out var module))
            throw new InvalidOperationException(
                $"Module '{moduleName}' is not registered, so its event permissions are unknown. Subscribe in OnInitialized, not before.");

        var grant = _grant;
        if (grant == null || !ReferenceEquals(grant.Module, module))
        {
            var policy = (module as ISecureModule)?.GetPolicy() ?? ModulePermissionPolicy.Open;
            _grant = grant = new Grant(module, [.. policy.AllowedPublishes], [.. policy.AllowedSubscribes]);
        }
        return grant;
    }

    private sealed record Grant(IModule Module, HashSet<string> Publishes, HashSet<string> Subscribes);
}
