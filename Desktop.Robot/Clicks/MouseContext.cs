using System.Drawing;

namespace Desktop.Robot.Clicks
{
    public class MouseContext
    {
        public Point Position { get; }

        public MouseContext(Point position)
        {
            Position = position;
        }

        internal MouseContext(Point position, global::Desktop.Robot.Linux.Evdev.IEvdevSink evdev) : this(position)
        {
            Evdev = evdev;
        }

        // Set when the robot runs on a Wayland-era Linux backend (uinput, portal), so
        // the Linux click records send their button through it instead of X11.
        internal global::Desktop.Robot.Linux.Evdev.IEvdevSink Evdev { get; }
    }
}
