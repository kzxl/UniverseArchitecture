using System.Windows.Threading;
using App.Contracts;
using CommunityToolkit.Mvvm.Messaging;

namespace App.Shell.Services;

/// <summary>
/// Đưa event về UI thread rồi gửi qua messenger (weak reference, nên bên nhận không bị giữ lại).
/// Luôn post, không gọi trực tiếp: lỗi của bên nhận không quay ngược về bên gửi, và không thể deadlock.
/// </summary>
public sealed class EventPublisher(IMessenger messenger, Dispatcher dispatcher) : IEventPublisher
{
    public void Publish<TEvent>(TEvent @event) where TEvent : class =>
        dispatcher.BeginInvoke(() => messenger.Send(@event));
}
