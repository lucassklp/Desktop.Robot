using System;
using System.Runtime.InteropServices;

namespace Desktop.Robot.Linux
{
    // The X11 backend ships one native library per CPU architecture (x11.os for x86-64,
    // x11_arm64.os for arm64). DllImport needs a compile-time-constant library name, and
    // NativeLibrary (which could redirect it at runtime) isn't available on netstandard2.1,
    // so each binary gets its own extern class and this facade picks one per process.
    internal static class Native
    {
        private static readonly bool IsArm64 = RuntimeInformation.ProcessArchitecture == Architecture.Arm64;

        internal static void MoveMouse(int x, int y)
        {
            if (IsArm64) Arm64.moveMouse(x, y); else X64.moveMouse(x, y);
        }

        internal static void Click(bool down, int button)
        {
            if (IsArm64) Arm64.click(down, button); else X64.click(down, button);
        }

        internal static IntPtr GetMousePosition()
        {
            return IsArm64 ? Arm64.getMousePosition() : X64.getMousePosition();
        }

        internal static void PressKey(char c, bool down, int flags)
        {
            if (IsArm64) Arm64.pressKey(c, down, flags); else X64.pressKey(c, down, flags);
        }

        // The native side takes a KeySym (unsigned long, 64-bit on both supported
        // architectures), so pass a pointer-sized value rather than a 32-bit int whose
        // upper register bits the callee would otherwise read as garbage.
        internal static void PressKeyCode(int code, bool down, int flags)
        {
            var keysym = (UIntPtr)(uint)code;
            if (IsArm64) Arm64.pressKeyCode(keysym, down, flags); else X64.pressKeyCode(keysym, down, flags);
        }

        private static class X64
        {
            private const string Lib = "./x11.os";

            [DllImport(Lib)] internal static extern void moveMouse(int x, int y);
            [DllImport(Lib)] internal static extern void click(bool down, int button);
            [DllImport(Lib)] internal static extern IntPtr getMousePosition();
            [DllImport(Lib)] internal static extern void pressKey(char c, bool down, int flags);
            [DllImport(Lib)] internal static extern void pressKeyCode(UIntPtr code, bool down, int flags);
        }

        private static class Arm64
        {
            private const string Lib = "./x11_arm64.os";

            [DllImport(Lib)] internal static extern void moveMouse(int x, int y);
            [DllImport(Lib)] internal static extern void click(bool down, int button);
            [DllImport(Lib)] internal static extern IntPtr getMousePosition();
            [DllImport(Lib)] internal static extern void pressKey(char c, bool down, int flags);
            [DllImport(Lib)] internal static extern void pressKeyCode(UIntPtr code, bool down, int flags);
        }
    }
}
