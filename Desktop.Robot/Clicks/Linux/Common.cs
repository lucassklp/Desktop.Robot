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
    }
}
