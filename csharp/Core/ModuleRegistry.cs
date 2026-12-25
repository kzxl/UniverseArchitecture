using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace UniverseDemo.Core;

/// <summary>
/// Registry — Trung tâm đăng ký module.
/// v4.1 Hardened: Triển khai IModuleDispatcher, triệt tiêu deadlock Sync-over-Async,
/// tối ưu hóa pipeline với ConfigureAwait(false) và context error tracking.
/// </summary>
public sealed class ModuleRegistry : IModuleDispatcher
{
    private readonly Dictionary<string, IModule> _modules = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<IMiddleware> _middlewares = [];

    /// <summary>Event Bus — giao tiếp gián tiếp giữa modules.</summary>
    public EventBus EventBus { get; } = new();

    /// <summary>
    /// Event bus cho 1 module, có kiểm tra AllowedPublishes và AllowedSubscribes của module đó.
    /// Truyền bus này vào constructor của module thay cho <see cref="EventBus"/> (bus của host, không giới hạn).
    /// </summary>
    /// <param name="moduleName">Tên của module sẽ nhận bus. Module có thể được đăng ký sau.</param>
    public IEventBus EventBusFor(string moduleName)
    {
        ArgumentException.ThrowIfNullOrEmpty(moduleName);
        return new ModuleEventBus(this, EventBus, moduleName);
    }

    /// <summary>Service Container — DI cho modules.</summary>
    public ServiceContainer Services { get; } = new();

    /// <summary>Đăng ký 1 module. Trùng tên → exception. Hỗ trợ lifecycle hooks.</summary>
    public void Register(IModule module)
    {
        if (!_modules.TryAdd(module.Name, module))
            throw new InvalidOperationException($"Module '{module.Name}' already registered.");
    }

    /// <summary>Đăng ký module với lifecycle hooks (async).</summary>
    public async Task RegisterAsync(IModule module)
    {
        // OnInitializing — trước khi đăng ký
        if (module is IModuleLifecycle lifecycle)
            await lifecycle.OnInitializing().ConfigureAwait(false);

        Register(module);

        // OnInitialized — sau khi đăng ký
        if (module is IModuleLifecycle lc)
            await lc.OnInitialized().ConfigureAwait(false);
    }

    /// <summary>Thêm middleware vào pipeline. Order matters — FIFO.</summary>
    public void AddMiddleware(IMiddleware middleware) => _middlewares.Add(middleware);

    /// <summary>
    /// Dispatch command tới module, qua middleware pipeline.
    /// v4.1 Hardened: Bảo vệ chống deadlock khi chạy trên UI thread (WinForms/WPF) bằng Task.Run fallback,
    /// đồng thời giữ fast-path đồng bộ siêu tốc khi không có middleware.
    /// </summary>
    public string Dispatch(string moduleName, string command, string[] args)
    {
        // Sync fast-path: no middleware + no nested routing → avoid async overhead entirely
        var parts = moduleName.Split('.', 2);
        var rootModule = parts[0];

        if (_middlewares.Count == 0 && parts.Length == 1)
        {
            if (!_modules.TryGetValue(rootModule, out var module))
                throw new KeyNotFoundException($"Module '{rootModule}' not found. Available: {string.Join(", ", _modules.Keys)}");

            // Prefer sync execution to avoid sync-over-async deadlock
            return module.Execute(command, args);
        }

        // Safeguard against sync-over-async deadlock if executing inside a SynchronizationContext (e.g. WinForms / WPF / ASP.NET)
        if (SynchronizationContext.Current != null)
        {
            return Task.Run(() => DispatchAsync(moduleName, command, args)).GetAwaiter().GetResult();
        }

        // Fallback to async path for middleware/nested routing
        return DispatchAsync(moduleName, command, args).GetAwaiter().GetResult();
    }

    /// <summary>
    /// Dispatch async qua middleware pipeline. Hỗ trợ Nested Registry và Async Execution.
    /// Nested route ("hr.salary") đi qua middleware của MỌI tầng: root trước, rồi tới từng SubRegistry.
    /// </summary>
    public async Task<string> DispatchAsync(string moduleName, string command, string[] args)
    {
        // Route sai → exception trước khi middleware chạy
        EnsureRouteExists(moduleName);

        var context = new ModuleContext
        {
            ModuleName = moduleName,
            Command = command,
            Args = args
        };

        await RunPipeline(context).ConfigureAwait(false);
        return context.Result!;
    }

    private void EnsureRouteExists(string route)
    {
        var parts = route.Split('.', 2);
        var module = FindModule(parts[0]);
        if (parts.Length > 1)
            GetSubRegistry(module).EnsureRouteExists(parts[1]);
    }

    private IModule FindModule(string name) =>
        _modules.TryGetValue(name, out var module)
            ? module
            : throw new KeyNotFoundException($"Module '{name}' not found. Available: {string.Join(", ", _modules.Keys)}");

    private static ModuleRegistry GetSubRegistry(IModule module) =>
        module is INestedModule nested
            ? nested.SubRegistry
            : throw new InvalidOperationException($"Module '{module.Name}' does not support nested routing (Not an INestedModule).");

    /// <summary>Shutdown tất cả modules có lifecycle.</summary>
    public async Task ShutdownAsync()
    {
        foreach (var module in _modules.Values)
        {
            if (module is IModuleLifecycle lifecycle)
            {
                await lifecycle.OnShuttingDown().ConfigureAwait(false);
                await lifecycle.OnShutdown().ConfigureAwait(false);
            }
        }
    }

    private Task RunPipeline(ModuleContext context)
    {
        var index = -1;

        Task Next()
        {
            index++;
            if (index < _middlewares.Count)
                return _middlewares[index].InvokeAsync(context, Next);

            // End of pipeline → execute module. context.Result available for middleware after next().
            return ExecuteRouteAndSetResult(context);
        }

        return Next();
    }

    private async Task ExecuteRouteAndSetResult(ModuleContext context)
    {
        try
        {
            var parts = context.ModuleName.Split('.', 2);
            var module = FindModule(parts[0]);
            if (parts.Length > 1)
                await RunNested(context, GetSubRegistry(module), parts[1]).ConfigureAwait(false);
            else
                context.Result = await ExecuteModuleCore(module, context.Command, context.Args).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            context.Exception = ex;
            context.StatusCode = 500;
            throw;
        }
    }

    /// <summary>
    /// Chạy pipeline của SubRegistry cho cùng một caller. Claims được copy: tầng dưới thấy quyền của caller
    /// nhưng không thể cấp thêm quyền ngược lên tầng trên.
    /// </summary>
    private static async Task RunNested(ModuleContext parent, ModuleRegistry subRegistry, string route)
    {
        var child = new ModuleContext
        {
            ModuleName = route,
            Command = parent.Command,
            Args = parent.Args,
            CorrelationId = parent.CorrelationId
        };
        child.Claims.UnionWith(parent.Claims);

        await subRegistry.RunPipeline(child).ConfigureAwait(false);

        parent.Result = child.Result;
        parent.StatusCode = child.StatusCode;
        parent.Exception = child.Exception;
    }

    private async Task<string> ExecuteModuleCore(IModule module, string command, string[] args,
        CancellationToken cancellationToken = default)
    {
        // Ưu tiên Async Execution nếu module hỗ trợ — truyền CancellationToken đúng cách
        if (module is IAsyncModule asyncModule)
        {
            return await asyncModule.ExecuteAsync(command, args, cancellationToken).ConfigureAwait(false);
        }
        
        // Fallback về sync execution
        return module.Execute(command, args);
    }

    /// <summary>Lấy danh sách tất cả modules đã đăng ký.</summary>
    public IReadOnlyDictionary<string, IModule> GetAll() => _modules;

    /// <summary>Số lượng modules.</summary>
    public int Count => _modules.Count;

    /// <summary>Số lượng middlewares.</summary>
    public int MiddlewareCount => _middlewares.Count;

    // ═══════════════ Hot-Reload Plugin System ═══════════════

    private readonly PluginLoader _pluginLoader = new();

    /// <summary>Nạp tất cả modules từ plugin DLL và đăng ký chúng.</summary>
    public async Task<IReadOnlyList<IModule>> LoadPlugin(string dllPath)
    {
        var modules = _pluginLoader.Load(dllPath);
        foreach (var module in modules)
            await RegisterAsync(module).ConfigureAwait(false);
        return modules;
    }

    /// <summary>Gỡ plugin và tất cả modules đã đăng ký từ plugin đó.</summary>
    public async Task UnloadPlugin(string pluginName)
    {
        var moduleNames = _pluginLoader.Unload(pluginName);
        foreach (var name in moduleNames)
            await UnregisterAsync(name).ConfigureAwait(false);
    }

    /// <summary>Gỡ đăng ký 1 module. Gọi lifecycle hooks nếu có.</summary>
    public async Task UnregisterAsync(string moduleName)
    {
        if (!_modules.TryGetValue(moduleName, out var module))
            return;

        if (module is IModuleLifecycle lifecycle)
        {
            await lifecycle.OnShuttingDown().ConfigureAwait(false);
            await lifecycle.OnShutdown().ConfigureAwait(false);
        }

        _modules.Remove(moduleName);
    }

    /// <summary>Danh sách plugins đang loaded.</summary>
    public IReadOnlyCollection<string> LoadedPlugins => _pluginLoader.LoadedPlugins;
}
