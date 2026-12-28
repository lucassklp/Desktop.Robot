using Xunit;

namespace RobotTestApp.Testing;

// A [Fact] that only runs on Windows and is reported as skipped (not passed) elsewhere,
// for behavior that's only implemented there so far.
public sealed class WindowsOnlyFactAttribute : FactAttribute
{
    public WindowsOnlyFactAttribute(string reasonElsewhere)
    {
        if (!OperatingSystem.IsWindows())
            Skip = reasonElsewhere;
    }
}

// For Type(string) of characters that need modifiers on the current layout: only the
// Windows backend (VkKeyScan) and the Linux uinput/portal backends (xkbcommon) look the
// character up in the layout so far.
public sealed class LayoutAwareTypingFactAttribute : FactAttribute
{
    public LayoutAwareTypingFactAttribute()
    {
        if (!OperatingSystem.IsWindows() && !TestRobot.IsEvdevBackend)
            Skip = "KeyPress(char) only presses Shift for uppercase letters on Linux X11 and not at all on macOS yet - see docs/keyboard-layout.md";
    }
}

// For tests that press punctuation Key values and expect the US-layout character. On the
// uinput/portal backends a Key is a physical position (named after the US layout), so
// another layout types something else there: that's the intended behavior, not a bug.
public sealed class UsLayoutKeysFactAttribute : FactAttribute
{
    public UsLayoutKeysFactAttribute()
    {
        if (TestRobot.IsEvdevBackend && !(TestRobot.Layout ?? "").StartsWith("us", StringComparison.OrdinalIgnoreCase))
            Skip = $"Key is a physical position on the {TestRobot.Backend} backend and the layout is '{TestRobot.Layout ?? "unknown"}', not US";
    }
}

// Runs only on the uinput/portal backends with the given layout active.
public sealed class EvdevLayoutFactAttribute : FactAttribute
{
    public EvdevLayoutFactAttribute(string layout)
    {
        if (!TestRobot.IsEvdevBackend)
            Skip = "Needs the uinput or portal backend (layout-aware typing on Linux)";
        else if (!string.Equals(TestRobot.Layout, layout, StringComparison.OrdinalIgnoreCase))
            Skip = $"Needs the '{layout}' keyboard layout (active: '{TestRobot.Layout ?? "unknown"}')";
    }
}
