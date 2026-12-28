using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;

namespace RobotTestApp;

// Hosts a real, visible Avalonia window on a dedicated UI thread for the lifetime of the
// xUnit test collection, so tests can drive Desktop.Robot's real OS-level input synthesis
// against it. This replaces the role MainWindow + StartWithClassicDesktopLifetime played
// in the original F# app: there, the window WAS the process; here, dotnet test is the
// process, so the window has to be bootstrapped and pumped independently.
public sealed class AvaloniaFixture : IDisposable
{
    private readonly Thread _uiThread;
    private readonly CancellationTokenSource _cts = new();

    public Window Window { get; }

    public AvaloniaFixture()
    {
        // Set up the robot first: the portal backend shows a permission dialog, which
        // has to be answered before the fullscreen test window covers the screen.
        RobotTestApp.Testing.TestRobot.Get();

        using var ready = new ManualResetEventSlim(false);
        Window? window = null;
        Exception? startupError = null;

        _uiThread = new Thread(() =>
        {
            try
            {
                AppBuilder.Configure<App>()
                    .UsePlatformDetect()
                    .SetupWithoutStarting();

                // Fullscreen so every absolute-coordinate Robot() move/click lands
                // somewhere on the window, regardless of screen resolution or where a
                // small window would've been placed.
                window = new Window
                {
                    Title = "Desktop.Robot test app",
                    WindowState = WindowState.FullScreen,
                };
                window.Show();
            }
            catch (Exception ex)
            {
                startupError = ex;
            }
            finally
            {
                ready.Set();
            }

            if (startupError is null)
                Dispatcher.UIThread.MainLoop(_cts.Token);
        })
        {
            IsBackground = true,
        };

        if (OperatingSystem.IsWindows())
            _uiThread.SetApartmentState(ApartmentState.STA);

        _uiThread.Start();
        ready.Wait();

        if (startupError is not null)
            throw new InvalidOperationException("Failed to start the Avalonia UI thread", startupError);

        Window = window!;
        WaitUntilFullScreen();
    }

    // Going fullscreen is asynchronous on a real desktop (the compositor moves and
    // resizes the window, maybe with an animation): wait until the window covers its
    // screen and its size has stopped changing, or the first test would compute screen
    // coordinates from a layout that's about to move.
    private void WaitUntilFullScreen()
    {
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(10);
        (PixelPoint position, Size size) last = default;
        var stableSince = DateTime.UtcNow;
        while (DateTime.UtcNow < deadline)
        {
            var (current, coversScreen) = Dispatcher.UIThread.InvokeAsync(() =>
            {
                var screen = Window.Screens.ScreenFromWindow(Window);
                var scaling = Window.RenderScaling;
                var size = Window.ClientSize;
                var covers = screen is not null &&
                             Math.Abs(size.Width * scaling - screen.Bounds.Width) < 2 &&
                             Math.Abs(size.Height * scaling - screen.Bounds.Height) < 2;
                return ((Window.Position, size), covers);
            }).GetAwaiter().GetResult();

            if (current != last)
            {
                last = current;
                stableSince = DateTime.UtcNow;
            }
            else if (coversScreen && DateTime.UtcNow - stableSince > TimeSpan.FromMilliseconds(300))
            {
                return;
            }
            Thread.Sleep(50);
        }
    }

    public void Dispose()
    {
        Dispatcher.UIThread.InvokeAsync(() => Window.Close()).Wait();
        _cts.Cancel();
        _uiThread.Join(TimeSpan.FromSeconds(5));
    }
}
