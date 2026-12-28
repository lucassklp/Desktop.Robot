# Wayland support — research notes and architecture decision

Status: **implemented** (both backends, see [Implementation](#implementation-as-built)
at the end). Desktop.Robot's Linux backend used to speak only X11 (via the
XTest extension, see `Desktop.Robot/Source/x11/`), and `new Robot()` still does.
This doc captures the research behind extending that to Wayland, so the
reasoning doesn't have to be redone later, and what implementing it taught us.

## Why this matters

Wayland is now the default (often the *only* option) on GNOME and KDE, the
two dominant Linux desktop environments — see "Market coverage" below. The
current X11-only backend still technically works under a Wayland session,
but only via **XWayland**, a compatibility X server the compositor hosts for
legacy X11 apps. That has real, growing limitations (see next section).

## Background concepts (condensed)

- **Kernel / evdev**: real input hardware shows up to the kernel as
  `/dev/input/eventX` files carrying a live stream of `input_event` structs.
  Nothing above the kernel "owns" input — everyone reads from here (directly,
  or via `libinput`, a userspace library that normalizes raw evdev events).
- **X11**: a client-server display protocol (1987). One central **X server**
  owns the screen and input; any client can talk to it. The `XTest`
  extension lets a client inject synthetic global input — no permission
  model beyond "you're a client of this X server". This is what
  `Desktop.Robot`'s current Linux backend uses.
- **Wayland**: the modern replacement. There's no separate server — the
  **compositor** (GNOME's `Mutter`, KDE's `KWin`) *is* the display server.
  Security model is the opposite of X11's: each client only knows about its
  own window, by design. No global input injection, no arbitrary screen
  reads, unless explicitly brokered.
- **XWayland**: an X11-compatibility server the compositor runs for legacy
  X11-only apps. `Desktop.Robot`'s XTest calls land here, not in the "real"
  Wayland compositor.
- **Portals (`xdg-desktop-portal`)**: the sanctioned, cross-compositor way
  for an app to ask for something Wayland locked down (screenshots, remote
  input, file choosers). A D-Bus service brokers the request, typically
  showing a one-time consent dialog, then hands off to the compositor's own
  portal backend (`xdg-desktop-portal-gnome`, `xdg-desktop-portal-kde`).
- **`uinput`**: a kernel driver that lets a userspace process register a
  *fake* input device, indistinguishable from real hardware to everything
  above it (`libinput`, X11, Wayland). Operates one layer below both display
  protocols, so it doesn't care which one is running.

## Current limitations (X11 via XWayland, under a Wayland session)

1. **Visible cursor doesn't move.** XTest fake-motion only updates
   XWayland's internal pointer state; most compositors don't warp the real
   seat cursor in response. (This is what surfaced as
   `Desktop.Robot.TestApp.CSharp` tests passing while the on-screen cursor
   stayed put — the app is an XWayland client, so it *receives* the events
   correctly, but the rendered cursor sprite is compositor-owned.)
2. **Can't reach native-Wayland apps at all.** XTest only reaches XWayland
   clients. A GTK4/Qt6/Wayland-native Firefox etc. never sees these events —
   and that population is growing as apps drop XWayland fallback.
3. **Screen capture is likely broken.** `AbstractRobot.CreateScreenCapture`/
   `GetPixelColor` go through `System.Drawing.Common` → `libgdiplus` →
   Xlib `XGetImage` against the XWayland display, which only reflects
   XWayland-rendered content, not the compositor's real screen composition.
   This is exactly the gap the `Screenshot`/`ScreenCast` portals exist to
   fill.
4. **Coordinates can be wrong on modern setups.** Multi-monitor with mixed
   DPI/fractional scaling is handled very differently by Wayland (per-output)
   than X11 (one flat coordinate space); XWayland's translation is a known
   source of positioning bugs.

## Market coverage (why Wayland support is worth it)

No single authoritative survey exists; triangulated from a few sources
(2026):

- Debian popcon: GNOME ~54%, KDE ~30%, XFCE ~16% (of those three; skews
  toward a technical user base, but order of magnitude tracks elsewhere).
- KDE: ~95% of Plasma users already on Wayland; X11 support being dropped
  entirely in Plasma 6.8.
- GNOME 50 removed X11 entirely; Fedora 43 and Ubuntu 25.10 no longer even
  offer a GNOME X11 session.
- Estimate: **Portal-based support would cover roughly 70–85% of
  "mainstream" Linux desktop users** (GNOME + KDE, overwhelmingly Wayland
  now). Left out: XFCE/MATE/Cinnamon/LXQt (still mostly X11 or immature
  Wayland sessions) and wlroots-based tiling WMs (Sway/Hyprland — historically
  incomplete libei support in `xdg-desktop-portal-wlr`).
- `uinput`, being kernel-level, is not compositor-dependent — it covers
  everything the portal doesn't, including the above.

## The two implementation paths

### `uinput`

Create a fake device via `/dev/uinput` (`open` → `ioctl(UI_SET_EVBIT/...)` →
`ioctl(UI_DEV_SETUP)` → `ioctl(UI_DEV_CREATE)`), then `write()`
`struct input_event` records (ending each logical event with
`EV_SYN`/`SYN_REPORT`).

- Works identically under X11 and Wayland, any compositor — it's below both.
- All synchronous libc calls (`open`/`ioctl`/`write`) — **pure P/Invoke from
  C#, no new native `.so` module needed**, unlike the X11 backend.
- Mouse motion is naturally relative (`EV_REL`); for the library's
  absolute-coordinate `MouseMove(x, y)` API, create the virtual device as
  `EV_ABS` (like a tablet) with `ABS_X`/`ABS_Y` ranges matching screen
  resolution, rather than tracking/accumulating deltas.
- Permission model: `/dev/uinput` is a normal character device, root-owned
  0600 by default. Needs a udev rule (`KERNEL=="uinput", GROUP="input",
  MODE="0660"`) + the user in the `input` group (`usermod -aG input`,
  requires new login session to take effect). Most distros don't ship this
  rule by default — same setup burden as `ydotool`.
  - Note this is a *different* mechanism than reading your own mouse's
    events, which modern distros already grant automatically per-session via
    `systemd-logind` seat ACLs — that automatic grant does **not** extend to
    creating new fake devices via `/dev/uinput`, since that's a much more
    powerful capability.
  - No compositor mediation, no per-app scoping: once a process can open
    `/dev/uinput`, it can do anything, to anything, indistinguishable from
    real input. This is a deliberate bypass of Wayland's security model, not
    a sanctioned channel — worth being explicit about in docs for whoever
    consumes the library.
  - Alternative to spreading group membership to every consumer: a small
    privileged helper daemon (root-owned, holds the real `/dev/uinput` fd)
    exposing a narrower local socket — same shape as `ydotoold`.

### Portal (`RemoteDesktop` + `libei`)

D-Bus session negotiation with `org.freedesktop.portal.RemoteDesktop`
(`CreateSession` → `SelectDevices` → `Start`, which triggers the consent
dialog), then `libei` is the transport for the actual input events,
mediated by the compositor.

- Only reaches Wayland-native + XWayland surfaces uniformly, respects focus,
  and is the same family as the `Screenshot`/`ScreenCast` portals — so it's
  also the path to eventually fix `CreateScreenCapture`/`GetPixelColor`
  under Wayland, which `uinput` does not address.
- First use shows a system consent dialog. Session can request
  `persist_mode` to get a `restore_token` back; reusing that token on future
  sessions skips the dialog — **if** the app is recognized as the same app
  next time.
- **App identity problem**: non-sandboxed (non-Flatpak) app identification
  in `xdg-desktop-portal` is primarily via **systemd cgroup unit naming**
  (expects an `app-`-prefixed transient scope, normally only created when
  launched via a `.desktop` file). A `dotnet MyApp.dll` (or even a
  self-contained native exe) run from a terminal generally does **not** get
  this — it falls back to an empty/unidentified app ID, which is a
  concerning **shared bucket** across all similarly-unidentified apps
  (fixed to be scoped to that bucket only, still not per-app). This is not
  actually about DLL-vs-native-exe — it's about launch mechanism.
  - Fix: call the **`org.freedesktop.host.portal.Registry`** interface to
    self-register a stable, caller-chosen app ID as the very first portal
    interaction, before any other portal call — this overrides automatic
    detection entirely, independent of how the process was launched. This
    should be a required part of Desktop.Robot's Wayland-portal path, not
    optional — otherwise the persistent-permission story is unreliable.
    Implies the public API needs a way for the consumer to supply a stable
    app ID (reverse-DNS style, e.g. `com.example.myapp`).
- **Sync/async tension**: `IRobot` today is fully synchronous. Portal
  session setup is inherently async (D-Bus round-trip + waiting on a human
  to click the consent dialog, unbounded time on first run). Open design
  question, not yet resolved: block synchronously in the `Robot`
  constructor (simple, but the ctor can hang indefinitely on first run) vs.
  introduce the library's first async entry point (e.g. `Robot.CreateAsync`)
  for this path specifically.
- Needs a D-Bus client (e.g. `Tmds.DBus`) or native `libei`/`liboeffis`
  bindings — meaningfully more new infrastructure than `uinput`.

### Comparison

| | `uinput` | Portal + `libei` |
|---|---|---|
| Works under X11 *and* Wayland | Yes | Wayland only |
| Reaches native-Wayland apps | Yes | Yes |
| Fixes screen capture too | No | Yes (same portal family) |
| Setup burden | One-time OS config (udev + group), no dialog | No OS config; one-time consent dialog + needs Registry self-ID for persistence |
| Respects Wayland's security/focus model | No — deliberate bypass | Yes |
| New native infra needed | None (pure P/Invoke) | D-Bus client / libei bindings |
| Fits current fully-sync `IRobot` API | Yes | No — needs a design decision |

## Decision

Implement **both**, and let the library consumer choose — this is a library,
not an end-user automation product, so the security/setup trade-off isn't
Desktop.Robot's call to make unilaterally.

Sketch of how this should extend the existing platform-dispatch pattern
(see `CLAUDE.md` → Architecture → Platform dispatch pattern): today `Robot`
picks one of `Windows.Robot` / `Linux.Robot` / `OSX.Intel.Robot` /
`OSX.Arm.Robot`. This adds a second dispatch axis specific to Linux:

- `Linux.X11.Robot` — rename of today's `Linux.Robot`, unchanged behavior.
- `Linux.Uinput.Robot` — new.
- `Linux.Portal.Robot` — new.
- Mirror the split under `Clicks/Linux/X11|Uinput|Portal/`.

Unlike OS/arch detection (deterministic), Wayland-vs-not **cannot** safely
auto-pick between `Uinput` and `Portal` — one can silently fail (permission
not configured) and the other can silently pop a consent dialog the caller
didn't expect. Current thinking: keep `Robot()` (no args) working exactly as
today when the session actually is X11; require an explicit choice
(`new Robot(LinuxInputBackend.Uinput)` / `.Portal`) when the session is
Wayland, throwing a clear error otherwise rather than guessing.

## Implementation (as built)

```csharp
using var robot = new Robot(LinuxInputBackend.Uinput);                           // kernel virtual devices
using var robot = await Robot.CreateAsync(new PortalOptions("com.example.MyApp")); // portal + libei
var robot = new Robot();                                                          // X11, unchanged
```

Where the code is:

- `LinuxInputBackend.cs`: the public enum plus `UinputOptions` and `PortalOptions`.
- `Linux/Evdev/EvdevRobot.cs`: one `AbstractRobot` for both new backends,
  written against `IEvdevSink`, which sends key, button, absolute motion and
  wheel events.
- `Linux/Uinput/UinputSink.cs`: the uinput sink.
- `Linux/Portal/`: the portal sink. `PortalSession` does the D-Bus handshake
  through Tmds.DBus.Protocol, `EiSink` runs the libei event loop, and `Libei`
  holds the P/Invoke.
- `Clicks/Linux/Common.cs`: routes clicks to the sink when the robot has one
  (`MouseContext.Evdev`).

### Deviations from the sketch above

- **`new Robot()` stays X11 and doesn't throw under Wayland.** Throwing would
  break every existing consumer whose X11-through-XWayland setup works well
  enough today. The new backends are opt-in.
- **No `Linux.X11.Robot` rename and no `Clicks/Linux/<Backend>/` split.** The
  two new backends share one robot class over a small sink interface, and the
  existing click records dispatch on the context. There's less to keep in
  sync, and nothing public changed.

### Open questions, answered

- **Sync or async for the portal.** It's async:
  `Robot.CreateAsync(PortalOptions, CancellationToken)`. The constructor
  throws for `LinuxInputBackend.Portal` and points to `CreateAsync`. After
  creation the robot is synchronous like the others. `Robot` is `IDisposable`,
  and disposing it ends the portal session.
- **App id.** It's a required `PortalOptions(appId)` argument, passed to
  `org.freedesktop.host.portal.Registry.Register`. **Gotcha:** the portal
  only accepts the id if an `<appId>.desktop` file is installed. Without one
  it fails with `App info not found`. Registering is therefore best-effort:
  on failure the session still works as an app without an id, and approval
  persistence still works through the restore token (tested on GNOME 51).
  Ship a `.desktop` file if you want the dialog to show your app's name.
- **Restore token.** By default it's stored in a library-owned file,
  `$XDG_STATE_HOME/Desktop.Robot/<appId>.restore-token` (falling back to
  `~/.local/state`). It's created with mode 0600, because it grants input
  control without asking. `PortalOptions.RestoreTokenFile` overrides the
  location, and `null` asks every time. The token is single-use, so it's
  rewritten after every `Start`.
- **xdg-desktop-portal-wlr.** Not verified. GNOME is the only portal tested
  so far. The code checks for RemoteDesktop interface version 2 (which adds
  `ConnectToEIS`) and fails with a clear message otherwise.

### What the compositor gives us (GNOME 51 / mutter, libei 1.6)

- **Devices.** Three: a relative pointer (pointer, button, scroll), a
  keyboard, and an absolute pointer (absolute pointer, button, scroll).
  `EiSink` binds every capability the seat has and waits until a keyboard and
  a pointer are resumed. It prefers the absolute pointer and falls back to
  relative motion from the top-left corner.
- **No text capability.** libei 1.6 can type strings directly, but GNOME 51
  doesn't offer it, so characters go through the keymap. The keyboard device
  carries mutter's own XKB keymap, with every configured layout, and the
  character lookup uses it. The uinput backend never sees the compositor's
  keymap, so it compiles one from `UinputOptions.Keyboard*`, then
  `XKB_DEFAULT_*`, then `/etc/X11/xorg.conf.d/00-keyboard.conf`.
- **Coordinates.** They're in the compositor's logical desktop space, which
  is also XWayland's root window space at scale 1. The uinput absolute device
  spans the bounding box of all monitors: on a 1080×1920 + 2560×1440 setup
  that's XWayland's 3640×1920 root, so `XWaylandScreen.Size()` gives the
  right range by default. Fractional scaling and XWayland native scaling are
  not tested yet.

### Things that surprised us (and are handled)

- **Input methods need spacing.** Under GNOME every client feeds keys through
  IBus, which handles dead-key compositions asynchronously. At zero spacing
  the composed character is overtaken by the next keys: a GTK4 window
  received `"Ação,é p,ê vocÃ!"` for `"Ação, pé, você!"`. `EvdevRobot` waits
  12 ms after each character typed through the keymap (the xdotool default)
  and 40 ms after a composition. With that, the GTK4 check got the text right
  5 out of 5 times.
- **The Avalonia test app drops dead-key compositions** under XWayland, with
  or without IBus. The robot side is fine, since GTK gets them. That test is
  skipped, and the other ABNT2 characters are tested directly.
- **The first wheel event an XWayland client sees is lost.** It only sets the
  baseline of XI2's smooth-scroll valuator. `CanScrollVertical` scrolls once
  before measuring. Adding `REL_WHEEL_HI_RES` didn't change it, but the
  uinput device sends it anyway, as modern mice do.
- **Going fullscreen is asynchronous on a real desktop.** `AvaloniaFixture`
  waits for the window to cover its screen and stop moving before the first
  test.
- `/dev/uinput` was already writable for the logged-in user on the
  development machine, through Steam's udev rule
  (`60-steam-input.rules`, `TAG+="uaccess"`). Elsewhere it needs a rule like
  the one in the uinput section above.

### Testing it

```bash
./test.sh --backend uinput    # your real session: hands off mouse and keyboard
./test.sh --backend portal    # first run shows GNOME's remote-control dialog
```

`test.sh` reads the active layout from GNOME's input sources (or
`DESKTOP_ROBOT_TEST_LAYOUT`). On a non-US layout, the tests that press
punctuation `Key`s are skipped, because `Key` is a physical position there,
and the ABNT2 tests run instead. Results on GNOME 51, layout br:

| Backend | Passed | Skipped | Failed |
|---|---|---|---|
| uinput | 53 | 7 | 0 |
| portal | 53 | 7 | 0 |

Both backends were also checked typing into a native GTK4 Wayland window,
which is the case the X11 backend can't reach at all.

## Sources consulted

- [Who-T: libei integrations in the XDG RemoteDesktop and InputCapture portals](http://who-t.blogspot.com/2026/07/libei-integrations-in-xdg-remotedesktop.html)
- [Who-T: libei - opening the portal doors](http://who-t.blogspot.com/2022/12/libei-opening-portal-doors.html)
- [Remote Desktop - XDG Desktop Portal documentation](https://flatpak.github.io/xdg-desktop-portal/docs/doc-org.freedesktop.portal.RemoteDesktop.html)
- [Using Portals with unsandboxed apps – Ignacy Kuchciński's Blog](https://blogs.gnome.org/ignapk/2025/06/04/using-portals-with-unsandboxed-apps/)
- [KDE is going Wayland-only in the future - gHacks Tech News](https://www.ghacks.net/2025/11/28/kde-is-going-wayland-only-in-the-future/)
- [KDE Plasma sets date to dump X11 as Wayland push accelerates](https://www.theregister.com/2025/11/28/kde_6_8_wayland_only/)
- [Ubuntu 25.10 and Fedora 43 to drop X11 in GNOME editions](https://www.theregister.com/2025/06/12/ubuntu_2510_to_drop_x11/)
- `libei support` issue on `emersion/xdg-desktop-portal-wlr` (GitHub #323)
