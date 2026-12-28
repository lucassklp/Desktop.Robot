using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Text;
using System.Threading;
using Desktop.Robot.Linux.Evdev;
using static Desktop.Robot.Linux.Portal.Libei;

namespace Desktop.Robot.Linux.Portal
{
    // An IEvdevSink over a libei sender context. The compositor (the EIS server) decides
    // which devices we get: it announces seats, we bind the capabilities we want, it adds
    // devices and resumes them, and only then may we emulate input on them.
    //
    // libei isn't thread-safe, so every call into it happens under `gate`: the event
    // thread dispatches incoming protocol messages, robot calls send events.
    internal sealed class EiSink : IEvdevSink
    {
        private const int AllPointerCaps = EI_DEVICE_CAP_POINTER | EI_DEVICE_CAP_POINTER_ABSOLUTE;

        private sealed class Device
        {
            internal IntPtr Handle;
            internal bool Resumed;
            internal bool Emulating;
            internal bool Has(int cap) => ei_device_has_capability(Handle, cap);
        }

        private readonly object gate = new object();
        private readonly IntPtr ei;
        private readonly int pollFd;
        private readonly List<Device> devices = new List<Device>();
        private readonly Thread eventThread;
        private readonly Action onDispose;
        private readonly ManualResetEventSlim changed = new ManualResetEventSlim(false);
        private volatile bool stopping;
        private volatile bool disconnected;
        private uint sequence;
        private XkbKeymap compositorKeymap;
        private XkbKeymap fallbackKeymap;
        private Point lastPosition;
        private bool positionKnown;

        internal EiSink(int eisFd, string clientName, Action onDispose)
        {
            this.onDispose = onDispose;
            ei = ei_new_sender(IntPtr.Zero);
            if (ei == IntPtr.Zero) throw new InvalidOperationException("ei_new_sender failed");
            ei_configure_name(ei, Encoding.UTF8.GetBytes(clientName + "\0"));
            var rc = ei_setup_backend_fd(ei, eisFd);
            if (rc != 0)
            {
                ei_unref(ei);
                throw new InvalidOperationException($"ei_setup_backend_fd failed ({rc})");
            }
            pollFd = ei_get_fd(ei);
            eventThread = new Thread(EventLoop) { IsBackground = true, Name = "Desktop.Robot libei" };
            eventThread.Start();
        }

        // Waits until the compositor has given us a keyboard and a pointer we may use. A
        // compositor may add devices one at a time, so once the essentials are there,
        // give it a moment to add the rest (an absolute pointer, text input) as well.
        internal void WaitUntilReady(TimeSpan timeout, CancellationToken cancel)
        {
            var deadline = DateTime.UtcNow + timeout;
            DateTime? essentialsAt = null;
            while (true)
            {
                cancel.ThrowIfCancellationRequested();
                if (disconnected) throw new InvalidOperationException("The compositor closed the input connection (libei disconnected).");
                bool essentials, complete;
                lock (gate)
                {
                    bool Resumed(int cap) => devices.Any(d => d.Resumed && d.Has(cap));
                    var keyboard = Resumed(EI_DEVICE_CAP_KEYBOARD);
                    var pointer = Resumed(EI_DEVICE_CAP_POINTER_ABSOLUTE) || Resumed(EI_DEVICE_CAP_POINTER);
                    essentials = keyboard && pointer && Resumed(EI_DEVICE_CAP_BUTTON);
                    complete = essentials && Resumed(EI_DEVICE_CAP_POINTER_ABSOLUTE) && Resumed(EI_DEVICE_CAP_SCROLL);
                }
                if (complete) return;
                var now = DateTime.UtcNow;
                if (essentials)
                {
                    essentialsAt = essentialsAt ?? now;
                    if (now - essentialsAt.Value > TimeSpan.FromSeconds(1)) return;
                }
                if (now > deadline)
                    throw new TimeoutException("The compositor didn't provide a keyboard and a pointer for input emulation in time. " + DescribeDevices());
                changed.Wait(TimeSpan.FromMilliseconds(100), cancel);
                changed.Reset();
            }
        }

        internal string DescribeDevices()
        {
            lock (gate)
            {
                if (devices.Count == 0) return "No devices were offered.";
                return "Devices offered: " + string.Join("; ", devices.Select(d =>
                {
                    var caps = new List<string>();
                    if (d.Has(EI_DEVICE_CAP_POINTER)) caps.Add("pointer");
                    if (d.Has(EI_DEVICE_CAP_POINTER_ABSOLUTE)) caps.Add("absolute pointer");
                    if (d.Has(EI_DEVICE_CAP_KEYBOARD)) caps.Add("keyboard");
                    if (d.Has(EI_DEVICE_CAP_BUTTON)) caps.Add("button");
                    if (d.Has(EI_DEVICE_CAP_SCROLL)) caps.Add("scroll");
                    if (d.Has(EI_DEVICE_CAP_TEXT)) caps.Add("text");
                    if (d.Has(EI_DEVICE_CAP_TOUCH)) caps.Add("touch");
                    var name = System.Runtime.InteropServices.Marshal.PtrToStringUTF8(ei_device_get_name(d.Handle)) ?? "?";
                    return $"{name} [{string.Join(", ", caps)}]{(d.Resumed ? "" : " (paused)")}";
                })) + ".";
            }
        }

        private void EventLoop()
        {
            var pfd = new LibC.PollFd { Fd = pollFd, Events = LibC.POLLIN };
            while (!stopping)
            {
                pfd.Revents = 0;
                var ready = LibC.poll(ref pfd, 1, 100);
                if (stopping) break;
                if (ready <= 0) continue;
                lock (gate)
                {
                    if (stopping) break;
                    ei_dispatch(ei);
                    IntPtr ev;
                    while ((ev = ei_get_event(ei)) != IntPtr.Zero)
                    {
                        try { Handle(ev); }
                        finally { ei_event_unref(ev); }
                    }
                }
                changed.Set();
                if (disconnected) break;
            }
        }

        private void Handle(IntPtr ev)
        {
            switch (ei_event_get_type(ev))
            {
                case EI_EVENT_SEAT_ADDED:
                {
                    var seat = ei_event_get_seat(ev);
                    var caps = new List<int>
                    {
                        EI_DEVICE_CAP_POINTER_ABSOLUTE, EI_DEVICE_CAP_POINTER, EI_DEVICE_CAP_BUTTON,
                        EI_DEVICE_CAP_SCROLL, EI_DEVICE_CAP_KEYBOARD,
                    };
                    if (ei_seat_has_capability(seat, EI_DEVICE_CAP_TEXT)) caps.Add(EI_DEVICE_CAP_TEXT);
                    caps = caps.Where(c => ei_seat_has_capability(seat, c)).ToList();
                    while (caps.Count < 6) caps.Add(0);
                    ei_seat_bind_capabilities(seat, caps[0], caps[1], caps[2], caps[3], caps[4], caps[5], 0);
                    break;
                }
                case EI_EVENT_DEVICE_ADDED:
                {
                    var device = new Device { Handle = ei_device_ref(ei_event_get_device(ev)) };
                    devices.Add(device);
                    if (device.Has(EI_DEVICE_CAP_KEYBOARD)) LoadKeymap(device.Handle);
                    break;
                }
                case EI_EVENT_DEVICE_RESUMED:
                {
                    var device = Find(ei_event_get_device(ev));
                    if (device == null) break;
                    device.Resumed = true;
                    ei_device_start_emulating(device.Handle, ++sequence);
                    device.Emulating = true;
                    break;
                }
                case EI_EVENT_DEVICE_PAUSED:
                {
                    var device = Find(ei_event_get_device(ev));
                    if (device != null) device.Resumed = device.Emulating = false;
                    break;
                }
                case EI_EVENT_DEVICE_REMOVED:
                {
                    var device = Find(ei_event_get_device(ev));
                    if (device == null) break;
                    devices.Remove(device);
                    ei_device_unref(device.Handle);
                    break;
                }
                case EI_EVENT_DISCONNECT:
                    disconnected = true;
                    break;
            }
        }

        private Device Find(IntPtr handle) => devices.FirstOrDefault(d => d.Handle == handle);

        // The keyboard device carries the compositor's own keymap (with every layout the
        // user configured), so character lookup matches what the compositor will do.
        private void LoadKeymap(IntPtr device)
        {
            var keymap = ei_device_keyboard_get_keymap(device);
            if (keymap == IntPtr.Zero || ei_keymap_get_type(keymap) != EI_KEYMAP_TYPE_XKB) return;
            var size = (long)ei_keymap_get_size(keymap);
            var fd = ei_keymap_get_fd(keymap);
            if (fd < 0 || size <= 0) return;
            var buffer = new byte[size];
            long read = 0;
            while (read < size)
            {
                var chunk = new byte[size - read];
                var n = (long)LibC.pread(fd, chunk, (nuint)chunk.Length, read);
                if (n <= 0) return;
                Array.Copy(chunk, 0, buffer, read, n);
                read += n;
            }
            try
            {
                var parsed = XkbKeymap.FromString(buffer);
                compositorKeymap?.Dispose();
                compositorKeymap = parsed;
            }
            catch (InvalidOperationException)
            {
                // Keep whatever we had; Keymap falls back to the system layout.
            }
        }

        public XkbKeymap Keymap
        {
            get
            {
                lock (gate)
                {
                    if (compositorKeymap != null) return compositorKeymap;
                    return fallbackKeymap ?? (fallbackKeymap = XkbKeymap.FromNames(null, null, null, null));
                }
            }
        }

        public Point LastPosition
        {
            get { lock (gate) return lastPosition; }
        }

        private IntPtr DeviceWith(int cap, string what)
        {
            var device = devices.FirstOrDefault(d => d.Emulating && d.Has(cap));
            if (device != null) return device.Handle;
            if (disconnected) throw new InvalidOperationException("The compositor closed the input connection (libei disconnected).");
            throw new InvalidOperationException($"The compositor isn't currently accepting {what} input. " + DescribeDevicesUnlocked());
        }

        private string DescribeDevicesUnlocked()
        {
            // Monitor.Enter is reentrant, so this is safe to call with `gate` held.
            return DescribeDevices();
        }

        private void Frame(IntPtr device) => ei_device_frame(device, ei_now(ei));

        public void Key(ushort code, bool down)
        {
            lock (gate)
            {
                var device = DeviceWith(EI_DEVICE_CAP_KEYBOARD, "keyboard");
                ei_device_keyboard_key(device, code, down);
                Frame(device);
            }
        }

        public void Button(ushort code, bool down)
        {
            lock (gate)
            {
                var device = DeviceWith(EI_DEVICE_CAP_BUTTON, "mouse button");
                ei_device_button_button(device, code, down);
                Frame(device);
            }
        }

        public void MoveAbsolute(int x, int y)
        {
            lock (gate)
            {
                var absolute = devices.FirstOrDefault(d => d.Emulating && d.Has(EI_DEVICE_CAP_POINTER_ABSOLUTE));
                if (absolute != null)
                {
                    // Absolute coordinates are in the compositor's logical desktop space,
                    // which the device's regions describe.
                    ei_device_pointer_motion_absolute(absolute.Handle, x, y);
                    Frame(absolute.Handle);
                }
                else
                {
                    // Relative-only compositor: there's no way to ask where the cursor is,
                    // so the first move pushes it into the top-left corner to get a known
                    // starting point.
                    var relative = DeviceWith(EI_DEVICE_CAP_POINTER, "pointer");
                    if (!positionKnown)
                    {
                        ei_device_pointer_motion(relative, -100000, -100000);
                        Frame(relative);
                        lastPosition = Point.Empty;
                    }
                    ei_device_pointer_motion(relative, x - lastPosition.X, y - lastPosition.Y);
                    Frame(relative);
                }
                lastPosition = new Point(x, y);
                positionKnown = true;
            }
        }

        public void ScrollNotches(int notches)
        {
            lock (gate)
            {
                var device = DeviceWith(EI_DEVICE_CAP_SCROLL, "scroll");
                // libei: 120 per wheel notch, positive y scrolls down; ours is negative = down.
                ei_device_scroll_discrete(device, 0, -notches * 120);
                Frame(device);
            }
        }

        public bool TryTypeText(string text)
        {
            lock (gate)
            {
                var device = devices.FirstOrDefault(d => d.Emulating && d.Has(EI_DEVICE_CAP_TEXT));
                if (device == null) return false;
                var bytes = Encoding.UTF8.GetBytes(text);
                ei_device_text_utf8_with_length(device.Handle, bytes, (UIntPtr)bytes.Length);
                Frame(device.Handle);
                return true;
            }
        }

        public bool TryTextKeysym(uint keysym, bool down)
        {
            lock (gate)
            {
                var device = devices.FirstOrDefault(d => d.Emulating && d.Has(EI_DEVICE_CAP_TEXT));
                if (device == null) return false;
                ei_device_text_keysym(device.Handle, keysym, down);
                Frame(device.Handle);
                return true;
            }
        }

        public void Dispose()
        {
            if (stopping) return;
            stopping = true;
            eventThread.Join(1000);
            lock (gate)
            {
                foreach (var device in devices)
                {
                    if (device.Emulating) ei_device_stop_emulating(device.Handle);
                    ei_device_unref(device.Handle);
                }
                devices.Clear();
                ei_unref(ei);
                compositorKeymap?.Dispose();
                fallbackKeymap?.Dispose();
            }
            changed.Dispose();
            onDispose?.Invoke();
        }
    }
}
