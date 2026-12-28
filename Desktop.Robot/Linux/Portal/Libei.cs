using System;
using System.Runtime.InteropServices;

namespace Desktop.Robot.Linux.Portal
{
    // P/Invoke surface of libei 1.x (libei.so.1), the client side of the "emulated
    // input" protocol: the portal hands us a socket to the compositor's EIS server and
    // libei speaks the protocol over it. Signatures from libei.h 1.6.
    internal static class Libei
    {
        private const string Lib = "libei.so.1";

        internal const int EI_DEVICE_CAP_POINTER = 1 << 0;
        internal const int EI_DEVICE_CAP_POINTER_ABSOLUTE = 1 << 1;
        internal const int EI_DEVICE_CAP_KEYBOARD = 1 << 2;
        internal const int EI_DEVICE_CAP_TOUCH = 1 << 3;
        internal const int EI_DEVICE_CAP_SCROLL = 1 << 4;
        internal const int EI_DEVICE_CAP_BUTTON = 1 << 5;
        internal const int EI_DEVICE_CAP_TEXT = 1 << 6; // since 1.6

        internal const int EI_KEYMAP_TYPE_XKB = 1;

        internal const int EI_EVENT_CONNECT = 1;
        internal const int EI_EVENT_DISCONNECT = 2;
        internal const int EI_EVENT_SEAT_ADDED = 3;
        internal const int EI_EVENT_SEAT_REMOVED = 4;
        internal const int EI_EVENT_DEVICE_ADDED = 5;
        internal const int EI_EVENT_DEVICE_REMOVED = 6;
        internal const int EI_EVENT_DEVICE_PAUSED = 7;
        internal const int EI_EVENT_DEVICE_RESUMED = 8;

        [DllImport(Lib)] internal static extern IntPtr ei_new_sender(IntPtr userData);
        [DllImport(Lib)] internal static extern IntPtr ei_unref(IntPtr ei);
        [DllImport(Lib)] internal static extern void ei_configure_name(IntPtr ei, byte[] utf8Name);
        [DllImport(Lib)] internal static extern int ei_setup_backend_fd(IntPtr ei, int fd);
        [DllImport(Lib)] internal static extern int ei_get_fd(IntPtr ei);
        [DllImport(Lib)] internal static extern void ei_dispatch(IntPtr ei);
        [DllImport(Lib)] internal static extern IntPtr ei_get_event(IntPtr ei);
        [DllImport(Lib)] internal static extern ulong ei_now(IntPtr ei);

        [DllImport(Lib)] internal static extern int ei_event_get_type(IntPtr ev);
        [DllImport(Lib)] internal static extern IntPtr ei_event_get_seat(IntPtr ev);
        [DllImport(Lib)] internal static extern IntPtr ei_event_get_device(IntPtr ev);
        [DllImport(Lib)] internal static extern IntPtr ei_event_unref(IntPtr ev);

        [DllImport(Lib)] [return: MarshalAs(UnmanagedType.U1)]
        internal static extern bool ei_seat_has_capability(IntPtr seat, int capability);

        // Variadic in C: capabilities terminated by a NULL sentinel. Every argument here is
        // integer-sized, which the x86-64 and arm64 Linux ABIs pass the same way for
        // variadic and fixed calls, so a fixed-arity declaration is safe. Pass the
        // capabilities first and zeros after them; the first zero ends the list.
        [DllImport(Lib)]
        internal static extern void ei_seat_bind_capabilities(IntPtr seat, nint c1, nint c2, nint c3, nint c4, nint c5, nint c6, nint sentinel);

        [DllImport(Lib)] internal static extern IntPtr ei_device_ref(IntPtr device);
        [DllImport(Lib)] internal static extern IntPtr ei_device_unref(IntPtr device);
        [DllImport(Lib)] internal static extern IntPtr ei_device_get_name(IntPtr device);
        [DllImport(Lib)] [return: MarshalAs(UnmanagedType.U1)]
        internal static extern bool ei_device_has_capability(IntPtr device, int capability);
        [DllImport(Lib)] internal static extern IntPtr ei_device_keyboard_get_keymap(IntPtr device);
        [DllImport(Lib)] internal static extern IntPtr ei_device_get_region(IntPtr device, UIntPtr index);
        [DllImport(Lib)] internal static extern uint ei_region_get_x(IntPtr region);
        [DllImport(Lib)] internal static extern uint ei_region_get_y(IntPtr region);
        [DllImport(Lib)] internal static extern uint ei_region_get_width(IntPtr region);
        [DllImport(Lib)] internal static extern uint ei_region_get_height(IntPtr region);

        [DllImport(Lib)] internal static extern int ei_keymap_get_type(IntPtr keymap);
        [DllImport(Lib)] internal static extern int ei_keymap_get_fd(IntPtr keymap);
        [DllImport(Lib)] internal static extern UIntPtr ei_keymap_get_size(IntPtr keymap);

        [DllImport(Lib)] internal static extern void ei_device_start_emulating(IntPtr device, uint sequence);
        [DllImport(Lib)] internal static extern void ei_device_stop_emulating(IntPtr device);
        [DllImport(Lib)] internal static extern void ei_device_frame(IntPtr device, ulong time);
        [DllImport(Lib)] internal static extern void ei_device_pointer_motion(IntPtr device, double x, double y);
        [DllImport(Lib)] internal static extern void ei_device_pointer_motion_absolute(IntPtr device, double x, double y);
        [DllImport(Lib)] internal static extern void ei_device_button_button(IntPtr device, uint button, [MarshalAs(UnmanagedType.U1)] bool isPress);
        [DllImport(Lib)] internal static extern void ei_device_scroll_discrete(IntPtr device, int x, int y);
        [DllImport(Lib)] internal static extern void ei_device_keyboard_key(IntPtr device, uint keycode, [MarshalAs(UnmanagedType.U1)] bool isPress);
        [DllImport(Lib)] internal static extern void ei_device_text_keysym(IntPtr device, uint keysym, [MarshalAs(UnmanagedType.U1)] bool isPress);
        [DllImport(Lib)] internal static extern void ei_device_text_utf8_with_length(IntPtr device, byte[] text, UIntPtr length);
    }

    internal static class LibC
    {
        internal const short POLLIN = 0x001;

        [StructLayout(LayoutKind.Sequential)]
        internal struct PollFd
        {
            public int Fd;
            public short Events;
            public short Revents;
        }

        [DllImport("libc", SetLastError = true)] internal static extern int poll(ref PollFd fds, nuint count, int timeoutMs);
        [DllImport("libc", SetLastError = true)] internal static extern nint pread(int fd, byte[] buffer, nuint count, long offset);
    }
}
