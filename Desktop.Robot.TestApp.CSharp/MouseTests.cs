using System.Reactive.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Desktop.Robot;
using Desktop.Robot.Clicks;
using Desktop.Robot.Extensions;
using RobotTestApp.Testing;
using Xunit;
using DrawingPoint = System.Drawing.Point;

namespace RobotTestApp;

public enum MouseButton
{
    LeftButton,
    MiddleButton,
    RightButton,
}

public sealed record MouseButtonsState(
    bool IsLeftButtonPressed,
    bool IsMiddleButtonPressed,
    bool IsRightButtonPressed);

[Collection(AvaloniaTestCollection.Name)]
[TestCaseOrderer(TestPriorityOrderer.TypeName, TestPriorityOrderer.AssemblyName)]
public class MouseTests
{
    private readonly Window _window;

    public MouseTests(AvaloniaFixture fixture) => _window = fixture.Window;

    private static readonly MouseButtonsState NoMouseButtonsPressed = new(false, false, false);

    private static MouseButtonsState GetMouseButtonsState(PointerPointProperties properties) => new(
        properties.IsLeftButtonPressed,
        properties.IsMiddleButtonPressed,
        properties.IsRightButtonPressed);

    private static MouseButtonsState SingleMouseButtonPressed(MouseButton mouseButton) => new(
        mouseButton == MouseButton.LeftButton,
        mouseButton == MouseButton.MiddleButton,
        mouseButton == MouseButton.RightButton);

    private static IClick ClickFor(MouseButton mouseButton, int? delay = null) => mouseButton switch
    {
        MouseButton.LeftButton => delay is { } d ? Mouse.LeftButton(d) : Mouse.LeftButton(),
        MouseButton.MiddleButton => delay is { } d2 ? Mouse.MiddleButton(d2) : Mouse.MiddleButton(),
        MouseButton.RightButton => delay is { } d3 ? Mouse.RightButton(d3) : Mouse.RightButton(),
        _ => throw new ArgumentOutOfRangeException(nameof(mouseButton)),
    };

    private static PixelPoint ToPixelPoint(Point p) => new((int)p.X, (int)p.Y);
    private static DrawingPoint ToDrawingPoint(PixelPoint p) => new(p.X, p.Y);
    private DrawingPoint ToScreenPoint(Point p)
    {
        var sp = _window.PointToScreen(p);
        return new DrawingPoint(sp.X, sp.Y);
    }

    // For these mouse tests, it's important they run in order: the earlier ones (like
    // clicking) assume the mouse is already positioned over the window from a previous test.

    [Fact]
    [TestPriority(0)]
    public async Task CanClick()
    {
        await UITestHelpers.RunUiTestAsync(_window, async () =>
        {
            var btn = new Button { Content = "Can left click?" };
            _window.Content = btn;
            await UITestHelpers.WaitInitializedAsync(btn);

            // The button only takes its natural size at the window's top-left, so put the
            // pointer on it instead of relying on wherever the cursor happens to start
            // (on a fresh CI display that's the screen center, which misses it).
            while (btn.Bounds.Width <= 0)
                await Task.Delay(10);
            var btnCenter = btn.PointToScreen(new Point(btn.Bounds.Width / 2, btn.Bounds.Height / 2));
            TestRobot.Get().MouseMove(ToDrawingPoint(btnCenter));

            var clickObservable = EventObservables.ToObservable<RoutedEventArgs>(
                h => btn.Click += h, h => btn.Click -= h);

            var clickEvent = await UITestHelpers.AttemptUIActionAsync(clickObservable, () =>
            {
                TestRobot.Get().Click(Mouse.LeftButton());
                return Task.CompletedTask;
            });

            Assert.True(clickEvent.HasValue, "Robot should click the button");
        });
    }

    [Theory]
    [TestPriority(1)]
    [InlineData(MouseButton.LeftButton)]
    [InlineData(MouseButton.MiddleButton)]
    [InlineData(MouseButton.RightButton)]
    public async Task MouseClickPressesAndReleases(MouseButton mouseButton)
    {
        await UITestHelpers.RunUiTestAsync(_window, async () =>
        {
            var pressed = EventObservables.ToObservable<PointerPressedEventArgs>(
                    h => _window.PointerPressed += h, h => _window.PointerPressed -= h)
                .Select(e => GetMouseButtonsState(e.GetCurrentPoint(_window).Properties));
            var released = EventObservables.ToObservable<PointerReleasedEventArgs>(
                    h => _window.PointerReleased += h, h => _window.PointerReleased -= h)
                .Select(e => GetMouseButtonsState(e.GetCurrentPoint(_window).Properties));
            var observation = pressed.Zip(released, (p, r) => (Pressed: p, Released: r));

            var pointerEvents = await UITestHelpers.AttemptUIActionAsync(observation, () =>
            {
                TestRobot.Get().Click(ClickFor(mouseButton, delay: 10));
                return Task.CompletedTask;
            });

            Assert.True(pointerEvents.HasValue, "Robot should press and release on window");
            var (whenPressed, whenReleased) = pointerEvents.Value;
            Assert.Equal(SingleMouseButtonPressed(mouseButton), whenPressed);
            Assert.Equal(NoMouseButtonsPressed, whenReleased);
        });
    }

    [Theory]
    [TestPriority(2)]
    [InlineData(MouseButton.LeftButton)]
    [InlineData(MouseButton.RightButton)]
    [InlineData(MouseButton.MiddleButton)]
    public async Task MouseDownThenUpSeparately(MouseButton mouseButton)
    {
        await UITestHelpers.RunUiTestAsync(_window, async () =>
        {
            var pressed = EventObservables.ToObservable<PointerPressedEventArgs>(
                    h => _window.PointerPressed += h, h => _window.PointerPressed -= h)
                .Select(e => (State: GetMouseButtonsState(e.GetCurrentPoint(_window).Properties), e.Timestamp));
            var released = EventObservables.ToObservable<PointerReleasedEventArgs>(
                    h => _window.PointerReleased += h, h => _window.PointerReleased -= h)
                .Select(e => (State: GetMouseButtonsState(e.GetCurrentPoint(_window).Properties), e.Timestamp));
            var observation = pressed.Zip(released, (p, r) => (Pressed: p, Released: r));

            var delayBeforeRelease = TimeSpan.FromMilliseconds(100);
            var pointerEvents = await UITestHelpers.AttemptUIActionAsync(observation, async () =>
            {
                var click = ClickFor(mouseButton);
                TestRobot.Get().MouseDown(click);
                await Task.Delay(delayBeforeRelease);
                TestRobot.Get().MouseUp(click);
            });

            Assert.True(pointerEvents.HasValue, "Robot should press and release on window");
            var (whenPressed, whenReleased) = pointerEvents.Value;
            Assert.Equal(SingleMouseButtonPressed(mouseButton), whenPressed.State);
            Assert.Equal(NoMouseButtonsPressed, whenReleased.State);

            // Compare the OS's own event timestamps (ms), not the time each event reached
            // the UI thread: on a slow runner the press can be dispatched late, which made
            // the delay look shorter than it was. Windows stamps input messages in ~15.6ms
            // timer ticks, so allow up to one tick (plus a little) of granularity.
            var observedDelay = TimeSpan.FromMilliseconds(whenReleased.Timestamp - whenPressed.Timestamp);
            Assert.True(observedDelay >= delayBeforeRelease - TimeSpan.FromMilliseconds(20), "Should wait before releasing");
            Assert.True(observedDelay < delayBeforeRelease * 1.5, "Should not have that much overhead time");
        });
    }

    [Fact]
    [TestPriority(3)]
    public async Task CanScrollVertical()
    {
        await UITestHelpers.RunUiTestAsync(_window, async () =>
        {
            var wheelDeltas = EventObservables.ToObservable<PointerWheelEventArgs>(
                    h => _window.PointerWheelChanged += h, h => _window.PointerWheelChanged -= h)
                .Select(e => e.Delta);

            var robot = TestRobot.Get(autoDelay: 100);

            // Under XWayland (the uinput and portal backends on a real session) the first
            // wheel event a client sees only sets the baseline of XI2's smooth-scroll
            // valuator and produces no delta. Scroll once, unobserved, before measuring.
            await AsyncUtils.RunOnThreadPoolThenBackAsync(() =>
            {
                robot.MouseScroll(-1);
                return Task.CompletedTask;
            });
            await Task.Delay(200);

            var deltaEvents = await UITestHelpers.AttemptUIActionListAsync(wheelDeltas, async () =>
            {
                robot.MouseScroll(1); // scroll down
                robot.MouseScroll(-1); // then scroll up
                // On a real session the last event goes kernel -> compositor -> XWayland ->
                // app; give it time to arrive before the collection stops.
                await Task.Delay(300);
            });

            Assert.Equal(2, deltaEvents.Count);
            Assert.All(deltaEvents, delta => Assert.Equal(0, delta.X));
            Assert.True(deltaEvents[0].Y < 0, "Should scroll down first");
            Assert.True(deltaEvents[1].Y > 0, "Should scroll up next");
        });
    }

    [Fact]
    [TestPriority(4)]
    public async Task CanMoveToPoint()
    {
        await UITestHelpers.RunUiTestAsync(_window, async () =>
        {
            var center = ToPixelPoint(_window.Bounds.Center);
            var screenPoint = _window.PointToScreen(_window.Bounds.Center);

            var pointerMoved = EventObservables.ToObservable<PointerEventArgs>(
                    h => _window.PointerMoved += h, h => _window.PointerMoved -= h)
                .Select(e => ToPixelPoint(e.GetPosition(_window)));

            var movedPositions = await UITestHelpers.AttemptUIActionListAsync(pointerMoved, async () =>
            {
                TestRobot.Get().MouseMove(ToDrawingPoint(screenPoint));
                await Task.Delay(1000);
            });

            Assert.NotEmpty(movedPositions);
            // sometimes it emits two events first with the starting position.
            Assert.True(movedPositions.Count <= 2, "Should go directly, without emitting too many moved events");
            Assert.Equal(center, movedPositions[^1]);
        });
    }

    [Fact]
    [TestPriority(5)]
    public async Task CanMoveLinear()
    {
        await UITestHelpers.RunUiTestAsync(_window, async () =>
        {
            var pointerMoved = EventObservables.ToObservable<PointerEventArgs>(
                    h => _window.PointerMoved += h, h => _window.PointerMoved -= h)
                .Select(e => ToPixelPoint(e.GetPosition(_window)));

            var bottomLeft = ToScreenPoint(_window.Bounds.BottomLeft);
            var topRight = ToScreenPoint(_window.Bounds.TopRight);

            // LinearMovement steps every Thread.Sleep(5), but Windows' default timer
            // resolution (~15.6ms) turns that into ~16ms steps, so 200ms only produced
            // about a dozen moves there. 500ms (the library default) leaves headroom.
            var duration = TimeSpan.FromMilliseconds(500);
            var movedEvents = await UITestHelpers.AttemptUIActionListAsync(pointerMoved, () =>
            {
                TestRobot.Get().MouseMove(bottomLeft); // goto bottom left at start
                TestRobot.Get().LinearMovement(topRight, duration); // then move mouse towards the top right
                return Task.CompletedTask;
            });

            Assert.True(movedEvents.Count > 10, "LinearMovement should lead to many PointerMoved events");
            var xPositions = movedEvents.Skip(2).Select(p => p.X).ToList(); // skip goto at start
            var yPositions = movedEvents.Skip(2).Select(p => p.Y).ToList(); // skip goto at start
            Assert.True(xPositions.SequenceEqual(xPositions.OrderBy(x => x)), "Should move left to right");
            Assert.True(yPositions.SequenceEqual(yPositions.OrderByDescending(y => y)), "Should move bottom to top");
        });
    }

    [Fact]
    [TestPriority(6)]
    public async Task TimeSpanForLinearMovement()
    {
        await UITestHelpers.RunUiTestAsync(_window, () =>
        {
            var bottomLeft = ToScreenPoint(_window.Bounds.BottomLeft);
            var topRight = ToScreenPoint(_window.Bounds.TopRight);

            TestRobot.Get().MouseMove(bottomLeft); // goto bottom left at start
            var duration = TimeSpan.FromMilliseconds(150);
            var sw = System.Diagnostics.Stopwatch.StartNew();
            TestRobot.Get().LinearMovement(topRight, duration); // then move mouse towards the top right
            sw.Stop();

            var actualDuration = sw.Elapsed;
            var minAcceptable = duration - TimeSpan.FromMilliseconds(5);
            var maxAcceptable = duration + TimeSpan.FromMilliseconds(50);
            Assert.True(actualDuration >= minAcceptable, "Should spend approx duration to do the movement");
            Assert.True(actualDuration < maxAcceptable, "Should not spend too much more time than requested duration");

            return Task.CompletedTask;
        });
    }
}
