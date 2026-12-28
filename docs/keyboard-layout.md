# Keyboard layouts and modifier keys: research notes and design

Status: **partly fixed, design proposed, decided for the Wayland backends.**
The modifier bugs listed below as *fixed* are fixed on the
`ci/multiplatform-tests` branch. On the new Linux `uinput` and portal backends
the design is implemented: `Key` is a physical position, and characters are
looked up in the active layout (see point 4 of the proposed design). On X11,
Windows and macOS, the layout-independent text typing and the change to what
`Key` means are still proposals. The open decision for those is at the end
("Decision needed").

## Why this matters

`Desktop.Robot` has two ways to send keyboard input:

- `KeyPress(Key)`, `KeyDown(Key)`, `KeyUp(Key)` and `CombineKeys(params Key[])`,
  driven by the `Key` enum and its per-platform `[Keycode]` table.
- `KeyPress(char)`, `KeyDown(char)`, `KeyUp(char)` and `Type(string)`, which
  pass characters to the native layer.

Neither works reliably once the keyboard layout isn't US QWERTY, and modifiers
were broken in different ways on every OS. Users who type in Portuguese (ABNT2),
French (AZERTY), German (QWERTZ) and so on hit this right away.

## Background concepts

- **Physical key and character are different things.** A key is a position on
  the keyboard ("top row, second from the left"). The character it produces
  depends on the layout: `q` on QWERTY, `a` on AZERTY. Browsers formalized this
  split in the W3C UI Events spec: `KeyboardEvent.code` is the position
  (`"KeyQ"`), `KeyboardEvent.key` is the produced character (`"a"`). That is the
  mental model this doc uses.
- **The layout** is the table from (key, active modifiers) to a character. It
  belongs to the OS or the user session, not the app, and it can change at any
  time (users switch layouts with a hotkey).
- **Levels.** Each key has several characters, picked by modifiers: level 1 is
  plain, level 2 is Shift, level 3 is AltGr (`ISO_Level3_Shift` on X11, Option
  on macOS, Ctrl+Alt on Windows). On ABNT2, `/` and `?` are on their own key,
  but laptops without that key also offer them as AltGr+Q and AltGr+W.
- **Dead keys** produce no character on their own. They combine with the next
  key: on ABNT2, `~` then `a` gives `ã`, and `~` then space gives a plain `~`.
  Typing a dead-key character "by its key" therefore needs two key presses, or
  it silently gets merged into the next character.
- **Platform vocabulary:**
  - X11: *keycode* is the physical key (evdev code + 8). *Keysym* is the symbol,
    for example `XK_a`, `XK_question` or `XK_dead_tilde`. The keymap is XKB.
  - Windows: *scancode* is physical. *Virtual key* (VK) is semi-logical: letters
    and digits follow the layout, while the `VK_OEM_*` punctuation keys mean
    different characters on different layouts.
  - macOS: *virtual keycode* (`kVK_*`) is physical, named after US positions
    (`kVK_ANSI_Q`). The layout lives in `UCKeyboardLayout`.

## What the library does today

### `Key` means something different on each OS

| Platform | What a `[Keycode]` value is | `KeyPress(Key.Q)` on AZERTY |
|---|---|---|
| Linux | an X keysym (character-like), resolved to a keycode with `XKeysymToKeycode` | `q` |
| Windows | a virtual key, sent with `keybd_event` | `q` |
| macOS | a physical `kVK_*` code | `a` |

If a keysym isn't on any key of the current layout, `XKeysymToKeycode` returns
0 and nothing is typed. That happens for `XK_asciitilde` on a layout that only
has `dead_tilde`. This is expected from the X11 API but not yet verified on a
real ABNT2 keymap.

On Linux the `ScanCode` field of `[Keycode]` is reused as a modifier bitmask
(`ShiftMask`, `Mod1Mask` and so on, passed as `flags` to `pressKeyCode`). It is
not a scancode.

### `char` methods

| Platform | Mechanism | Problems |
|---|---|---|
| Windows | `VkKeyScan(ch)`, then `keybd_event(vk)` | (fixed) the Shift state returned by `VkKeyScan` was dropped. Characters missing from the layout aren't typed. |
| Linux | `XStringToKeysym`, falling back to a table in `Source/x11/keycode.h`, then the keysym's keycode | Shift is added only for `char.IsUpper`, so `?`, `"`, `!` and `(` come out unshifted. The table maps `'\''` to `XK_quotedbl`, and `'"'` isn't in it. No AltGr. |
| macOS | `CGEventKeyboardSetUnicodeString` on keycode 0 | Layout-independent, which is good, but see the 1-byte problem below. Apps that read the keycode instead of the string see `a` (keycode 0). |

**1-byte characters (Linux, macOS):** the managed `char` (UTF-16) is passed to
native `char ch` (1 byte). Non-ASCII characters such as `ç`, `ã`, `é` and `€`
can't be represented, so they can't be typed. Windows now calls `VkKeyScanW`, so
the full UTF-16 unit reaches the OS there.

## Bugs found and their status

| # | Platform | Bug | Status |
|---|---|---|---|
| 1 | Linux | `Key.Shift` had `ScanCode = 0xffe1` and no keycode. That value went to native code as flags: `0xffe1` has both the `ShiftMask` and the `Mod4Mask` (Super) bits set, so "Shift" pressed **Shift + Super**. On GNOME, Super opens the Activities overview. | **Fixed:** now `Keycode = 0xffe1` (`XK_Shift_L`), no flags. |
| 2 | macOS | `sendCommandDown` called `CGEventSetFlags(kCGEventFlagMaskCommand)` on every key down. That replaced the real modifier state: `KeyPress(Key.A)` was Cmd+A and `CombineKeys(Shift, X)` was Cmd+X. | **Fixed in source**, binaries rebuilt by CI. Native code now tracks which modifiers this library holds and sets exactly those flags on each key event. **Not yet verified by tests**, because the macOS CI jobs can't start the Avalonia window (main-thread issue, see CLAUDE.md). |
| 3 | Linux | `KeyDown(Key)` sent a key *release*. | **Fixed**, found by CI. |
| 4 | Windows | `(byte)VkKeyScan(ch)` dropped the high byte, which holds the Shift, Ctrl and Alt the character needs. `'?'` came out as `/` and `'A'` as `a`. A result of -1 (not on the layout) pressed VK `0xFF`. | **Fixed:** the required modifiers are pressed around the key, and -1 sends nothing. |
| 5 | Linux | `char` path only adds Shift for uppercase letters, and the `keycode.h` table has the errors above. | Open, covered by the design below. |
| 6 | Linux, macOS | Non-ASCII characters can't be typed (1-byte `char`). | Open, covered by the design below. |
| 7 | All | Dead keys are not handled. | Open, covered by the design below. |
| 8 | Windows | The `ScanCode` values for Shift, Control and Alt (`0xAA`, `0x9D`, `0xB8`) are the *break* (release) codes of those keys, not the make codes (`0x2A`, `0x1D`, `0x38`). This seems harmless today because Windows mostly goes by the VK, but it is wrong and would matter with `KEYEVENTF_SCANCODE`. | Open. |

## How other libraries solve it (prior art)

All of the tools below converge on the same split: **typing text** and
**pressing keys** are separate operations with different guarantees.

**Typing text** means "make this character appear", whatever the layout:

- **Windows:** `SendInput` with `KEYEVENTF_UNICODE` sends a UTF-16 unit as a
  `VK_PACKET`, bypassing the layout entirely. AutoHotkey's `SendText`,
  InputSimulator and the Rust `enigo` crate use it. Caveat: programs that read
  raw scancodes (some games, remote-desktop clients) ignore `VK_PACKET`.
  Characters outside the BMP (emoji) are sent as two UTF-16 surrogate units.
- **macOS:** `CGEventKeyboardSetUnicodeString` (what this library already does),
  with real UTF-16 instead of 1 byte. For apps that need a real keycode,
  build a character-to-(keycode, modifiers) map for the current layout with
  `TISCopyCurrentKeyboardLayoutInputSource` + `UCKeyTranslate`, as `enigo` and
  `robotjs` do.
- **X11:** the technique `xdotool type` uses:
  1. Look the keysym up across every keycode, group and level of the current
     XKB keymap (`XkbKeycodeToKeysym`). If found, press the modifiers that level
     needs (Shift for level 2, `ISO_Level3_Shift` for AltGr) around the key.
  2. If no key produces it (`ç` on a US layout), temporarily bind the keysym to
     an unused keycode with `XChangeKeyboardMapping`, press it, then restore
     the mapping.
  3. Optionally release modifiers the *user* is physically holding while
     typing, and restore them afterwards (`xdotool --clearmodifiers`).
  Characters map to keysyms as Latin-1 directly, or `0x01000000 + codepoint`
  for everything else.

**Pressing keys** means "press this physical key". It's what you want for
shortcuts (Ctrl+C), games and anything position-based. Implementation: send
scancodes (`KEYEVENTF_SCANCODE`) on Windows, `kVK_*` codes on macOS (already
the case), and evdev keycodes on X11. Modifiers are real key events whose
state the OS tracks, not flags forced onto other keys.

## Proposed design

1. **Text (`Type(string)`, `KeyPress(char)`) becomes layout-independent:**
   Windows `KEYEVENTF_UNICODE`, macOS UTF-16 unicode string, X11 the
   `xdotool` lookup-then-remap technique.
   - Change the native signatures from `char` to a UTF-32 code point (`uint`).
   - `Type(string)` should iterate over runes (`string.EnumerateRunes()`)
     instead of `char`, so surrogate pairs aren't split. That API is on
     `net8.0` and `net10.0`; `netstandard2.1` needs a manual surrogate walk.
2. **`Key` becomes physical position on every OS**, like `KeyboardEvent.code`.
   - The `[Keycode]` table becomes scancodes on Windows, evdev keycodes on
     Linux and `kVK_*` on macOS (unchanged).
   - This is a **behavior change** on Linux and Windows. See "Decision needed".
3. **Modifiers:** keep real key events everywhere and track library-held
   modifier state natively where the OS doesn't (macOS, now done).
   - Add the missing members: `Super`/`Windows`, the right-hand variants and
     `AltGr`.
   - Optionally add a "clear user modifiers while typing" switch, like
     `xdotool`.
   - Stop reusing `ScanCode` as a flags field on Linux.
4. **Wayland (see [wayland-support.md](wayland-support.md)), implemented:**
   - `uinput` only carries physical evdev keycodes and never sees the
     compositor's layout. libei/portal hands the client the active keymap.
   - On both backends, `Key` is a physical evdev position named after the US
     layout (`Linux/Evdev/EvdevKeys.cs`). Members that have no key of their
     own (`Key.Colon`, `Key.Dollar`, ...) are typed as their character.
   - Characters go through `Linux/Evdev/XkbKeymap.cs`. It's xdotool's lookup
     minus the remapping: find a key and level in the keymap that produce the
     keysym, press the modifiers for that level (Shift, AltGr, ...), and fall
     back to dead key + space or dead key + base letter (`ã` = `dead_tilde`,
     `a`).
   - The keymap is the compositor's own on the portal backend. On uinput it's
     compiled from `UinputOptions`, then `XKB_DEFAULT_*`, then the
     `localectl` configuration. A character that no key produces throws
     `ArgumentException`.
   - libei's text capability would make this layout-free, but GNOME 51
     doesn't offer it. The code uses it when a compositor does.
   - Typing waits 12 ms after each character, and 40 ms after a dead-key
     composition, because IBus otherwise reorders compositions.

## Testing plan

Layouts are cheap to test on Linux CI: in the Xvfb session, run
`setxkbmap us`, `setxkbmap br -variant abnt2`, `setxkbmap fr` or `setxkbmap de`
before `dotnet test`. Add a `layout` dimension to the Linux jobs of
`.github/workflows/multiplatform-tests.yml`, pass the layout to the tests
through an environment variable, and assert on:

- **text:** `Type("ação? \"ok\" ~/ €")` produces exactly that string on every
  layout;
- **keys:** `KeyPress(Key.Q)` produces the character that physical key gives on
  that layout (`a` on AZERTY), once `Key` is physical;
- **modifiers:** the `KeyModifiers` Avalonia reports are exactly the ones
  pressed (`ShiftCombinationAppliesOnlyShift` already does this for Shift).

Windows layouts can be switched on the runner with PowerShell
(`Set-WinUserLanguageList`). macOS needs its CI desktop session working first.

Tests added so far:

- `ShiftCombinationAppliesOnlyShift` (all platforms) covers bugs 1 and 2.
- `TypesCharactersThatNeedShift` (Windows and the Linux uinput/portal
  backends; skipped on X11 and macOS until bug 5 is fixed) covers bug 4.
- `TypesBrazilianLayoutCharacters` and `KeysArePhysicalPositions` (uinput or
  portal backend, layout `br`).
- `ComposesDeadKeysOnBrazilianLayout` is skipped, because the Avalonia test app
  drops dead-key compositions. It was checked against a GTK4 window instead.
- On the uinput/portal backends with a non-US layout, the tests that expect US
  punctuation from `Key` values (`Brackets`, `ForwardSlash`, ...) are skipped,
  since that's the intended behavior there.

## Decision needed

**Should `Key` become physical position on all platforms?**

- Recommended: yes. It's the only definition that can be implemented the same
  way on every OS and on Wayland/`uinput`. It's what shortcuts, games and
  position-based automation need. Typing text moves to the layout-independent
  `Type`/`char` path.
- Cost: on Linux and Windows today, `KeyPress(Key.Q)` on AZERTY types `q`;
  afterwards it would type `a`, as macOS already does. That warrants a new
  version (2.0) and a release note. The alternative, `Key` as "character", can't
  be implemented for keys without a character (F1, arrows) and would
  reintroduce layout lookups into every key press.
