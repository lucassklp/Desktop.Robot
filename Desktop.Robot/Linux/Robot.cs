using Desktop.Robot.Clicks.Linux;
using System;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;

namespace Desktop.Robot.Linux
{
    public class Robot : AbstractRobot
    {
        public override Point GetMousePosition()
        {
            var pos = Marshal.PtrToStringAnsi(Native.GetMousePosition());
            var coords = pos.Split("x")
                .Select(x => Convert.ToInt32(x))
                .ToArray();

            return new Point(coords[0], coords[1]);
        }

        public override void KeyDown(Key key)
        {
            ApplyAutoDelay();
            var metadata = key.GetKeycode();
            Native.PressKeyCode(metadata.Keycode, false, metadata.ScanCode);
        }

        public override void KeyDown(char key)
        {
            ApplyAutoDelay();
            var flags = char.IsUpper(key) ? (1 << 0) : 0;
            Native.PressKey(key, true, flags);
        }

        public override void KeyPress(Key key)
        {
            ApplyAutoDelay();
            var metadata = key.GetKeycode();
            Native.PressKeyCode(metadata.Keycode, true, metadata.ScanCode);
            Native.PressKeyCode(metadata.Keycode, false, metadata.ScanCode);
        }

        public override void KeyPress(char key)
        {
            ApplyAutoDelay();
            var flags = char.IsUpper(key) ? (1 << 0) : 0;
            Native.PressKey(key, true, flags);
            Native.PressKey(key, false, flags);
        }

        public override void KeyUp(Key key)
        {
            ApplyAutoDelay();
            var metadata = key.GetKeycode();
            Native.PressKeyCode(metadata.Keycode, false, metadata.ScanCode);
        }

        public override void KeyUp(char key)
        {
            ApplyAutoDelay();
            var flags = char.IsUpper(key) ? (1 << 0) : 0;
            Native.PressKey(key, false, flags);
        }

        public override void MouseMove(int x, int y)
        {
            ApplyAutoDelay();
            Native.MoveMouse(x, y);
        }


        public override void MouseScroll(int value)
        {
            ApplyAutoDelay();
            DoMouseScroll(value, 100);
        }

        public override void MouseScroll(int value, TimeSpan duration)
        {
            MouseScroll(value, duration, 100);
        }

        public override void MouseScroll(int value, TimeSpan duration, int steps)
        {
            ApplyAutoDelay();
            for (int i = 0; i < steps; i++)
            {
                DoMouseScroll(value / steps, Convert.ToInt32(duration.TotalMilliseconds) / steps);
            }
        }

        private void DoMouseScroll(int value, int duration)
        {
            do
            {
                if (value < 0)
                {
                    Native.Click(true, Common.DOWN_BUTTON);
                    Thread.Sleep(duration);
                    Native.Click(false, Common.DOWN_BUTTON);
                    value++;
                }
                else
                {
                    Native.Click(true, Common.UP_BUTTON);
                    Thread.Sleep(duration);
                    Native.Click(false, Common.UP_BUTTON);
                    value--;
                }
            }
            while (value != 0);
        }
	}
}
