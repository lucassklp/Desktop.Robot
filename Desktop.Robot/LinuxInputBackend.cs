using System;
using System.Drawing;
using System.IO;

namespace Desktop.Robot
{
    /// <summary>
    /// How a <see cref="Robot"/> sends input on Linux. <c>new Robot()</c> keeps using
    /// <see cref="X11"/>. Under Wayland that only reaches XWayland apps; pick one of the
    /// other two to reach every app. See docs/wayland-support.md for the trade-offs.
    /// </summary>
    public enum LinuxInputBackend
    {
        /// <summary>XTest on the X server (or XWayland). The default.</summary>
        X11,

        /// <summary>
        /// Virtual devices created through the kernel's /dev/uinput. Works under any
        /// session and compositor, needs write access to /dev/uinput, and bypasses
        /// Wayland's security model. <see cref="Key"/> values are physical key positions.
        /// </summary>
        Uinput,

        /// <summary>
        /// The xdg-desktop-portal RemoteDesktop portal, with libei carrying the events.
        /// Wayland only; the user approves it in a system dialog the first time. Create
        /// it with <see cref="Robot.CreateAsync(PortalOptions, System.Threading.CancellationToken)"/>.
        /// <see cref="Key"/> values are physical key positions.
        /// </summary>
        Portal,
    }

    /// <summary>Settings for <see cref="LinuxInputBackend.Uinput"/>.</summary>
    public sealed class UinputOptions
    {
        /// <summary>
        /// Size of the whole desktop in logical pixels, which the virtual absolute pointer
        /// spans. Defaults to the size XWayland reports.
        /// </summary>
        public Size? ScreenSize { get; set; }

        /// <summary>
        /// XKB layout the compositor uses (for example "br" or "us"), needed to type
        /// characters, since uinput never sees the compositor's keymap. Defaults to
        /// XKB_DEFAULT_LAYOUT, then the system layout set with localectl. The first layout
        /// of a list is assumed to be the active one.
        /// </summary>
        public string KeyboardLayout { get; set; }

        /// <summary>XKB variant, for example "abnt2".</summary>
        public string KeyboardVariant { get; set; }

        /// <summary>XKB model, for example "pc105".</summary>
        public string KeyboardModel { get; set; }

        /// <summary>XKB options, for example "lv3:ralt_switch".</summary>
        public string KeyboardOptions { get; set; }
    }

    /// <summary>Settings for <see cref="LinuxInputBackend.Portal"/>.</summary>
    public sealed class PortalOptions
    {
        /// <param name="appId">
        /// A stable reverse-DNS id for the calling application, such as "com.example.MyApp".
        /// The portal remembers the user's approval per app id, so it must not change
        /// between runs.
        /// </param>
        public PortalOptions(string appId)
        {
            if (string.IsNullOrWhiteSpace(appId)) throw new ArgumentException("An app id is required", nameof(appId));
            AppId = appId;
            RestoreTokenFile = DefaultRestoreTokenFile(appId);
        }

        /// <summary>The app id registered with the portal.</summary>
        public string AppId { get; }

        /// <summary>
        /// Where to keep the token that lets later runs skip the consent dialog, or null to
        /// ask every time. Defaults to $XDG_STATE_HOME/Desktop.Robot/&lt;AppId&gt;.restore-token.
        /// </summary>
        public string RestoreTokenFile { get; set; }

        /// <summary>
        /// How long to wait for the user to answer the consent dialog and for the
        /// compositor to set up the devices. Defaults to two minutes.
        /// </summary>
        public TimeSpan Timeout { get; set; } = TimeSpan.FromMinutes(2);

        private static string DefaultRestoreTokenFile(string appId)
        {
            var state = Environment.GetEnvironmentVariable("XDG_STATE_HOME");
            if (string.IsNullOrEmpty(state))
                state = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "state");
            return Path.Combine(state, "Desktop.Robot", appId + ".restore-token");
        }
    }
}
