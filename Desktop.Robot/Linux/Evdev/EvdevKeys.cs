using System.Collections.Generic;

namespace Desktop.Robot.Linux.Evdev
{
    // Kernel input event codes (linux/input-event-codes.h), shared by the uinput and
    // portal/libei backends: both speak physical keys, and the compositor applies the
    // keyboard layout on top.
    internal static class EvdevCodes
    {
        internal const ushort EV_SYN = 0x00;
        internal const ushort EV_KEY = 0x01;
        internal const ushort EV_REL = 0x02;
        internal const ushort EV_ABS = 0x03;

        internal const ushort SYN_REPORT = 0;

        internal const ushort REL_HWHEEL = 0x06;
        internal const ushort REL_WHEEL = 0x08;
        internal const ushort REL_WHEEL_HI_RES = 0x0b;
        internal const ushort REL_HWHEEL_HI_RES = 0x0c;

        internal const ushort ABS_X = 0x00;
        internal const ushort ABS_Y = 0x01;

        internal const ushort BTN_LEFT = 0x110;
        internal const ushort BTN_RIGHT = 0x111;
        internal const ushort BTN_MIDDLE = 0x112;

        // XKB keycodes are evdev codes offset by 8 (an X11 legacy kept by xkbcommon).
        internal const int XkbKeycodeOffset = 8;
    }

    // On the Wayland backends Key means a physical key position (like the browser's
    // KeyboardEvent.code), named after where it sits on a US layout: Key.Q is the key
    // right of Tab whatever the layout prints on it. See docs/keyboard-layout.md.
    internal static class EvdevKeys
    {
        private static readonly Dictionary<Key, ushort> Physical = new Dictionary<Key, ushort>
        {
            [Key.Esc] = 1,
            [Key.One] = 2, [Key.Two] = 3, [Key.Three] = 4, [Key.Four] = 5, [Key.Five] = 6,
            [Key.Six] = 7, [Key.Seven] = 8, [Key.Eight] = 9, [Key.Nine] = 10, [Key.Zero] = 11,
            [Key.Minus] = 12,
            [Key.Equal] = 13,
            [Key.Backspace] = 14,
            [Key.Tab] = 15,
            [Key.Q] = 16, [Key.W] = 17, [Key.E] = 18, [Key.R] = 19, [Key.T] = 20,
            [Key.Y] = 21, [Key.U] = 22, [Key.I] = 23, [Key.O] = 24, [Key.P] = 25,
            [Key.OpenBracket] = 26,  // KEY_LEFTBRACE
            [Key.CloseBracket] = 27, // KEY_RIGHTBRACE
            [Key.Enter] = 28,
            [Key.Control] = 29,      // KEY_LEFTCTRL
            [Key.A] = 30, [Key.S] = 31, [Key.D] = 32, [Key.F] = 33, [Key.G] = 34,
            [Key.H] = 35, [Key.J] = 36, [Key.K] = 37, [Key.L] = 38,
            [Key.Semicolon] = 39,
            [Key.QuotationMark] = 40, // KEY_APOSTROPHE
            [Key.Shift] = 42,         // KEY_LEFTSHIFT
            [Key.Backslash] = 43,
            [Key.Z] = 44, [Key.X] = 45, [Key.C] = 46, [Key.V] = 47, [Key.B] = 48,
            [Key.N] = 49, [Key.M] = 50,
            [Key.Comma] = 51,
            [Key.Dot] = 52,
            [Key.Slash] = 53,
            [Key.Alt] = 56,           // KEY_LEFTALT
            [Key.Option] = 56,        // macOS name for the same key
            [Key.CapsLock] = 58,
            [Key.F1] = 59, [Key.F2] = 60, [Key.F3] = 61, [Key.F4] = 62, [Key.F5] = 63,
            [Key.F6] = 64, [Key.F7] = 65, [Key.F8] = 66, [Key.F9] = 67, [Key.F10] = 68,
            [Key.NumLock] = 69,
            [Key.ScrollLock] = 70,
            [Key.F11] = 87, [Key.F12] = 88,
            [Key.PrintScreen] = 99,   // KEY_SYSRQ
            [Key.Home] = 102,
            [Key.Up] = 103,
            [Key.PageUp] = 104,
            [Key.Left] = 105,
            [Key.Right] = 106,
            [Key.End] = 107,
            [Key.Down] = 108,
            [Key.PageDown] = 109,
            [Key.Insert] = 110,
            [Key.Delete] = 111,
            [Key.Pause] = 119,
            [Key.Command] = 125,      // KEY_LEFTMETA (Super / Windows / Command)
        };

        // These members name a character that only exists as a shifted symbol, not a
        // key of its own, so there is no position to press. They're typed as that
        // character through the active layout instead.
        private static readonly Dictionary<Key, char> CharacterOnly = new Dictionary<Key, char>
        {
            [Key.Colon] = ':',
            [Key.Dollar] = '$',
            [Key.Percent] = '%',
            [Key.LessThan] = '<',
            [Key.GreaterThan] = '>',
            [Key.OpenParenthesis] = '(',
            [Key.CloseParenthesis] = ')',
            [Key.OpenBrace] = '{',
            [Key.CloseBrace] = '}',
            [Key.Interrogation] = '?',
            [Key.Plus] = '+',
        };

        internal static bool TryGetCode(Key key, out ushort code) => Physical.TryGetValue(key, out code);

        internal static bool TryGetCharacter(Key key, out char character) => CharacterOnly.TryGetValue(key, out character);

        // The modifier keys the keymap resolver may need to press, by evdev code.
        internal const ushort LeftShift = 42;
        internal const ushort LeftCtrl = 29;
        internal const ushort LeftAlt = 56;
        internal const ushort LeftMeta = 125;
        internal const ushort Space = 57;
    }
}
