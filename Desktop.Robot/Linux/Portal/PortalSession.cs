using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Runtime.InteropServices;
using Tmds.DBus.Protocol;

namespace Desktop.Robot.Linux.Portal
{
    // The xdg-desktop-portal RemoteDesktop handshake, over the session bus:
    //   Registry.Register(app id)       (tell the portal who we are; not sandboxed, so it can't tell otherwise)
    //   CreateSession                   -> a session object
    //   SelectDevices(keyboard|pointer, persist, restore token)
    //   Start                           -> the consent dialog (skipped with a valid restore token)
    //   ConnectToEIS                    -> a socket to the compositor's libei server
    // Every call except ConnectToEIS answers twice: the method returns a Request object
    // path at once, and the real result arrives later as that Request's Response signal.
    // The bus connection has to stay open for as long as the session is used: the
    // portal closes the session when its owner leaves the bus.
    internal sealed class PortalSession : IDisposable
    {
        private const string PortalBus = "org.freedesktop.portal.Desktop";
        private const string PortalPath = "/org/freedesktop/portal/desktop";
        private const string RemoteDesktop = "org.freedesktop.portal.RemoteDesktop";
        private const string Registry = "org.freedesktop.host.portal.Registry";

        private const uint DeviceKeyboard = 1;
        private const uint DevicePointer = 2;
        private const uint PersistUntilRevoked = 2;

        private readonly DBusConnection connection;
        private readonly string sessionHandle;
        private int disposed;

        private PortalSession(DBusConnection connection, string sessionHandle)
        {
            this.connection = connection;
            this.sessionHandle = sessionHandle;
        }

        internal static async Task<(PortalSession session, FdHandle eis)> StartAsync(PortalOptions options, CancellationToken cancel)
        {
            if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DBUS_SESSION_BUS_ADDRESS")) &&
                string.IsNullOrEmpty(Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR")))
                throw new InvalidOperationException("No D-Bus session bus (DBUS_SESSION_BUS_ADDRESS is unset); the portal backend needs a desktop session.");

            var connection = new DBusConnection(DBusAddress.Session);
            PortalSession session = null;
            try
            {
                await connection.ConnectAsync().ConfigureAwait(false);
                await RegisterAsync(connection, options.AppId).ConfigureAwait(false);
                await CheckVersionAsync(connection).ConfigureAwait(false);

                var created = await RequestAsync(connection, cancel, options.Timeout, token =>
                    Call(connection, "CreateSession", "a{sv}", (ref MessageWriter w) =>
                        WriteOptions(ref w, ("handle_token", token), ("session_handle_token", NewToken()))))
                    .ConfigureAwait(false);
                var handle = created.TryGetValue("session_handle", out var h) ? h.GetString() : null;
                if (string.IsNullOrEmpty(handle)) throw new InvalidOperationException("The portal's CreateSession returned no session handle.");
                session = new PortalSession(connection, handle);

                var restoreToken = ReadRestoreToken(options.RestoreTokenFile);
                await RequestAsync(connection, cancel, options.Timeout, token =>
                    Call(connection, "SelectDevices", "oa{sv}", (ref MessageWriter w) =>
                    {
                        w.WriteObjectPath(handle);
                        var selectOptions = new List<(string, object)>
                        {
                            ("handle_token", token),
                            ("types", DeviceKeyboard | DevicePointer),
                            ("persist_mode", PersistUntilRevoked),
                        };
                        if (restoreToken != null) selectOptions.Add(("restore_token", restoreToken));
                        WriteOptions(ref w, selectOptions.ToArray());
                    })).ConfigureAwait(false);

                var started = await RequestAsync(connection, cancel, options.Timeout, token =>
                    Call(connection, "Start", "osa{sv}", (ref MessageWriter w) =>
                    {
                        w.WriteObjectPath(handle);
                        w.WriteString(""); // parent window: none
                        WriteOptions(ref w, ("handle_token", token));
                    })).ConfigureAwait(false);

                if (started.TryGetValue("restore_token", out var newToken))
                    SaveRestoreToken(options.RestoreTokenFile, newToken.GetString());

                var eis = await connection.CallMethodAsync(
                    Call(connection, "ConnectToEIS", "oa{sv}", (ref MessageWriter w) =>
                    {
                        w.WriteObjectPath(handle);
                        WriteOptions(ref w);
                    }),
                    (Message m, object _) => m.GetBodyReader().ReadHandle<FdHandle>()).ConfigureAwait(false);
                if (eis == null || eis.IsInvalid) throw new InvalidOperationException("The portal's ConnectToEIS returned no file descriptor.");
                return (session, eis);
            }
            catch (DBusErrorReplyException e)
            {
                Cleanup();
                throw new InvalidOperationException($"The RemoteDesktop portal refused the request: {e.ErrorName}: {e.Message}", e);
            }
            catch
            {
                Cleanup();
                throw;
            }

            void Cleanup()
            {
                if (session != null) session.Dispose();
                else connection.Dispose();
            }
        }

        // Not sandboxed (no Flatpak/Snap), the portal identifies us from systemd's unit
        // name or not at all. Registry tells it our app id; it must be the first portal
        // call on this connection. It's best-effort: older portals (before 1.19) don't
        // have it, and it fails unless an <appId>.desktop file is installed ("App info not
        // found"). Unregistered, the session still works, as an app without an id.
        private static async Task RegisterAsync(DBusConnection connection, string appId)
        {
            try
            {
                var message = Build(connection, PortalPath, Registry, "Register", "sa{sv}", (ref MessageWriter w) =>
                {
                    w.WriteString(appId);
                    WriteOptions(ref w);
                });
                await connection.CallMethodAsync(message).ConfigureAwait(false);
            }
            catch (DBusErrorReplyException)
            {
            }
        }

        // ConnectToEIS arrived in version 2 of the RemoteDesktop interface.
        private static async Task CheckVersionAsync(DBusConnection connection)
        {
            var message = Build(connection, PortalPath, "org.freedesktop.DBus.Properties", "Get", "ss", (ref MessageWriter w) =>
            {
                w.WriteString(RemoteDesktop);
                w.WriteString("version");
            });
            uint version;
            try
            {
                version = await connection.CallMethodAsync(message,
                    (Message m, object _) => m.GetBodyReader().ReadVariantValue().GetUInt32()).ConfigureAwait(false);
            }
            catch (DBusErrorReplyException e)
            {
                throw new InvalidOperationException(
                    "This desktop has no RemoteDesktop portal (" + e.ErrorName + "). It needs xdg-desktop-portal with a backend that implements it, such as GNOME's or KDE's.", e);
            }
            if (version < 2)
                throw new InvalidOperationException(
                    $"The RemoteDesktop portal here is version {version}; the portal backend needs version 2 (ConnectToEIS, xdg-desktop-portal 1.18 or later).");
        }

        private delegate void BodyWriter(ref MessageWriter writer);

        private static MessageBuffer Call(DBusConnection connection, string member, string signature, BodyWriter body) =>
            Build(connection, PortalPath, RemoteDesktop, member, signature, body);

        private static MessageBuffer Build(DBusConnection connection, string path, string @interface, string member, string signature, BodyWriter body)
        {
            var writer = connection.GetMessageWriter();
            try
            {
                writer.WriteMethodCallHeader(PortalBus, path, @interface, member, signature, MessageFlags.None);
                body?.Invoke(ref writer);
                return writer.CreateMessage();
            }
            finally
            {
                writer.Dispose();
            }
        }

        private static void WriteOptions(ref MessageWriter w, params (string key, object value)[] options)
        {
            var dict = w.WriteDictionaryStart();
            foreach (var (key, value) in options)
            {
                w.WriteDictionaryEntryStart();
                w.WriteString(key);
                switch (value)
                {
                    case string s: w.WriteVariantString(s); break;
                    case uint u: w.WriteVariantUInt32(u); break;
                    case bool b: w.WriteVariantBool(b); break;
                    default: throw new ArgumentException("Unsupported option type " + value.GetType());
                }
            }
            w.WriteDictionaryEnd(dict);
        }

        // Makes a portal call that answers through a Request object. Subscribes to the
        // Request's Response signal before calling, since the predicted path is known up
        // front (and a fast portal could answer before the method returns).
        private static async Task<Dictionary<string, VariantValue>> RequestAsync(
            DBusConnection connection, CancellationToken cancel, TimeSpan timeout, Func<string, MessageBuffer> call)
        {
            var token = NewToken();
            var sender = connection.UniqueName.TrimStart(':').Replace('.', '_');
            var requestPath = $"/org/freedesktop/portal/desktop/request/{sender}/{token}";
            var response = new TaskCompletionSource<(uint code, Dictionary<string, VariantValue> results)>(TaskCreationOptions.RunContinuationsAsynchronously);

            var rule = new MatchRule
            {
                Type = MessageType.Signal,
                Interface = "org.freedesktop.portal.Request",
                Member = "Response",
                Path = requestPath,
            };
            using (await connection.AddMatchAsync(rule,
                       (Message m, object _) =>
                       {
                           var reader = m.GetBodyReader();
                           var code = reader.ReadUInt32();
                           var results = reader.ReadDictionaryOfStringToVariantValue();
                           return (code, results);
                       },
                       notification =>
                       {
                           if (notification.HasValue) response.TrySetResult(notification.Value);
                           else if (notification.IsCompletion)
                               response.TrySetException(new InvalidOperationException("The D-Bus connection closed while waiting for the portal.", notification.CompletionReason));
                       },
                       emitOnCapturedContext: false).ConfigureAwait(false))
            {
                await connection.CallMethodAsync(call(token)).ConfigureAwait(false);

                using (var timeoutSource = CancellationTokenSource.CreateLinkedTokenSource(cancel))
                {
                    timeoutSource.CancelAfter(timeout);
                    using (timeoutSource.Token.Register(() => response.TrySetCanceled()))
                    {
                        (uint code, Dictionary<string, VariantValue> results) result;
                        try
                        {
                            result = await response.Task.ConfigureAwait(false);
                        }
                        catch (TaskCanceledException) when (!cancel.IsCancellationRequested)
                        {
                            throw new TimeoutException("Timed out waiting for the RemoteDesktop portal (is the permission dialog still open?).");
                        }
                        switch (result.code)
                        {
                            case 0: return result.results;
                            case 1: throw new UnauthorizedAccessException("The user declined the remote desktop permission request.");
                            default: throw new InvalidOperationException("The RemoteDesktop portal request failed.");
                        }
                    }
                }
            }
        }

        [DllImport("libc", SetLastError = true)] private static extern int chmod(string path, uint mode);

        private static string NewToken() => "desktop_robot_" + Guid.NewGuid().ToString("N");

        private static string ReadRestoreToken(string file)
        {
            if (string.IsNullOrEmpty(file)) return null;
            try
            {
                var token = File.ReadAllText(file).Trim();
                return token.Length == 0 ? null : token;
            }
            catch (IOException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
        }

        // The token is single-use: every Start hands out a fresh one, so always overwrite it.
        private static void SaveRestoreToken(string file, string token)
        {
            if (string.IsNullOrEmpty(file) || string.IsNullOrEmpty(token)) return;
            try
            {
                // The token lets later sessions skip the consent dialog: keep it private
                // (create it 0600 before writing, so it's never readable by others).
                Directory.CreateDirectory(Path.GetDirectoryName(file));
                using (File.Create(file)) { }
                chmod(file, 0x180); // 0600
                File.WriteAllText(file, token);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        public void Dispose()
        {
            if (Interlocked.Exchange(ref disposed, 1) != 0) return;
            try
            {
                var message = Build(connection, sessionHandle, "org.freedesktop.portal.Session", "Close", null, null);
                connection.CallMethodAsync(message).Wait(TimeSpan.FromSeconds(2));
            }
            catch
            {
                // Closing the bus connection ends the session anyway.
            }
            connection.Dispose();
        }
    }

    // A file descriptor received over D-Bus. Tmds needs a SafeHandle with a public
    // parameterless constructor, which SafeFileHandle doesn't have on netstandard2.1.
    internal sealed class FdHandle : SafeHandle
    {
        public FdHandle() : base(new IntPtr(-1), ownsHandle: true) { }

        public override bool IsInvalid => handle == new IntPtr(-1);

        protected override bool ReleaseHandle() => close(handle.ToInt32()) == 0;

        [DllImport("libc")] private static extern int close(int fd);
    }
}
