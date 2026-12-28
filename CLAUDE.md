# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## What this is

Desktop.Robot is a cross-platform .NET library (Windows/Linux/macOS) that simulates mouse and keyboard input programmatically, similar to `java.awt.Robot`. It exists because .NET has no built-in cross-platform input-simulation API — `System.Windows.Forms` only works on Windows. Published as the `Desktop.Robot` NuGet package.

## Projects (Desktop.Robot.sln)

- **Desktop.Robot/** — the library itself, multi-targeted (`netstandard2.1;net8.0;net10.0`).
- **Example/** — a manual smoke-test console app, references the library via `ProjectReference`. Not automated; run it by hand to sanity-check behavior.
- **Desktop.Robot.TestApp/** — the original *real* test suite, written in F# using Expecto + Avalonia 0.10.
- **Desktop.Robot.TestApp.CSharp/** — a C# port of the same test suite (xUnit + Avalonia 12, `net8.0`), added alongside the F# one rather than replacing it. See "Running tests" below — the two aren't identical in how they're invoked.
- **Tests/** (not in the .sln) — legacy manual scratch console app, pulls the library from NuGet (`PackageReference`, pinned to an old published version) rather than the local project. Treat it as unmaintained; prefer `Example/` for manual checks.

Both `Desktop.Robot.TestApp` and `Desktop.Robot.TestApp.CSharp` are listed in `Desktop.Robot.sln` (despite the F# one *not* needing the solution to be opened/run — `dotnet run --project Desktop.Robot.TestApp` works standalone).

## Build

```bash
dotnet build Desktop.Robot.sln --configuration Release
```

CI (`.github/workflows/build-and-test-develop.yml`) runs `dotnet restore` + `dotnet build` on every push. `.github/workflows/multiplatform-tests.yml` additionally rebuilds the native backend from source and runs the C# test suite on a matrix of linux x64/arm64 (under Xvfb + openbox), windows x64/arm64 and macOS arm64/x64; the Windows and macOS jobs are `experimental` (`continue-on-error`) until they pass — the macOS ones can't yet, because Avalonia on macOS needs the UI on the process main thread and `AvaloniaFixture` uses a dedicated thread. Each job uploads the `.os` it built as an artifact (`native-<platform>`), which is how `x11_arm64.os` is produced (no local arm64 toolchain needed). Note GitHub's `branches: '*'` doesn't match branch names containing `/`; the workflows use `'**'`. It sets up both the .NET 8 SDK (`Example`, `Desktop.Robot.TestApp`, and `Desktop.Robot.TestApp.CSharp` all target `net8.0`, required by current Avalonia) and .NET 10 SDK (needed to build `Desktop.Robot`'s `net10.0` target in its `netstandard2.1;net8.0;net10.0` multi-target). `build-test-publish.yml` builds, packs, and pushes to GitHub Packages + nuget.org on every tag push.

### Native components (Linux & macOS only)

Mouse/keyboard simulation on Linux (X11) and macOS is implemented in native code, not P/Invoke against a system DLL like Windows uses (`user32.dll`). Prebuilt shared libraries are committed at the repo root of `Desktop.Robot/`: `x11.os` (Linux x86-64), `x11_arm64.os` (Linux arm64), `osx.os`, `osx_arm.os`. On Linux, `Linux/Native.cs` holds one extern class per binary and picks by `RuntimeInformation.ProcessArchitecture` (DllImport needs a constant library name, and `NativeLibrary` isn't on netstandard2.1). They are loaded via relative-path `DllImport("./x11.os", ...)` etc., copied next to the managed DLL both in this repo (via `Desktop.Robot.targets`, linked in through `Desktop.Robot.csproj`) and in *consuming* projects (the `.targets` file is packed into the NuGet package under `build\`, which NuGet auto-imports into any consumer's build).

The Linux backend today only speaks X11 (via XTest) — under a Wayland session this still works, but only via XWayland, with real gaps (cursor doesn't visually move, can't reach Wayland-native apps, screen capture likely broken). Adding native Wayland support (`uinput` and/or the `RemoteDesktop` portal + `libei`) is researched and decided (implement both, consumer picks) but not yet implemented — see [docs/wayland-support.md](docs/wayland-support.md) before starting that work, it has the full reasoning, the app-identity gotcha with the portal, and the open design questions (sync-vs-async API, app-ID parameter).

If you change the native sources, rebuild the corresponding `.os` file and commit the binary:

```bash
./build.x11.sh   # Desktop.Robot/Source/x11/main.cpp + xdisplay.c -> Desktop.Robot/x11.os, or x11_arm64.os on an aarch64 host (needs libX11, libXtst)
./build.osx.sh   # Desktop.Robot/Source/osx/main.mm -> Desktop.Robot/osx.os (Intel)
                 # Desktop.Robot/Source/osx_arm/main.mm -> Desktop.Robot/osx_arm.os (Apple Silicon), separate Makefile
```

`System.Drawing.Common`'s `CreateScreenCapture` requires `libgdiplus` installed on Linux (`sudo apt install libgdiplus`).

## Running tests

There are two equivalent real test suites, `Desktop.Robot.TestApp` (F#/Expecto) and `Desktop.Robot.TestApp.CSharp` (C#/xUnit). Both drive `Robot()` to generate real OS-level mouse/keyboard input and check that a real Avalonia window observes it (`PointerPressed`, `KeyDown`, wheel deltas, etc.) — neither is a CI-runnable/headless `dotnet test` project in the usual sense, and **both require an interactive desktop session**; don't touch the mouse/keyboard while either runs.

```bash
dotnet run --project Desktop.Robot.TestApp              # F#/Expecto: click the "Click to start test" button; window turns green/red on pass/fail
dotnet test Desktop.Robot.TestApp.CSharp                 # C#/xUnit: an ICollectionFixture (AvaloniaFixture) boots a real window on a dedicated UI thread for the run
```

Both share the same test plumbing shape (timeouts, "do a robot action and wait for the resulting UI event" helpers): `UITestingUtils.fs` (`attemptUIAction`, `attemptUIActionList`) in the F# version, `Testing/UITestHelpers.cs` (`AttemptUIActionAsync`, `AttemptUIActionListAsync`) in the C# port. Mouse tests must run in a fixed order in both — later ones assume the mouse is already positioned over the test window from earlier ones (F#: Expecto's declared list order; C#: `[TestPriority]` + a custom `ITestCaseOrderer`, since xUnit doesn't guarantee method order by default). Both intentionally skip exhaustive keycode testing (many are broken/behave differently — PrintScreen, NumLock, modifiers): F#'s `ptestList "All KeyCodes"`, C#'s `[Theory(Skip = "...")] AllKeyCodes`.

The C# port targets Avalonia 12 rather than the F# app's Avalonia 0.10; Avalonia's routed events (`PointerPressed`, `Click`, ...) changed from `IObservable<T>` properties to plain CLR events between those versions, so `Testing/EventObservables.cs` bridges them back to `IObservable<T>` via `Observable.FromEventPattern` at each call site.

## Architecture

### Platform dispatch pattern

Every platform-specific behavior follows the same shape: a public-facing type does a runtime OS/arch check (`RuntimeInformation.IsOSPlatform` / `.ProcessArchitecture`) once and delegates to an internal platform implementation. This pattern repeats at two levels:

1. **`Robot`** ([Desktop.Robot/Robot.cs](Desktop.Robot/Robot.cs)) implements `IRobot` by wrapping one of `Windows.Robot`, `Linux.Robot`, `OSX.Intel.Robot`, or `OSX.Arm.Robot` — chosen in the constructor. All four inherit `AbstractRobot` ([Desktop.Robot/AbstractRobot.cs](Desktop.Robot/AbstractRobot.cs)), which implements the OS-agnostic parts of `IRobot` (`Click`/`MouseDown`/`MouseUp` orchestration via `IClick`, `AutoDelay` handling, `Delay`, `CreateScreenCapture`/`GetPixelColor` via `System.Drawing`) and leaves key/mouse-move/scroll primitives `abstract` for each platform to implement via P/Invoke.
2. **`Mouse` clicks** ([Desktop.Robot/Clicks/Clicks.cs](Desktop.Robot/Clicks/Clicks.cs)) does the same dispatch to produce an `IClick` (`Linux`/`OSX`/`OSX.ARM`/`Windows` `LeftClick`/`RightClick`/`MiddleClick` records) for `Mouse.LeftButton()`/`RightButton()`/`MiddleButton()`. `IClick.ExecuteClick` has a default-interface-method implementation (mouse down, sleep `Delay`, mouse up) built from the platform's `ExecuteMouseDown`/`ExecuteMouseUp`.

Adding a new platform means: adding a `Robot : AbstractRobot` under a new namespace, adding `LeftClick`/`RightClick`/`MiddleClick : IClick` under `Clicks/<Platform>/`, and wiring both into the `Robot()` constructor and `Mouse.*Button()` dispatch.

### Key codes

`Key` ([Desktop.Robot/Key.cs](Desktop.Robot/Key.cs)) is a single cross-platform enum where every member carries one or more `[Keycode(Platform = "...", Keycode = ..., ScanCode = ...)]` attributes (see [Desktop.Robot/KeycodeAttribute.cs](Desktop.Robot/KeycodeAttribute.cs)) — one attribute per OS. `Key.GetKeycode()` reflects over the enum member's attributes and picks the one matching the current `RuntimeInformation.IsOSPlatform`. When adding a new `Key`, add a `[Keycode]` per supported platform; a platform-specific `Robot` will throw at runtime (`.First()` with no match) if you use a key that has no attribute for the current OS. Char-based key methods (`KeyPress(char)` etc.) bypass this table and go straight to the native layer (`VkKeyScan` on Windows, raw char + shift-flag on Linux/macOS). `Key` doesn't mean the same thing on every OS (X keysym on Linux, virtual key on Windows, physical position on macOS), and the `char` path isn't layout-independent on Linux, nor non-ASCII-capable on Linux/macOS (1-byte native `char`). On Linux the `[Keycode]` `ScanCode` field is reused as a modifier bitmask passed to native `pressKeyCode`. Read [docs/keyboard-layout.md](docs/keyboard-layout.md) before touching keyboard input: it has the bug list, prior art (xdotool, `KEYEVENTF_UNICODE`, `UCKeyTranslate`), the proposed text-vs-key split and the open decision on `Key` semantics.

### Extension methods (`Desktop.Robot.Extensions`)

Higher-level, OS-agnostic behaviors are added as extensions over `IRobot` rather than interface members, so they're built entirely from the primitive `IRobot` operations:
- `ClickExtensions.Click()` — convenience default (left click).
- `TypingExtension` — `Type(string)`, `Type(string, delay)`, `CombineKeys(...)` (chorded key combos: press all down in order, release in reverse).
- `LinearMouseMovementExtension` / `BezierMouseMovementExtension` — animated mouse movement by repeatedly calling `MouseMove` with `AutoDelay` temporarily overridden, using either linear interpolation or a quadratic Bézier curve with a random control point (uses `Windows.MonitorInfo.GetMonitorSize()` for bounds on Windows only; falls back to a fixed 700x700 rect elsewhere).
- `ListenersExtension.OnMouseMove()` — polls `GetMousePosition()` on a dedicated `EventLoopScheduler` thread and emits an `IObservable<Point>` (`System.Reactive`) whenever it changes.

### Note on `MouseScroll` sign

`IRobot.MouseScroll` implementations negate the input value at the `Robot` facade (`robot.MouseScroll(-1 * value, ...)`) before delegating — the sign convention is inverted between the public API and the per-platform native calls.

### Multi-targeting and `netstandard2.1`

`Desktop.Robot.csproj` sets `<LangVersion>latest</LangVersion>` so the `record` types under `Clicks/` (positional properties need `init` accessors) compile on `netstandard2.1` too, not just `net8.0`/`net10.0`. Since the BCL's `System.Runtime.CompilerServices.IsExternalInit` marker type only ships starting with `net5.0`, [Desktop.Robot/Polyfills/IsExternalInit.cs](Desktop.Robot/Polyfills/IsExternalInit.cs) defines it locally under `#if !NET5_0_OR_GREATER` so it only exists for the `netstandard2.1` build and doesn't collide with the real one on `net8.0`/`net10.0`. Default interface methods (see `IClick.ExecuteClick` above) are safe on `netstandard2.1` without a similar polyfill because it's a compiler/runtime feature, not a BCL type — every runtime capable of consuming `netstandard2.1` (.NET Core 3.0+) already supports DIM (.NET Framework, which doesn't, can't consume `netstandard2.1` at all).

### Solution-file quirks

`Desktop.Robot.projitems`/`.targets` look like a Visual Studio shared-project pair, but only `.targets` is actually wired in (packed into the NuGet package for consumers, see above); `.projitems` isn't imported anywhere — the SDK-style `Desktop.Robot.csproj` picks up all `.cs` files via implicit globbing regardless. Don't rely on `.projitems` to know what's compiled.
