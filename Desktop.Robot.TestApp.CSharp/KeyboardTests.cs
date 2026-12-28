using System.Reactive.Linq;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Desktop.Robot;
using Desktop.Robot.Extensions;
using RobotTestApp.Testing;
using Xunit;
using AKey = Avalonia.Input.Key;
using Key = Desktop.Robot.Key;

namespace RobotTestApp;

[Collection(AvaloniaTestCollection.Name)]
public class KeyboardTests
{
    private readonly Window _window;

    public KeyboardTests(AvaloniaFixture fixture) => _window = fixture.Window;

    private static bool TryToAvaloniaKey(Key key, out AKey avaloniaKey, out string? error)
    {
        error = null;
        switch (key)
        {
            case Key.A: avaloniaKey = AKey.A; return true;
            case Key.B: avaloniaKey = AKey.B; return true;
            case Key.C: avaloniaKey = AKey.C; return true;
            case Key.D: avaloniaKey = AKey.D; return true;
            case Key.E: avaloniaKey = AKey.E; return true;
            case Key.F: avaloniaKey = AKey.F; return true;
            case Key.G: avaloniaKey = AKey.G; return true;
            case Key.H: avaloniaKey = AKey.H; return true;
            case Key.I: avaloniaKey = AKey.I; return true;
            case Key.J: avaloniaKey = AKey.J; return true;
            case Key.K: avaloniaKey = AKey.K; return true;
            case Key.L: avaloniaKey = AKey.L; return true;
            case Key.M: avaloniaKey = AKey.M; return true;
            case Key.N: avaloniaKey = AKey.N; return true;
            case Key.O: avaloniaKey = AKey.O; return true;
            case Key.P: avaloniaKey = AKey.P; return true;
            case Key.Q: avaloniaKey = AKey.Q; return true;
            case Key.R: avaloniaKey = AKey.R; return true;
            case Key.S: avaloniaKey = AKey.S; return true;
            case Key.T: avaloniaKey = AKey.T; return true;
            case Key.U: avaloniaKey = AKey.U; return true;
            case Key.V: avaloniaKey = AKey.V; return true;
            case Key.W: avaloniaKey = AKey.W; return true;
            case Key.X: avaloniaKey = AKey.X; return true;
            case Key.Y: avaloniaKey = AKey.Y; return true;
            case Key.Z: avaloniaKey = AKey.Z; return true;
            case Key.Zero: avaloniaKey = AKey.D0; return true;
            case Key.One: avaloniaKey = AKey.D1; return true;
            case Key.Two: avaloniaKey = AKey.D2; return true;
            case Key.Three: avaloniaKey = AKey.D3; return true;
            case Key.Four: avaloniaKey = AKey.D4; return true;
            case Key.Five: avaloniaKey = AKey.D5; return true;
            case Key.Six: avaloniaKey = AKey.D6; return true;
            case Key.Seven: avaloniaKey = AKey.D7; return true;
            case Key.Eight: avaloniaKey = AKey.D8; return true;
            case Key.Nine: avaloniaKey = AKey.D9; return true;
            case Key.Comma: avaloniaKey = AKey.OemComma; return true;
            case Key.Semicolon: avaloniaKey = AKey.OemSemicolon; return true;
            case Key.Dot: avaloniaKey = AKey.OemPeriod; return true;
            case Key.Backslash: avaloniaKey = AKey.OemBackslash; return true;
            case Key.Shift: avaloniaKey = AKey.LeftShift; return true;
            case Key.Control: avaloniaKey = AKey.LeftCtrl; return true;
            case Key.Alt: avaloniaKey = AKey.LeftAlt; return true;
            case Key.CapsLock: avaloniaKey = AKey.CapsLock; return true;
            case Key.Enter: avaloniaKey = AKey.Enter; return true;
            case Key.Tab: avaloniaKey = AKey.Tab; return true;
            case Key.Delete: avaloniaKey = AKey.Delete; return true;
            case Key.Esc: avaloniaKey = AKey.Escape; return true;
            case Key.Insert: avaloniaKey = AKey.Insert; return true;
            case Key.Home: avaloniaKey = AKey.Home; return true;
            case Key.End: avaloniaKey = AKey.End; return true;
            case Key.PageUp: avaloniaKey = AKey.PageUp; return true;
            case Key.PageDown: avaloniaKey = AKey.PageDown; return true;
            case Key.Backspace: avaloniaKey = AKey.Back; return true;
            case Key.Plus: avaloniaKey = AKey.OemPlus; return true;
            case Key.Minus: avaloniaKey = AKey.OemMinus; return true;
            case Key.PrintScreen: avaloniaKey = AKey.PrintScreen; return true;
            case Key.NumLock: avaloniaKey = AKey.NumLock; return true;
            case Key.Pause: avaloniaKey = AKey.Pause; return true;
            case Key.F1: avaloniaKey = AKey.F1; return true;
            case Key.F2: avaloniaKey = AKey.F2; return true;
            case Key.F3: avaloniaKey = AKey.F3; return true;
            case Key.F4: avaloniaKey = AKey.F4; return true;
            case Key.F5: avaloniaKey = AKey.F5; return true;
            case Key.F6: avaloniaKey = AKey.F6; return true;
            case Key.F7: avaloniaKey = AKey.F7; return true;
            case Key.F8: avaloniaKey = AKey.F8; return true;
            case Key.F9: avaloniaKey = AKey.F9; return true;
            case Key.F10: avaloniaKey = AKey.F10; return true;
            case Key.F11: avaloniaKey = AKey.F11; return true;
            case Key.F12: avaloniaKey = AKey.F12; return true;
            // Same "no direct Avalonia equivalent" set as the F# original (Key.Colon,
            // Key.Dollar, Key.Slash's shifted siblings, bracket/brace punctuation not
            // covered above, modifiers with no Left/Right-agnostic mapping, etc.)
            case Key.Colon:
            case Key.Dollar:
            case Key.Percent:
            case Key.LessThan:
            case Key.Equal:
            case Key.GreaterThan:
            case Key.QuotationMark:
            case Key.OpenParenthesis:
            case Key.CloseParenthesis:
            case Key.OpenBracket:
            case Key.CloseBracket:
            case Key.OpenBrace:
            case Key.CloseBrace:
            case Key.Interrogation:
            case Key.Command:
            case Key.Option:
            case Key.ScrollLock:
            case Key.Slash:
                avaloniaKey = default;
                error = $"({key}) is not actually a key..."; // or maybe I'm missing something
                return false;
            default:
                avaloniaKey = default;
                error = $"Unhandled key enum ({key})";
                return false;
        }
    }

    private static readonly Key[] AlphabetKeys =
    {
        Key.A, Key.B, Key.C, Key.D, Key.E, Key.F, Key.G, Key.H, Key.I, Key.J, Key.K, Key.L, Key.M,
        Key.N, Key.O, Key.P, Key.Q, Key.R, Key.S, Key.T, Key.U, Key.V, Key.W, Key.X, Key.Y, Key.Z,
    };

    private static readonly Key[] DigitKeys =
    {
        Key.Zero, Key.One, Key.Two, Key.Three, Key.Four, Key.Five, Key.Six, Key.Seven, Key.Eight, Key.Nine,
    };

    public static IEnumerable<object[]> AlphabetKeysData => AlphabetKeys.Select(k => new object[] { k });
    public static IEnumerable<object[]> DigitKeysData => DigitKeys.Select(k => new object[] { k });
    public static IEnumerable<object[]> AllKeysData => Enum.GetValues<Key>().Select(k => new object[] { k });

    private static async Task PressKeyAndWaitForEventAsync(Control control, Key key)
    {
        Assert.True(TryToAvaloniaKey(key, out var avaloniaKey, out _), "Must pass in ok key");

        var observation = EventObservables.ToObservable<KeyEventArgs>(
                h => control.KeyDown += h, h => control.KeyDown -= h)
            .Where(e => e.Key == avaloniaKey);

        var didHandleTypingEvent = await UITestHelpers.AttemptUIActionAsync(observation, () =>
        {
            TestRobot.Get().KeyPress(key);
            return Task.CompletedTask;
        });

        Assert.True(didHandleTypingEvent.HasValue, "Should get event from the keypress");
    }

    // uiTest but with a textbox that's in focus.
    private async Task RunKeyboardTestAsync(Func<TextBox, Task> testBody)
    {
        await UITestHelpers.RunUiTestAsync(_window, async () =>
        {
            var tb = new TextBox();
            _window.Content = tb;
            await UITestHelpers.WaitInitializedAsync(tb);

            var gotFocusObservable = EventObservables.ToObservable<FocusChangedEventArgs>(
                h => tb.GotFocus += h, h => tb.GotFocus -= h);
            var gotFocus = await UITestHelpers.AttemptUIActionAsync(gotFocusObservable, () =>
            {
                tb.Focus();
                return Task.CompletedTask;
            });
            Assert.True(gotFocus.HasValue, "Should get focus of textbox");

            await testBody(tb);
        });
    }

    private Task RunTextboxTestAsync(string expectedMessage, Action<IRobot> robotAction) =>
        RunKeyboardTestAsync(async tb =>
        {
            await AsyncUtils.RunOnThreadPoolThenBackAsync(() =>
            {
                robotAction(TestRobot.Get());
                return Task.CompletedTask;
            });
            await PressKeyAndWaitForEventAsync(tb, Key.Esc);
            Assert.Equal(expectedMessage, tb.Text);
        });

    // Checks the text only after a following Esc arrives: the KeyDown for A can be
    // observed before the character itself is inserted (on Windows the character comes
    // in a separate WM_CHAR message), which made this flaky.
    [Fact]
    public Task SimpleKeypress() => RunTextboxTestAsync("a", robot => robot.KeyPress(Key.A));

    [Fact]
    public Task CanTypeASimpleMessage() => RunKeyboardTestAsync(async tb =>
    {
        const string message = "hello world";
        await AsyncUtils.RunOnThreadPoolThenBackAsync(() =>
        {
            TestRobot.Get().Type(message);
            return Task.CompletedTask;
        });
        await PressKeyAndWaitForEventAsync(tb, Key.Esc);

        Assert.Equal(message, tb.Text);
    });

    // Todo: Test modifiers
    // Todo: Test KeyDown and KeyUp separately
    // Todo: Test CombineKeys

    [Theory]
    [MemberData(nameof(AlphabetKeysData))]
    [MemberData(nameof(DigitKeysData))]
    public Task RegularKey(Key key) => RunKeyboardTestAsync(async tb =>
    {
        Assert.True(TryToAvaloniaKey(key, out var avaloniaKey, out _), "Should be regular ok key");

        var keyDownObservable = EventObservables.ToObservable<KeyEventArgs>(
            h => _window.KeyDown += h, h => _window.KeyDown -= h);
        var @event = await UITestHelpers.AttemptUIActionAsync(keyDownObservable, () =>
        {
            TestRobot.Get().KeyPress(key);
            return Task.CompletedTask;
        });

        Assert.True(@event.HasValue, "Keypress should make keydown event");
        Assert.Equal(avaloniaKey, @event.Value.Key);
    });

    [UsLayoutKeysFact]
    public Task SingleQuotationMark() => RunTextboxTestAsync("'", robot => robot.KeyPress(Key.QuotationMark));

    [UsLayoutKeysFact]
    public Task DoubleQuotationMarkWithShift() =>
        RunTextboxTestAsync("\"", robot => robot.CombineKeys(Key.Shift, Key.QuotationMark));

    [UsLayoutKeysFact]
    public Task Brackets() => RunTextboxTestAsync("[]", robot =>
    {
        robot.KeyPress(Key.OpenBracket);
        robot.KeyPress(Key.CloseBracket);
    });

    [UsLayoutKeysFact]
    public Task ForwardSlash() => RunTextboxTestAsync("/", robot => robot.KeyPress(Key.Slash));

    [UsLayoutKeysFact]
    public Task QuestionMark() => RunTextboxTestAsync("?", robot => robot.CombineKeys(Key.Shift, Key.Slash));

    // Holding Shift must apply exactly Shift: on Linux Key.Shift used to also press Super
    // (its flags value had the Mod4 bit set), and on macOS every key down was forced to
    // carry Command, so this arrived as Cmd+A. Neither changed the typed text under a
    // bare window manager, which is why the text-only tests above didn't catch it.
    [Fact]
    public Task ShiftCombinationAppliesOnlyShift() => RunKeyboardTestAsync(async tb =>
    {
        var keyDownA = EventObservables.ToObservable<KeyEventArgs>(
                h => _window.KeyDown += h, h => _window.KeyDown -= h)
            .Where(e => e.Key == AKey.A);
        var @event = await UITestHelpers.AttemptUIActionAsync(keyDownA, () =>
        {
            TestRobot.Get().CombineKeys(Key.Shift, Key.A);
            return Task.CompletedTask;
        });

        Assert.True(@event.HasValue, "Shift+A should make a keydown event for A");
        Assert.Equal(KeyModifiers.Shift, @event.Value.KeyModifiers);
    });

    // Characters that need Shift on the current layout (a US layout on the CI runners).
    [LayoutAwareTypingFact]
    public Task TypesCharactersThatNeedShift() =>
        RunTextboxTestAsync("A?\"!(", robot => robot.Type("A?\"!("));

    // Brazilian ABNT2 characters that sit on their own keys: the cedilla key, ~ and ^ on
    // AltGr (the plain ones are dead keys), / and ? on the extra ABNT2 key, " on Shift+'.
    [EvdevLayoutFact("br")]
    public Task TypesBrazilianLayoutCharacters() =>
        RunTextboxTestAsync("Laço: ç Ç ~^ /? \"'", robot => robot.Type("Laço: ç Ç ~^ /? \"'"));

    // ã is dead_tilde + a, é is dead_acute + e. The robot sends the right keys (a native
    // GTK4 window under GNOME receives exactly this text through uinput), but this
    // Avalonia test app drops the composed characters under XWayland, with or without
    // IBus, so it can't check them.
    [Fact(Skip = "The Avalonia test app drops dead-key compositions under XWayland; checked against a GTK4 window instead")]
    public Task ComposesDeadKeysOnBrazilianLayout() =>
        RunTextboxTestAsync("Ação, pé, você! ÃÉ", robot => robot.Type("Ação, pé, você! ÃÉ"));

    // Key is a physical position on the uinput/portal backends: the key where US has /
    // (Key.Slash) is ; on ABNT2.
    [EvdevLayoutFact("br")]
    public Task KeysArePhysicalPositions() => RunTextboxTestAsync(";", robot => robot.KeyPress(Key.Slash));

    // Todo: Test more testable sets of keycodes

    // Don't test all keycodes, a bunch are broken anyway and many have different
    // behaviour (eg. PrintScreen, NumLock, Modifiers etc.)
    [Theory(Skip = "Many keycodes are broken/behave differently - PrintScreen, NumLock, modifiers etc.")]
    [MemberData(nameof(AllKeysData))]
    public Task AllKeyCodes(Key key) => RunKeyboardTestAsync(async tb =>
    {
        if (!TryToAvaloniaKey(key, out var avaloniaKey, out _))
            return;

        var keyDownObservable = EventObservables.ToObservable<KeyEventArgs>(
            h => _window.KeyDown += h, h => _window.KeyDown -= h);
        var @event = await UITestHelpers.AttemptUIActionAsync(keyDownObservable, () =>
        {
            TestRobot.Get().KeyPress(key);
            return Task.CompletedTask;
        });

        Assert.True(@event.HasValue, "Keypress should make keydown event");
        Assert.Equal(avaloniaKey, @event.Value.Key);
    });
}
