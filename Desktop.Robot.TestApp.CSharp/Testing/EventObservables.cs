using System.Reactive.Linq;

namespace RobotTestApp.Testing;

/// <summary>
/// Avalonia 11+ exposes routed events (PointerPressed, Click, KeyDown, ...) as plain CLR
/// events rather than IObservable&lt;T&gt; properties (unlike the old Avalonia 0.10 this app
/// was originally written against). This bridges a CLR event back to an IObservable&lt;T&gt; so
/// the rest of the test plumbing (Select/Where/Zip/FirstAsync/TakeUntil) works unchanged.
/// </summary>
public static class EventObservables
{
    public static IObservable<TEventArgs> ToObservable<TEventArgs>(
        Action<EventHandler<TEventArgs>> add,
        Action<EventHandler<TEventArgs>> remove) =>
        Observable.FromEventPattern<TEventArgs>(add, remove).Select(ep => ep.EventArgs);
}
