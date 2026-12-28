using System;
using System.ComponentModel;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Desktop.Robot.Linux.Evdev;

namespace Desktop.Robot.Linux.Uinput
{
    // Two virtual input devices created through /dev/uinput, indistinguishable from
    // real hardware to everything above the kernel (libinput, the compositor, X11):
    //  - a keyboard with every key code, and
    //  - an absolute pointer (like a VM's tablet device) with buttons and a wheel, so
    //    MouseMove(x, y) lands on exact coordinates without fighting pointer acceleration.
    // They're created once per process and shared by every uinput Robot: the compositor
    // needs a moment to pick up each new device, and the cursor position is per device.
    internal sealed class UinputDevices
    {
        private const int AbsMax = 65535;

        // How long to wait after creating the devices before sending events: udev and then
        // the compositor (via libinput) have to notice and open them, or the first events are lost.
        private const int DeviceSettleMs = 1000;

        private static readonly object CreateLock = new object();
        private static UinputDevices shared;

        private readonly int keyboardFd;
        private readonly int pointerFd;
        private readonly object writeLock = new object();

        internal Point LastPosition;

        private UinputDevices(int keyboardFd, int pointerFd)
        {
            this.keyboardFd = keyboardFd;
            this.pointerFd = pointerFd;
        }

        internal static UinputDevices Shared
        {
            get
            {
                lock (CreateLock)
                {
                    if (shared != null) return shared;
                    var keyboard = CreateKeyboard();
                    int pointer;
                    try { pointer = CreatePointer(); }
                    catch { Destroy(keyboard); throw; }
                    shared = new UinputDevices(keyboard, pointer);
                    AppDomain.CurrentDomain.ProcessExit += (_, __) => shared.DestroyAll();
                    Thread.Sleep(DeviceSettleMs);
                    return shared;
                }
            }
        }

        internal void Key(ushort code, bool down)
        {
            lock (writeLock)
            {
                Emit(keyboardFd, EvdevCodes.EV_KEY, code, down ? 1 : 0);
                Emit(keyboardFd, EvdevCodes.EV_SYN, EvdevCodes.SYN_REPORT, 0);
            }
        }

        internal void Button(ushort code, bool down)
        {
            lock (writeLock)
            {
                Emit(pointerFd, EvdevCodes.EV_KEY, code, down ? 1 : 0);
                Emit(pointerFd, EvdevCodes.EV_SYN, EvdevCodes.SYN_REPORT, 0);
            }
        }

        internal void MoveAbsolute(int x, int y, Size screen)
        {
            lock (writeLock)
            {
                Emit(pointerFd, EvdevCodes.EV_ABS, EvdevCodes.ABS_X, ToAbs(x, screen.Width));
                Emit(pointerFd, EvdevCodes.EV_ABS, EvdevCodes.ABS_Y, ToAbs(y, screen.Height));
                Emit(pointerFd, EvdevCodes.EV_SYN, EvdevCodes.SYN_REPORT, 0);
                LastPosition = new Point(x, y);
            }
        }

        internal void ScrollNotches(int notches)
        {
            lock (writeLock)
            {
                // REL_WHEEL is positive away from the user (scroll up). Send the
                // high-resolution value too (120 per notch), as modern mice do: libinput
                // treats a wheel without it as a legacy one and filters its events.
                Emit(pointerFd, EvdevCodes.EV_REL, EvdevCodes.REL_WHEEL, notches);
                Emit(pointerFd, EvdevCodes.EV_REL, EvdevCodes.REL_WHEEL_HI_RES, notches * 120);
                Emit(pointerFd, EvdevCodes.EV_SYN, EvdevCodes.SYN_REPORT, 0);
            }
        }

        // libinput scales an absolute axis as (value - min) * size / (max - min + 1); aim
        // for the middle of the target pixel so rounding can't land on its neighbour.
        private static int ToAbs(int pixel, int size)
        {
            var value = (int)((pixel + 0.5) * (AbsMax + 1) / size);
            return Math.Max(0, Math.Min(AbsMax, value));
        }

        private static int CreateKeyboard()
        {
            var fd = OpenUinput();
            try
            {
                Ioctl(fd, UI_SET_EVBIT, EvdevCodes.EV_KEY);
                Ioctl(fd, UI_SET_EVBIT, EvdevCodes.EV_SYN);
                for (var code = 1; code < 0x100; code++) Ioctl(fd, UI_SET_KEYBIT, code);
                Setup(fd, "Desktop.Robot virtual keyboard", product: 0x0001);
                return fd;
            }
            catch
            {
                close(fd);
                throw;
            }
        }

        private static int CreatePointer()
        {
            var fd = OpenUinput();
            try
            {
                Ioctl(fd, UI_SET_EVBIT, EvdevCodes.EV_KEY);
                Ioctl(fd, UI_SET_EVBIT, EvdevCodes.EV_REL);
                Ioctl(fd, UI_SET_EVBIT, EvdevCodes.EV_ABS);
                Ioctl(fd, UI_SET_EVBIT, EvdevCodes.EV_SYN);
                // BTN_LEFT..BTN_TASK. Absolute axes + mouse buttons and no touch/pen button
                // is how udev and libinput recognise an absolute mouse (VM tablets look like this).
                for (var code = 0x110; code <= 0x117; code++) Ioctl(fd, UI_SET_KEYBIT, code);
                Ioctl(fd, UI_SET_RELBIT, EvdevCodes.REL_WHEEL);
                Ioctl(fd, UI_SET_RELBIT, EvdevCodes.REL_HWHEEL);
                Ioctl(fd, UI_SET_RELBIT, EvdevCodes.REL_WHEEL_HI_RES);
                Ioctl(fd, UI_SET_RELBIT, EvdevCodes.REL_HWHEEL_HI_RES);
                AbsSetup(fd, EvdevCodes.ABS_X);
                AbsSetup(fd, EvdevCodes.ABS_Y);
                Setup(fd, "Desktop.Robot virtual pointer", product: 0x0002);
                return fd;
            }
            catch
            {
                close(fd);
                throw;
            }
        }

        private static int OpenUinput()
        {
            var fd = open("/dev/uinput", O_WRONLY | O_NONBLOCK);
            if (fd >= 0) return fd;
            var errno = Marshal.GetLastWin32Error();
            throw new InvalidOperationException(
                "Can't open /dev/uinput (" + new Win32Exception(errno).Message + "). The uinput backend needs write access to it: " +
                "add a udev rule such as KERNEL==\"uinput\", SUBSYSTEM==\"misc\", TAG+=\"uaccess\" (access for the logged-in user) " +
                "or GROUP=\"input\", MODE=\"0660\" plus membership of that group, and make sure the uinput kernel module is loaded. " +
                "See docs/wayland-support.md.");
        }

        private static void Setup(int fd, string name, ushort product)
        {
            var setup = new UinputSetup
            {
                BusType = 0x06, // BUS_VIRTUAL
                Vendor = 0x1d6b,
                Product = product,
                Version = 1,
                Name = new byte[80],
            };
            var bytes = Encoding.ASCII.GetBytes(name);
            Array.Copy(bytes, setup.Name, Math.Min(bytes.Length, 79));
            Check(ioctl(fd, UI_DEV_SETUP, ref setup), "UI_DEV_SETUP");
            Check(ioctl(fd, UI_DEV_CREATE, 0), "UI_DEV_CREATE");
        }

        private static void AbsSetup(int fd, ushort code)
        {
            var setup = new UinputAbsSetup { Code = code, Minimum = 0, Maximum = AbsMax };
            Check(ioctl(fd, UI_ABS_SETUP, ref setup), "UI_ABS_SETUP");
        }

        private static void Ioctl(int fd, nuint request, int value) => Check(ioctl(fd, request, value), "ioctl");

        private static void Check(int result, string what)
        {
            if (result < 0) throw new Win32Exception(Marshal.GetLastWin32Error(), what + " failed on /dev/uinput");
        }

        private static void Emit(int fd, ushort type, ushort code, int value)
        {
            var ev = new InputEvent { Type = type, Code = code, Value = value };
            if (write(fd, ref ev, (nuint)Marshal.SizeOf<InputEvent>()) < 0)
                throw new Win32Exception(Marshal.GetLastWin32Error(), "write to /dev/uinput failed");
        }

        private void DestroyAll()
        {
            Destroy(keyboardFd);
            Destroy(pointerFd);
        }

        private static void Destroy(int fd)
        {
            ioctl(fd, UI_DEV_DESTROY, 0);
            close(fd);
        }

        // _IO/_IOW('U', nr[, size]) with the asm-generic encoding used by x86-64 and arm64.
        private const nuint UI_DEV_CREATE = 0x5501;
        private const nuint UI_DEV_DESTROY = 0x5502;
        private const nuint UI_DEV_SETUP = 0x405c5503;   // _IOW('U', 3, struct uinput_setup) (92 bytes)
        private const nuint UI_ABS_SETUP = 0x401c5504;   // _IOW('U', 4, struct uinput_abs_setup) (28 bytes)
        private const nuint UI_SET_EVBIT = 0x40045564;
        private const nuint UI_SET_KEYBIT = 0x40045565;
        private const nuint UI_SET_RELBIT = 0x40045566;

        private const int O_WRONLY = 1;
        private const int O_NONBLOCK = 0x800;

        [StructLayout(LayoutKind.Sequential)]
        private struct InputEvent
        {
            public long Seconds;      // struct timeval; the kernel stamps the real time
            public long Microseconds;
            public ushort Type;
            public ushort Code;
            public int Value;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct UinputSetup
        {
            public ushort BusType;
            public ushort Vendor;
            public ushort Product;
            public ushort Version;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 80)] public byte[] Name;
            public uint FfEffectsMax;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct UinputAbsSetup
        {
            public ushort Code;
            public int Value;
            public int Minimum;
            public int Maximum;
            public int Fuzz;
            public int Flat;
            public int Resolution;
        }

        [DllImport("libc", SetLastError = true)] private static extern int open(string path, int flags);
        [DllImport("libc", SetLastError = true)] private static extern int close(int fd);
        [DllImport("libc", SetLastError = true)] private static extern nint write(int fd, ref InputEvent ev, nuint count);
        [DllImport("libc", SetLastError = true)] private static extern int ioctl(int fd, nuint request, int value);
        [DllImport("libc", SetLastError = true)] private static extern int ioctl(int fd, nuint request, ref UinputSetup setup);
        [DllImport("libc", SetLastError = true)] private static extern int ioctl(int fd, nuint request, ref UinputAbsSetup setup);
    }

    internal sealed class UinputSink : IEvdevSink
    {
        private readonly UinputDevices devices;
        private readonly Size screen;

        internal UinputSink(UinputOptions options)
        {
            options = options ?? new UinputOptions();
            screen = options.ScreenSize ?? XWaylandScreen.Size();
            Keymap = XkbKeymap.FromNames(options.KeyboardLayout, options.KeyboardVariant, options.KeyboardModel, options.KeyboardOptions);
            devices = UinputDevices.Shared;
        }

        public XkbKeymap Keymap { get; }
        public Point LastPosition => devices.LastPosition;

        public void Key(ushort code, bool down) => devices.Key(code, down);
        public void Button(ushort code, bool down) => devices.Button(code, down);
        public void MoveAbsolute(int x, int y) => devices.MoveAbsolute(x, y, screen);
        public void ScrollNotches(int notches) => devices.ScrollNotches(notches);

        // uinput only carries key codes; the layout is applied by the compositor.
        public bool TryTypeText(string text) => false;
        public bool TryTextKeysym(uint keysym, bool down) => false;

        // The devices are shared for the whole process and destroyed at exit.
        public void Dispose() => Keymap.Dispose();
    }

    // The uinput pointer is absolute, so it has to know the size of the desktop it spans.
    // Wayland has no global way to ask; XWayland's root window is the compositor's
    // logical desktop, and GNOME and KDE start XWayland on demand.
    internal static class XWaylandScreen
    {
        internal static Size Size()
        {
            IntPtr display;
            try { display = XOpenDisplay(IntPtr.Zero); }
            catch (DllNotFoundException) { display = IntPtr.Zero; }
            if (display == IntPtr.Zero)
                throw new InvalidOperationException(
                    "Couldn't determine the screen size (no X display to ask). Pass UinputOptions.ScreenSize.");
            try
            {
                var screen = XDefaultScreen(display);
                return new Size(XDisplayWidth(display, screen), XDisplayHeight(display, screen));
            }
            finally
            {
                XCloseDisplay(display);
            }
        }

        private const string Lib = "libX11.so.6";
        [DllImport(Lib)] private static extern IntPtr XOpenDisplay(IntPtr name);
        [DllImport(Lib)] private static extern int XDefaultScreen(IntPtr display);
        [DllImport(Lib)] private static extern int XDisplayWidth(IntPtr display, int screen);
        [DllImport(Lib)] private static extern int XDisplayHeight(IntPtr display, int screen);
        [DllImport(Lib)] private static extern int XCloseDisplay(IntPtr display);
    }
}
