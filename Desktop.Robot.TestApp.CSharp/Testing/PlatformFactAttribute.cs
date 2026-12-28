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
