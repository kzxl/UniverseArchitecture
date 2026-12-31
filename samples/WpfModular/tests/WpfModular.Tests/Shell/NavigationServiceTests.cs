using App.Shell.Services;
using Microsoft.Extensions.DependencyInjection;

namespace WpfModular.Tests.Shell;

/// <summary>Chạy trên thread STA vì NavigationService chỉ dùng trên UI thread.</summary>
public sealed class NavigationServiceTests
{
    [Fact]
    public Task Each_screen_gets_its_own_scope() => Sta.RunAsync(async () =>
    {
        using var sp = NavigationRig.BuildServices();
        var nav = sp.GetRequiredService<NavigationService>();

        Assert.True(await nav.NavigateAsync<ScreenA>().Within());
        var first = Assert.IsType<ScreenA>(nav.Current);

        Assert.True(await nav.NavigateAsync<ScreenB>().Within());
        var second = Assert.IsType<ScreenB>(nav.Current);

        Assert.True(await nav.NavigateAsync<ScreenA>().Within());
        var third = Assert.IsType<ScreenA>(nav.Current);

        Assert.NotSame(first, third);
        Assert.Equal(3, new[] { first.Probe, second.Probe, third.Probe }.Distinct().Count());
        Assert.True(first.Probe.IsDisposed);
        Assert.True(second.Probe.IsDisposed);
        Assert.False(third.Probe.IsDisposed);
    });

    [Fact]
    public Task Old_scope_is_disposed_only_after_CloseAsync_completed() => Sta.RunAsync(async () =>
    {
        using var sp = NavigationRig.BuildServices();
        var nav = sp.GetRequiredService<NavigationService>();
        var journal = sp.GetRequiredService<Journal>();

        await nav.NavigateAsync<ScreenA>().Within();
        var old = Assert.IsType<ScreenA>(nav.Current);
        var closing = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        old.Close = closing.Task;

        var navigating = nav.NavigateAsync<ScreenB>();
        await Sta.DrainAsync();

        // Màn hình mới đã hiện, màn hình cũ còn đang đóng: scope cũ phải còn sống.
        Assert.IsType<ScreenB>(nav.Current);
        Assert.False(navigating.IsCompleted);
        Assert.False(old.IsClosed);
        Assert.False(old.Probe.IsDisposed);

        closing.SetResult();
        Assert.True(await navigating.Within());

        Assert.True(old.IsClosed);
        Assert.True(old.Probe.IsDisposed);
        var entries = journal.Entries;
        Assert.True(
            entries.IndexOf("close-end:ScreenA") < entries.IndexOf($"dispose:{old.Probe.Id}"),
            string.Join(", ", entries));
    });

    [Fact]
    public Task Refused_CanCloseAsync_keeps_the_screen_and_its_scope() => Sta.RunAsync(async () =>
    {
        using var sp = NavigationRig.BuildServices();
        var nav = sp.GetRequiredService<NavigationService>();
        var journal = sp.GetRequiredService<Journal>();

        await nav.NavigateAsync<ScreenA>().Within();
        var current = Assert.IsType<ScreenA>(nav.Current);
        current.CanClose = Task.FromResult(false);

        Assert.False(await nav.NavigateAsync<ScreenB>().Within());

        Assert.Same(current, nav.Current);
        Assert.False(current.IsClosed);
        Assert.False(current.Probe.IsDisposed);
        Assert.DoesNotContain("create:ScreenB", journal.Entries);

        // Vẫn điều hướng được sau khi bị từ chối.
        current.CanClose = null;
        Assert.True(await nav.NavigateAsync<ScreenB>().Within());
        Assert.IsType<ScreenB>(nav.Current);
    });

    [Fact]
    public Task Second_navigation_while_CanCloseAsync_is_pending_returns_false() => Sta.RunAsync(async () =>
    {
        using var sp = NavigationRig.BuildServices();
        var nav = sp.GetRequiredService<NavigationService>();
        var journal = sp.GetRequiredService<Journal>();

        await nav.NavigateAsync<ScreenA>().Within();
        var current = Assert.IsType<ScreenA>(nav.Current);
        var answer = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        current.CanClose = answer.Task;

        var first = nav.NavigateAsync<ScreenB>();
        Assert.False(first.IsCompleted);

        Assert.False(await nav.NavigateAsync<ScreenC>().Within());
        Assert.False(await nav.TryCloseCurrentAsync().Within());
        Assert.Same(current, nav.Current);

        answer.SetResult(true);
        Assert.True(await first.Within());

        Assert.IsType<ScreenB>(nav.Current);
        Assert.DoesNotContain("create:ScreenC", journal.Entries);
    });

    [Fact]
    public Task User_can_leave_while_the_new_screen_is_still_opening() => Sta.RunAsync(async () =>
    {
        using var sp = NavigationRig.BuildServices();
        var nav = sp.GetRequiredService<NavigationService>();
        var gate = sp.GetRequiredService<OpenGate>();

        var opening = nav.NavigateAsync<SlowOpenScreen>();
        await Sta.DrainAsync();
        var slow = Assert.IsType<SlowOpenScreen>(nav.Current);
        Assert.False(opening.IsCompleted);

        Assert.True(await nav.NavigateAsync<ScreenA>().Within());

        Assert.IsType<ScreenA>(nav.Current);
        Assert.True(slow.IsClosed);
        Assert.True(slow.Probe.IsDisposed);

        gate.Open.SetResult();
        Assert.True(await opening.Within());
        Assert.IsType<ScreenA>(nav.Current);
    });

    [Fact]
    public Task Failure_to_create_the_new_screen_keeps_the_old_one() => Sta.RunAsync(async () =>
    {
        using var sp = NavigationRig.BuildServices();
        var nav = sp.GetRequiredService<NavigationService>();
        var journal = sp.GetRequiredService<Journal>();

        await nav.NavigateAsync<ScreenA>().Within();
        var current = Assert.IsType<ScreenA>(nav.Current);

        await Assert.ThrowsAsync<InvalidOperationException>(() => nav.NavigateAsync<ThrowingScreen>().Within());

        Assert.Same(current, nav.Current);
        Assert.False(current.IsClosed);
        Assert.False(current.Probe.IsDisposed);
        Assert.DoesNotContain("close-start:ScreenA", journal.Entries);

        // Scope tạo cho màn hình hỏng đã được dọn.
        var orphan = journal.Entries.Count(e => e.StartsWith("dispose:", StringComparison.Ordinal));
        Assert.Equal(1, orphan);

        // Không bị kẹt ở trạng thái đang chuyển màn hình.
        Assert.True(await nav.NavigateAsync<ScreenB>().Within());
        Assert.IsType<ScreenB>(nav.Current);
    });

    [Fact]
    public Task TryCloseCurrentAsync_accepted_closes_and_disposes() => Sta.RunAsync(async () =>
    {
        using var sp = NavigationRig.BuildServices();
        var nav = sp.GetRequiredService<NavigationService>();

        await nav.NavigateAsync<ScreenA>().Within();
        var current = Assert.IsType<ScreenA>(nav.Current);

        Assert.True(await nav.TryCloseCurrentAsync().Within());

        Assert.Null(nav.Current);
        Assert.True(current.IsClosed);
        Assert.True(current.Probe.IsDisposed);

        // Không còn màn hình nào thì đóng luôn được.
        Assert.True(await nav.TryCloseCurrentAsync().Within());
    });

    [Fact]
    public Task TryCloseCurrentAsync_still_succeeds_when_cleanup_fails() => Sta.RunAsync(async () =>
    {
        using var sp = NavigationRig.BuildServices();
        var nav = sp.GetRequiredService<NavigationService>();

        await nav.NavigateAsync<ScreenA>().Within();
        var current = Assert.IsType<ScreenA>(nav.Current);
        current.Close = Task.FromException(new IOException("cleanup failed"));

        // Màn hình đã mất: trả false hoặc ném lỗi sẽ để lại cửa sổ trống.
        Assert.True(await nav.TryCloseCurrentAsync().Within());
        Assert.Null(nav.Current);
        Assert.True(current.Probe.IsDisposed);
    });

    [Fact]
    public Task TryCloseCurrentAsync_refused_keeps_the_screen() => Sta.RunAsync(async () =>
    {
        using var sp = NavigationRig.BuildServices();
        var nav = sp.GetRequiredService<NavigationService>();

        await nav.NavigateAsync<ScreenA>().Within();
        var current = Assert.IsType<ScreenA>(nav.Current);
        current.CanClose = Task.FromResult(false);

        Assert.False(await nav.TryCloseCurrentAsync().Within());

        Assert.Same(current, nav.Current);
        Assert.False(current.IsClosed);
        Assert.False(current.Probe.IsDisposed);
    });

    [Fact]
    public Task Arguments_are_set_before_the_screen_is_shown_and_opened() => Sta.RunAsync(async () =>
    {
        using var sp = NavigationRig.BuildServices();
        var nav = sp.GetRequiredService<NavigationService>();
        var journal = sp.GetRequiredService<Journal>();
        nav.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(NavigationService.Current))
                journal.Add($"shown:{nav.CurrentArgs}");
        };

        Assert.True(await nav.NavigateAsync<ArgsScreen, string>("order 7").Within());

        Assert.Equal(["create:ArgsScreen", "init:order 7", "shown:order 7", "open:ArgsScreen"], journal.Entries);

        await nav.NavigateAsync<ScreenA>().Within();
        Assert.Null(nav.CurrentArgs);
    });

    [Fact]
    public Task Screen_that_needs_arguments_cannot_be_opened_without_them() => Sta.RunAsync(async () =>
    {
        using var sp = NavigationRig.BuildServices();
        var nav = sp.GetRequiredService<NavigationService>();
        await nav.NavigateAsync<ScreenA>().Within();
        var current = nav.Current;

        await Assert.ThrowsAsync<InvalidOperationException>(() => nav.NavigateAsync<ArgsScreen>());

        Assert.Same(current, nav.Current);
    });

    [Fact]
    public Task Failure_in_Initialize_keeps_the_old_screen() => Sta.RunAsync(async () =>
    {
        using var sp = NavigationRig.BuildServices();
        var nav = sp.GetRequiredService<NavigationService>();
        await nav.NavigateAsync<ScreenA>().Within();
        var current = Assert.IsType<ScreenA>(nav.Current);

        await Assert.ThrowsAsync<ArgumentException>(() => nav.NavigateAsync<ArgsScreen, string>("").Within());

        Assert.Same(current, nav.Current);
        Assert.Null(nav.CurrentArgs);
        Assert.False(current.Probe.IsDisposed);
    });
}
