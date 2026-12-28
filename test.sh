#!/usr/bin/env bash
# Runs the UI test suite (Desktop.Robot.TestApp.CSharp).
#
# The tests generate real OS-level mouse/keyboard input and check that a real window
# sees it. On Linux this script gives them their own X display by default, so they
# neither take over your mouse and keyboard nor depend on your session type: it works
# from a Wayland session too (where the X11 backend would otherwise go through XWayland).
# CI uses this same script for its Linux jobs.
#
#   ./test.sh                      Linux: headless virtual display (Xvfb + openbox).
#                                  Windows/macOS: your current desktop, hands off while it runs.
#   ./test.sh --visible            Linux: nested window (Xephyr) so you can watch the tests.
#   ./test.sh --layout br          Linux: keyboard layout inside the test display, e.g. br, fr, de
#                                  (anything setxkbmap accepts; "br abnt2" for a variant).
#   ./test.sh --current-display    Linux: use your real session instead. Don't touch the
#                                  mouse or keyboard until it finishes.
#   ./test.sh --backend uinput     Linux: test the uinput or portal backend (Wayland input) on
#   ./test.sh --backend portal     your real session; implies --current-display. uinput needs
#                                  write access to /dev/uinput; portal shows a permission dialog
#                                  on the first run. The layout is read from GNOME's settings,
#                                  or set DESKTOP_ROBOT_TEST_LAYOUT=us|br|...
#   ./test.sh -- <args>            Pass the rest to dotnet test, e.g.
#                                  ./test.sh -- --filter KeyboardTests -c Release
set -euo pipefail

cd "$(dirname "$0")"
PROJECT=Desktop.Robot.TestApp.CSharp

mode=headless
layout=""
backend=""
while [ $# -gt 0 ]; do
    case "$1" in
        --visible) mode=visible ;;
        --current-display) mode=current ;;
        --layout) layout="${2:?--layout needs a value}"; shift ;;
        --backend) backend="${2:?--backend needs a value}"; shift ;;
        --) shift; break ;;
        -h|--help) awk 'NR > 1 && /^#/ { sub(/^# ?/, ""); print; next } NR > 1 { exit }' "$0"; exit 0 ;;
        *) echo "Unknown option: $1 (see ./test.sh --help)" >&2; exit 2 ;;
    esac
    shift
done

if [ -n "$backend" ] && [ "$backend" != x11 ]; then
    case "$backend" in
        uinput|portal) ;;
        *) echo "Unknown backend: $backend (x11, uinput or portal)" >&2; exit 2 ;;
    esac
    [ "$(uname -s)" = Linux ] || { echo "--backend is Linux-only" >&2; exit 2; }
    [ -z "$layout" ] || { echo "--layout only applies to the private X display; change the layout in your session instead" >&2; exit 2; }
    if [ -z "${DESKTOP_ROBOT_TEST_LAYOUT:-}" ] && command -v gsettings >/dev/null; then
        # The active GNOME input source: the most recently used one, else the first configured.
        sources=$(gsettings get org.gnome.desktop.input-sources mru-sources 2>/dev/null || true)
        case "$sources" in *xkb*) ;; *) sources=$(gsettings get org.gnome.desktop.input-sources sources 2>/dev/null || true) ;; esac
        DESKTOP_ROBOT_TEST_LAYOUT=$(printf '%s' "$sources" | sed -n "s/^[^']*'xkb', '\([^'+]*\).*/\1/p")
    fi
    export DESKTOP_ROBOT_TEST_BACKEND="$backend" DESKTOP_ROBOT_TEST_LAYOUT="${DESKTOP_ROBOT_TEST_LAYOUT:-}"
    echo "Running tests on your session with the $backend backend (layout: ${DESKTOP_ROBOT_TEST_LAYOUT:-unknown}). Hands off the mouse and keyboard."
    exec dotnet test "$PROJECT" "$@"
fi

if [ "$(uname -s)" != "Linux" ] || [ "$mode" = current ]; then
    exec dotnet test "$PROJECT" "$@"
fi

server=Xvfb
[ "$mode" = visible ] && server=Xephyr
missing=()
for tool in "$server" openbox ${layout:+setxkbmap}; do
    command -v "$tool" >/dev/null || missing+=("$tool")
done
if [ ${#missing[@]} -gt 0 ]; then
    echo "Missing: ${missing[*]}. Install with:" >&2
    echo "  Fedora:        sudo dnf install xorg-x11-server-Xvfb openbox   (Xephyr: xorg-x11-server-Xephyr)" >&2
    echo "  Debian/Ubuntu: sudo apt install xvfb openbox                   (Xephyr: xserver-xephyr)" >&2
    exit 1
fi

# First free display number from :99 up.
n=99
while [ -e "/tmp/.X$n-lock" ] || [ -e "/tmp/.X11-unix/X$n" ]; do n=$((n + 1)); done
display=":$n"

pids=()
cleanup() { [ ${#pids[@]} -gt 0 ] && kill "${pids[@]}" 2>/dev/null; wait 2>/dev/null || true; }
trap cleanup EXIT

if [ "$mode" = visible ]; then
    Xephyr "$display" -screen 1280x800 -nolisten tcp -title "Desktop.Robot tests" &
else
    Xvfb "$display" -screen 0 1920x1080x24 -nolisten tcp &
fi
pids+=($!)

for _ in $(seq 1 50); do
    [ -e "/tmp/.X11-unix/X$n" ] && break
    sleep 0.1
done
[ -e "/tmp/.X11-unix/X$n" ] || { echo "$server didn't start on $display" >&2; exit 1; }

# A window manager is needed for the test window to go fullscreen and get keyboard focus.
DISPLAY="$display" openbox &
pids+=($!)
sleep 1

if [ -n "$layout" ]; then
    # Word splitting is intended: "br abnt2" -> layout br, variant abnt2.
    # shellcheck disable=SC2086
    DISPLAY="$display" setxkbmap $layout
fi

echo "Running tests on $server $display${layout:+ (layout: $layout)}"
# Unset WAYLAND_DISPLAY so nothing in the test process picks the host's Wayland session.
env -u WAYLAND_DISPLAY DISPLAY="$display" dotnet test "$PROJECT" "$@"
