using System.Windows.Threading;

namespace WpfModular.Tests.Shell;

/// <summary>
/// Chạy test trên 1 thread STA riêng có Dispatcher đang chạy, giống UI thread thật.
/// Lỗi được trả về test; quá thời gian thì test fail thay vì treo.
/// </summary>
internal static class Sta
{
    public static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(10);

    public static Task RunAsync(Action body, TimeSpan? timeout = null) =>
        RunAsync(() => { body(); return Task.CompletedTask; }, timeout);

    public static async Task RunAsync(Func<Task> body, TimeSpan? timeout = null)
    {
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var ready = new TaskCompletionSource<Dispatcher>(TaskCreationOptions.RunContinuationsAsynchronously);

        var thread = new Thread(() =>
        {
            var dispatcher = Dispatcher.CurrentDispatcher;
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(dispatcher));

            // Lỗi từ callback đã post lên dispatcher cũng làm test fail.
            dispatcher.UnhandledException += (_, e) =>
            {
                e.Handled = true;
                done.TrySetException(e.Exception);
            };

            dispatcher.BeginInvoke(async () =>
            {
                try
                {
                    await body();
                    done.TrySetResult();
                }
                catch (Exception ex)
                {
                    done.TrySetException(ex);
                }
            });

            ready.SetResult(dispatcher);
            Dispatcher.Run();
        })
        {
            IsBackground = true, // Thread bị treo không giữ process lại.
            Name = "Test UI thread",
        };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();

        var uiDispatcher = await ready.Task;
        try
        {
            await done.Task.WaitAsync(timeout ?? DefaultTimeout);
        }
        catch (TimeoutException) when (!done.Task.IsCompleted)
        {
            throw new TimeoutException($"The test did not finish within {(timeout ?? DefaultTimeout).TotalSeconds}s.");
        }
        finally
        {
            uiDispatcher.BeginInvokeShutdown(DispatcherPriority.Send);
        }
    }

    /// <summary>Cho dispatcher chạy hết việc đang chờ (binding, layout) rồi mới tiếp tục.</summary>
    public static async Task DrainAsync()
    {
        await Dispatcher.Yield(DispatcherPriority.ContextIdle);
        await Dispatcher.Yield(DispatcherPriority.ContextIdle);
    }

    /// <summary>Chờ task với giới hạn ngắn, để task treo làm fail đúng chỗ.</summary>
    public static Task Within(this Task task, double seconds = 3) => task.WaitAsync(TimeSpan.FromSeconds(seconds));

    public static Task<T> Within<T>(this Task<T> task, double seconds = 3) => task.WaitAsync(TimeSpan.FromSeconds(seconds));
}
