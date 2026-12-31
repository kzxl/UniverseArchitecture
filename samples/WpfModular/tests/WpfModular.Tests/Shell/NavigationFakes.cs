using App.Contracts;
using App.Shell.Services;
using Microsoft.Extensions.DependencyInjection;

namespace WpfModular.Tests.Shell;

/// <summary>Ghi lại thứ tự sự kiện để kiểm tra trình tự đóng/dispose.</summary>
internal sealed class Journal
{
    public List<string> Entries { get; } = [];

    public void Add(string entry) => Entries.Add(entry);
}

/// <summary>Service scoped, biết mình đã bị dispose chưa.</summary>
internal sealed class ScopeProbe(Journal journal) : IDisposable
{
    private static int _next;

    public int Id { get; } = Interlocked.Increment(ref _next);

    public bool IsDisposed { get; private set; }

    public void Dispose()
    {
        IsDisposed = true;
        journal.Add($"dispose:{Id}");
    }
}

/// <summary>Cổng dùng chung để giữ OpenAsync của <see cref="SlowOpenScreen"/> ở trạng thái chờ.</summary>
internal sealed class OpenGate
{
    public TaskCompletionSource Open { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
}

internal abstract class FakeScreen : IScreen
{
    private readonly Journal _journal;

    protected FakeScreen(ScopeProbe probe, Journal journal)
    {
        Probe = probe;
        _journal = journal;
        journal.Add($"create:{Name}");
    }

    public ScopeProbe Probe { get; }

    public string Name => GetType().Name;

    /// <summary>Null thì đồng ý đóng ngay.</summary>
    public Task<bool>? CanClose { get; set; }

    /// <summary>Null thì đóng xong ngay.</summary>
    public Task? Close { get; set; }

    public bool IsClosed { get; private set; }

    public virtual Task OpenAsync()
    {
        _journal.Add($"open:{Name}");
        return Task.CompletedTask;
    }

    public Task<bool> CanCloseAsync()
    {
        _journal.Add($"canclose:{Name}");
        return CanClose ?? Task.FromResult(true);
    }

    public async Task CloseAsync()
    {
        _journal.Add($"close-start:{Name}");
        if (Close is { } close)
            await close;

        // Màn hình không được dùng service của scope sau khi đóng xong.
        Assert.False(Probe.IsDisposed, "The scope was disposed before CloseAsync completed.");
        IsClosed = true;
        _journal.Add($"close-end:{Name}");
    }
}

internal sealed class ScreenA(ScopeProbe probe, Journal journal) : FakeScreen(probe, journal);

internal sealed class ScreenB(ScopeProbe probe, Journal journal) : FakeScreen(probe, journal);

internal sealed class ScreenC(ScopeProbe probe, Journal journal) : FakeScreen(probe, journal);

internal sealed class ArgsScreen(ScopeProbe probe, Journal journal) : FakeScreen(probe, journal), IScreen<string>
{
    private readonly Journal _journal = journal;

    public void Initialize(string args)
    {
        ArgumentException.ThrowIfNullOrEmpty(args);
        _journal.Add($"init:{args}");
    }
}

internal sealed class SlowOpenScreen(ScopeProbe probe, Journal journal, OpenGate gate) : FakeScreen(probe, journal)
{
    public override async Task OpenAsync()
    {
        await base.OpenAsync();
        await gate.Open.Task;
    }
}

internal sealed class ThrowingScreen : IScreen
{
    public ThrowingScreen(ScopeProbe probe)
    {
        throw new InvalidOperationException($"Cannot create the screen (scope {probe.Id}).");
    }

    public Task OpenAsync() => Task.CompletedTask;

    public Task<bool> CanCloseAsync() => Task.FromResult(true);

    public Task CloseAsync() => Task.CompletedTask;
}

internal static class NavigationRig
{
    public static ServiceProvider BuildServices()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<Journal>();
        services.AddSingleton<OpenGate>();
        services.AddScoped<ScopeProbe>();
        services.AddScoped<ScreenA>();
        services.AddScoped<ScreenB>();
        services.AddScoped<ScreenC>();
        services.AddScoped<ArgsScreen>();
        services.AddScoped<SlowOpenScreen>();
        services.AddScoped<ThrowingScreen>();
        services.AddSingleton<NavigationService>();
        return services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });
    }
}
