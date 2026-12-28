using Desktop.Robot;

namespace RobotTestApp.Testing;

// The robot every test drives. DESKTOP_ROBOT_TEST_BACKEND picks the Linux input backend:
// x11 (default), uinput or portal (see test.sh --backend). One robot is shared for the
// whole run, because the uinput devices and the portal session are costly to set up (the
// portal even asks the user); AutoDelay is reset on every Get so tests can't leak it.
public static class TestRobot
{
    public static string Backend { get; } =
        (Environment.GetEnvironmentVariable("DESKTOP_ROBOT_TEST_BACKEND") ?? "x11").Trim().ToLowerInvariant();

    // uinput and portal send physical key positions and type characters through the
    // compositor's keymap.
    public static bool IsEvdevBackend => Backend is "uinput" or "portal";

    // XKB layout the session uses, as test.sh found it (e.g. "us", "br"); null if unknown.
    public static string? Layout { get; } = Environment.GetEnvironmentVariable("DESKTOP_ROBOT_TEST_LAYOUT");

    private static readonly Lazy<Robot> Shared = new(Create, LazyThreadSafetyMode.ExecutionAndPublication);

    public static Robot Get(int autoDelay = 0)
    {
        var robot = Shared.Value;
        robot.AutoDelay = autoDelay;
        return robot;
    }

    private static Robot Create() => Backend switch
    {
        "x11" => new Robot(),
        "uinput" => new Robot(LinuxInputBackend.Uinput),
        "portal" => Robot.CreateAsync(new PortalOptions("io.github.desktop_robot.Tests")).GetAwaiter().GetResult(),
        _ => throw new InvalidOperationException(
            $"Unknown DESKTOP_ROBOT_TEST_BACKEND '{Backend}' (expected x11, uinput or portal)"),
    };
}
