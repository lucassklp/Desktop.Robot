using System.Reactive;
using System.Reactive.Linq;
using System.Reactive.Subjects;
using System.Reactive.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Threading;

namespace RobotTestApp.Testing;

public static class UITestHelpers
{
    // Resets the window content, runs the test body on the Avalonia UI thread, and fails
    // the test if it doesn't complete within the timeout (default 5s).
    public static async Task RunUiTestAsync(Window window, Func<Task> testBody, TimeSpan? timeout = null)
    {
        // The test method itself runs on an xUnit worker thread, which never has
        // AvaloniaSynchronizationContext.Current set (that's thread-static and only
        // installed on the dedicated UI thread's message loop). Dispatcher.UIThread is a
        // global handle to that thread reachable from anywhere, so hop onto it via
        // InvokeAsync rather than trying to capture/restore a sync context from here.
        Task Body() => Dispatcher.UIThread.InvokeAsync(async () =>
        {
            window.Content = null;
            await testBody();
        });

        var completedInTime = await AsyncUtils.AwaitOrTimeoutAsync(Body(), timeout ?? TimeSpan.FromSeconds(5));
        if (!completedInTime)
            throw new TimeoutException("Timed out doing ui test");
    }

    public static Task WaitInitializedAsync(Control control)
    {
        if (control.IsInitialized)
            return Task.CompletedTask;

        var tcs = new TaskCompletionSource();

        void Handler(object? sender, EventArgs e)
        {
            control.LayoutUpdated -= Handler;
            tcs.TrySetResult();
        }

        control.LayoutUpdated += Handler;
        return tcs.Task;
    }

    // Does an action and returns the first element observed while doing it (or None on timeout).
    public static async Task<Option<T>> AttemptUIActionAsync<T>(
        IObservable<T> observation, Func<Task> action, TimeSpan? timeout = null)
    {
        var eventTask = observation.FirstAsync().ToTask();
        await action();
        return await AsyncUtils.AwaitOrTimeoutAsync(eventTask, timeout ?? TimeSpan.FromSeconds(1));
    }

    // Does an action on the threadpool (so the UI thread can keep pumping events), and
    // collects every element observed while it runs.
    public static async Task<IReadOnlyList<T>> AttemptUIActionListAsync<T>(
        IObservable<T> observation, Func<Task> action, TimeSpan? timeout = null)
    {
        var stop = new Subject<Unit>();
        var listTask = observation.TakeUntil(stop).ToList().ToTask();

        await AsyncUtils.RunOnThreadPoolThenBackAsync(action);
        stop.OnNext(Unit.Default);
        stop.OnCompleted();

        var result = await AsyncUtils.AwaitOrTimeoutAsync(listTask, timeout ?? TimeSpan.FromSeconds(5));
        return result.HasValue ? (IReadOnlyList<T>)result.Value : Array.Empty<T>();
    }
}
