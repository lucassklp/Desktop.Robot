using System.Drawing;
using Desktop.Robot.Clicks;
using System.Runtime.InteropServices;
using System;
using System.Threading;
using System.Threading.Tasks;
using Desktop.Robot.Linux.Evdev;
using Desktop.Robot.Linux.Portal;
using Desktop.Robot.Linux.Uinput;

namespace Desktop.Robot
{
    public class Robot : IRobot, IDisposable
    {
        private readonly IRobot robot;

        public Robot()
        {
            if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
            {
                robot = RuntimeInformation.ProcessArchitecture == Architecture.Arm64 ? 
                    new OSX.Arm.Robot() : new OSX.Intel.Robot();
            }
            else if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
            {
                robot = new Windows.Robot();
            }
            else if (RuntimeInformation.IsOSPlatform(OSPlatform.Linux))
            {
                robot = new Linux.Robot();
            }
            else
            {
                throw new PlatformNotSupportedException();
            }
        }

        /// <summary>
        /// A robot using a specific Linux input backend. <see cref="LinuxInputBackend.Portal"/>
        /// needs the user's consent through a dialog, so it's created with
        /// <see cref="CreateAsync(PortalOptions, CancellationToken)"/> instead.
        /// </summary>
        /// <param name="backend">How to send input. See <see cref="LinuxInputBackend"/>.</param>
        /// <param name="options">Settings for <see cref="LinuxInputBackend.Uinput"/>; ignored otherwise.</param>
        /// <exception cref="PlatformNotSupportedException">Not running on Linux.</exception>
        /// <exception cref="InvalidOperationException">The backend can't be used here (for example, no access to /dev/uinput).</exception>
        public Robot(LinuxInputBackend backend, UinputOptions options = null)
        {
            if (!RuntimeInformation.IsOSPlatform(OSPlatform.Linux))
                throw new PlatformNotSupportedException("Input backends can only be chosen on Linux.");
            switch (backend)
            {
                case LinuxInputBackend.X11:
                    robot = new Linux.Robot();
                    break;
                case LinuxInputBackend.Uinput:
                    robot = new EvdevRobot(new UinputSink(options), ownsSink: true);
                    break;
                case LinuxInputBackend.Portal:
                    throw new InvalidOperationException(
                        "The portal backend asks the user for permission first; create it with Robot.CreateAsync(new PortalOptions(appId)).");
                default:
                    throw new ArgumentOutOfRangeException(nameof(backend));
            }
        }

        private Robot(IRobot robot)
        {
            this.robot = robot;
        }

        /// <summary>
        /// Starts a remote-desktop session through the xdg-desktop-portal RemoteDesktop
        /// portal (Wayland, Linux only) and returns a robot that sends input through it.
        /// The first time, the desktop shows a permission dialog and this waits for the
        /// user's answer; the approval is remembered (see <see cref="PortalOptions.RestoreTokenFile"/>)
        /// so later runs don't ask again. Dispose the robot to end the session.
        /// </summary>
        /// <exception cref="PlatformNotSupportedException">Not running on Linux.</exception>
        /// <exception cref="UnauthorizedAccessException">The user declined the request.</exception>
        /// <exception cref="TimeoutException">No answer within <see cref="PortalOptions.Timeout"/>.</exception>
        /// <exception cref="InvalidOperationException">No usable RemoteDesktop portal, or it failed.</exception>
        public static async Task<Robot> CreateAsync(PortalOptions options, CancellationToken cancellationToken = default)
        {
            if (options == null) throw new ArgumentNullException(nameof(options));
            if (!RuntimeInformation.IsOSPlatform(OSPlatform.Linux))
                throw new PlatformNotSupportedException("The portal backend is Linux-only.");

            var (session, eis) = await PortalSession.StartAsync(options, cancellationToken).ConfigureAwait(false);
            EiSink sink;
            try
            {
                // libei takes ownership of the socket.
                var fd = (int)eis.DangerousGetHandle();
                eis.SetHandleAsInvalid();
                sink = new EiSink(fd, options.AppId, session.Dispose);
            }
            catch
            {
                eis.Dispose();
                session.Dispose();
                throw;
            }

            try
            {
                await Task.Run(() => sink.WaitUntilReady(options.Timeout, cancellationToken), cancellationToken).ConfigureAwait(false);
            }
            catch
            {
                sink.Dispose();
                throw;
            }
            return new Robot(new EvdevRobot(sink, ownsSink: true));
        }

        /// <summary>Releases the backend's resources (ends a portal session). A no-op for the default backends.</summary>
        public void Dispose()
        {
            (robot as IDisposable)?.Dispose();
        }

        public int AutoDelay { get => robot.AutoDelay; set => robot.AutoDelay = value; }

        public void Click(IClick click)
        {
            robot.Click(click);
        }

        public Image CreateScreenCapture(Rectangle screenRect)
        {
            return robot.CreateScreenCapture(screenRect);
        }

        public void Delay(int ms)
        {
            robot.Delay(ms);
        }

        public Point GetMousePosition()
        {
            return robot.GetMousePosition();
        }

        public Color GetPixelColor(int x, int y)
        {
            return robot.GetPixelColor(x, y);
        }

        public void KeyDown(Key key)
        {
            robot.KeyDown(key);
        }

        public void KeyDown(char key)
        {
            robot.KeyDown(key);
        }


        public void KeyPress(Key key)
        {
            robot.KeyPress(key);
        }

        public void KeyPress(char key)
        {
            robot.KeyPress(key);
        }

        public void KeyUp(Key key)
        {
            robot.KeyUp(key);
        }

        public void KeyUp(char key)
        {
            robot.KeyUp(key);
        }

        public void MouseDown(IClick click)
        {
            robot.MouseDown(click);
        }

        public void MouseMove(int x, int y)
        {
            robot.MouseMove(x, y);
        }

        public void MouseMove(Point p)
        {
            robot.MouseMove(p);
        }

        public void MouseScroll(int value)
        {
            robot.MouseScroll(-1 * value);
        }

        public void MouseScroll(int value, TimeSpan duration)
        {
            robot.MouseScroll(-1 * value, duration);
        }

        public void MouseScroll(int value, TimeSpan duration, int steps)
        {
            robot.MouseScroll(-1 * value, duration, steps); 
        }

        public void MouseUp(IClick click)
        {
            robot.MouseUp(click);
        }
    }
}