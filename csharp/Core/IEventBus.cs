using System;
using System.Collections.Concurrent;
using System.Linq;

namespace UniverseDemo.Core;

/// <summary>
/// Sóng hấp dẫn (Gravitational Waves) — Cơ chế giao tiếp gián tiếp giữa modules.
/// Module A publish event → Module B subscribe → Không import trực tiếp.
/// Principle #5: Indirect Communication.
/// </summary>
public interface IEventBus
{
    /// <summary>Publish event tới tất cả subscribers.</summary>
    void Publish<TEvent>(TEvent @event) where TEvent : class;

    /// <summary>Subscribe nhận event khi được publish.</summary>
    void Subscribe<TEvent>(Action<TEvent> handler) where TEvent : class;

    /// <summary>Hủy subscription.</summary>
    void Unsubscribe<TEvent>(Action<TEvent> handler) where TEvent : class;
}

/// <summary>
/// EventBus implementation — Thread-safe, zero-allocation dispatch via Copy-on-Write snapshots.
/// v4.1 Hardened: Thay thế List.ToList() allocation bằng Array Snapshot bất biến,
/// an toàn đa luồng tuyệt đối và triệt tiêu áp lực Garbage Collection.
/// </summary>
public sealed class EventBus : IEventBus
{
    private readonly ConcurrentDictionary<Type, Delegate[]> _handlers = new();
    private readonly object _syncLock = new();

    public void Publish<TEvent>(TEvent @event) where TEvent : class
    {
        ArgumentNullException.ThrowIfNull(@event);

        if (!_handlers.TryGetValue(typeof(TEvent), out var handlers) || handlers.Length == 0)
            return;

        // Zero-allocation iteration over immutable array snapshot
        for (int i = 0; i < handlers.Length; i++)
        {
            ((Action<TEvent>)handlers[i])(@event);
        }
    }

    public void Subscribe<TEvent>(Action<TEvent> handler) where TEvent : class
    {
        ArgumentNullException.ThrowIfNull(handler);

        lock (_syncLock)
        {
            var eventType = typeof(TEvent);
            if (_handlers.TryGetValue(eventType, out var current))
            {
                var next = new Delegate[current.Length + 1];
                Array.Copy(current, next, current.Length);
                next[^1] = handler;
                _handlers[eventType] = next;
            }
            else
            {
                _handlers[eventType] = [handler];
            }
        }
    }

    public void Unsubscribe<TEvent>(Action<TEvent> handler) where TEvent : class
    {
        if (handler == null) return;

        lock (_syncLock)
        {
            var eventType = typeof(TEvent);
            if (!_handlers.TryGetValue(eventType, out var current))
                return;

            var index = Array.IndexOf(current, handler);
            if (index < 0)
                return;

            if (current.Length == 1)
            {
                _handlers.TryRemove(eventType, out _);
            }
            else
            {
                var next = new Delegate[current.Length - 1];
                if (index > 0)
                    Array.Copy(current, 0, next, 0, index);
                if (index < current.Length - 1)
                    Array.Copy(current, index + 1, next, index, current.Length - index - 1);
                _handlers[eventType] = next;
            }
        }
    }

    /// <summary>Số lượng event types đang có subscribers.</summary>
    public int TypeCount => _handlers.Count;

    /// <summary>Tổng số handlers.</summary>
    public int HandlerCount => _handlers.Values.Sum(h => h.Length);
}
