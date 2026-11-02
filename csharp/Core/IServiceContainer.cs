using System;
using System.Collections.Concurrent;
using System.Linq;
using System.Reflection;

namespace UniverseDemo.Core;

/// <summary>
/// Service lifetime — Vòng đời của service trong container.
/// </summary>
public enum Lifetime
{
    /// <summary>Mỗi lần Resolve tạo instance mới.</summary>
    Transient,
    /// <summary>Tạo 1 lần, dùng mãi.</summary>
    Singleton
}

/// <summary>
/// Không-thời gian (Spacetime) — DI Container nhẹ cho modules.
/// Modules resolve dependencies qua container thay vì tự tạo.
/// Principle #4: Registry — Not Hard-coded.
/// </summary>
public interface IServiceContainer
{
    /// <summary>Đăng ký service mapping.</summary>
    void Register<TInterface, TImpl>(Lifetime lifetime = Lifetime.Transient)
        where TInterface : class
        where TImpl : class, TInterface;

    /// <summary>Đăng ký instance cụ thể (singleton).</summary>
    void RegisterInstance<TInterface>(TInterface instance) where TInterface : class;

    /// <summary>Resolve service.</summary>
    T Resolve<T>() where T : class;

    /// <summary>Thử resolve, trả null nếu không tìm thấy.</summary>
    T? TryResolve<T>() where T : class;
}

/// <summary>
/// ServiceContainer — Lightweight, Thread-safe DI container.
/// v4.1 Hardened: ConcurrentDictionary cho thread-safety,
/// Double-checked locking cho Singleton, và tự động Resolve Constructor Dependencies.
/// </summary>
public sealed class ServiceContainer : IServiceContainer
{
    private readonly ConcurrentDictionary<Type, ServiceDescriptor> _descriptors = new();

    public void Register<TInterface, TImpl>(Lifetime lifetime = Lifetime.Transient)
        where TInterface : class
        where TImpl : class, TInterface
    {
        _descriptors[typeof(TInterface)] = new ServiceDescriptor(typeof(TImpl), lifetime, null);
    }

    public void RegisterInstance<TInterface>(TInterface instance) where TInterface : class
    {
        ArgumentNullException.ThrowIfNull(instance);
        _descriptors[typeof(TInterface)] = new ServiceDescriptor(typeof(TInterface), Lifetime.Singleton, instance);
    }

    public T Resolve<T>() where T : class
    {
        return TryResolve<T>()
            ?? throw new InvalidOperationException($"Service '{typeof(T).Name}' not registered.");
    }

    public T? TryResolve<T>() where T : class
    {
        return (T?)ResolveCore(typeof(T));
    }

    private object? ResolveCore(Type type)
    {
        if (!_descriptors.TryGetValue(type, out var descriptor))
            return null;

        if (descriptor.Lifetime == Lifetime.Singleton)
        {
            if (descriptor.Instance != null)
                return descriptor.Instance;

            lock (descriptor.SyncLock)
            {
                if (descriptor.Instance != null)
                    return descriptor.Instance;

                descriptor.Instance = CreateInstance(descriptor.ImplType);
                return descriptor.Instance;
            }
        }

        return CreateInstance(descriptor.ImplType);
    }

    private object CreateInstance(Type type)
    {
        // Try constructor injection first
        var constructors = type.GetConstructors();
        foreach (var ctor in constructors.OrderByDescending(c => c.GetParameters().Length))
        {
            var parameters = ctor.GetParameters();
            if (parameters.Length == 0)
                continue;

            var args = new object?[parameters.Length];
            var resolvable = true;

            for (int i = 0; i < parameters.Length; i++)
            {
                var paramType = parameters[i].ParameterType;
                if (_descriptors.ContainsKey(paramType))
                {
                    args[i] = ResolveCore(paramType);
                }
                else
                {
                    resolvable = false;
                    break;
                }
            }

            if (resolvable)
                return ctor.Invoke(args);
        }

        // Fallback to parameterless constructor
        return Activator.CreateInstance(type)!;
    }

    /// <summary>Số services đã đăng ký.</summary>
    public int Count => _descriptors.Count;

    private sealed class ServiceDescriptor(Type implType, Lifetime lifetime, object? instance)
    {
        public Type ImplType { get; } = implType;
        public Lifetime Lifetime { get; } = lifetime;
        public object? Instance { get; set; } = instance;
        public object SyncLock { get; } = new();
    }
}
