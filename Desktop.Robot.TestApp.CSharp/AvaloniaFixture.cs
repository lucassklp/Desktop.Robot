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
    }

    public void Dispose()
    {
        Dispatcher.UIThread.InvokeAsync(() => Window.Close()).Wait();
        _cts.Cancel();
        _uiThread.Join(TimeSpan.FromSeconds(5));
    }
}
