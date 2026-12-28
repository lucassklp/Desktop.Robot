using System;
using System.Drawing;

namespace Desktop.Robot.Linux.Evdev
{
    // What a Wayland-era backend can do: physical key/button events and absolute pointer
    // motion, applied by the compositor. Implemented by uinput (kernel virtual devices)
    // and libei (the portal's input channel).
    internal interface IEvdevSink : IDisposable
    {
        void Key(ushort code, bool down);
        void Button(ushort code, bool down);
        void MoveAbsolute(int x, int y);

        // One wheel notch per unit; negative scrolls down, matching the sign the Robot
        // facade passes to every platform.
        void ScrollNotches(int notches);

        // Wayland has no way to ask where the cursor is, so this is the last position
        // this sink moved it to (shared by every Robot using the sink).
        Point LastPosition { get; }

        XkbKeymap Keymap { get; }

        // Layout-independent text, if the compositor supports it (libei's text
        // capability). Returns false when it doesn't, and the caller falls back to the keymap.
        bool TryTypeText(string text);
        bool TryTextKeysym(uint keysym, bool down);
    }
}
