namespace RobotTestApp.Testing;

public static class AsyncUtils
{
    public static async Task<Option<T>> AwaitOrTimeoutAsync<T>(Task<T> task, TimeSpan timeout)
    {
        var completed = await Task.WhenAny(task, Task.Delay(timeout));
        if (completed != task)
            return Option<T>.None();

        return Option<T>.Some(await task);
    }

    public static async Task<bool> AwaitOrTimeoutAsync(Task task, TimeSpan timeout)
    {
        var completed = await Task.WhenAny(task, Task.Delay(timeout));
        if (completed != task)
            return false;

        await task; // propagate exceptions
        return true;
    }

    public static Task SwitchToContextAsync(SynchronizationContext? context)
    {
        if (context is null)
            return Task.CompletedTask;

        var tcs = new TaskCompletionSource();
        context.Post(_ => tcs.SetResult(), null);
        return tcs.Task;
    }

    public static async Task<T> RunOnThreadPoolThenBackAsync<T>(Func<Task<T>> action)
    {
        var context = SynchronizationContext.Current;
        await Task.Run(() => { }).ConfigureAwait(false);
        var result = await action().ConfigureAwait(false);
        await SwitchToContextAsync(context);
        return result;
    }

    public static async Task RunOnThreadPoolThenBackAsync(Func<Task> action)
    {
        var context = SynchronizationContext.Current;
        await Task.Run(() => { }).ConfigureAwait(false);
        await action().ConfigureAwait(false);
        await SwitchToContextAsync(context);
    }
}
