namespace Desktop.Robot.Clicks.Linux
{
    static class Common
    {
        internal const int LEFT_BUTTON = 1;
        internal const int CENTER_BUTTON = 2;
        internal const int RIGHT_BUTTON = 3;
        internal const int UP_BUTTON = 4;
        internal const int DOWN_BUTTON = 5;

        internal static void Click(bool down, int button) => global::Desktop.Robot.Linux.Native.Click(down, button);

        // The same click records serve every Linux backend: X11 takes X button numbers,
        // the uinput/portal backends (context.Evdev set) take evdev BTN_* codes.
        internal static void Click(MouseContext context, bool down, int button)
        {
            if (context.Evdev == null)
            {
                Click(down, button);
                return;
            }

            var evdevButton = button switch
            {
                LEFT_BUTTON => global::Desktop.Robot.Linux.Evdev.EvdevCodes.BTN_LEFT,
                CENTER_BUTTON => global::Desktop.Robot.Linux.Evdev.EvdevCodes.BTN_MIDDLE,
                RIGHT_BUTTON => global::Desktop.Robot.Linux.Evdev.EvdevCodes.BTN_RIGHT,
                _ => throw new System.ArgumentOutOfRangeException(nameof(button)),
            };
            context.Evdev.Button(evdevButton, down);
        }
    }
}
