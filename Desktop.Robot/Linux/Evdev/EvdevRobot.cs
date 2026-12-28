using System;
using System.Drawing;
using System.Threading;
using Desktop.Robot.Clicks;

namespace Desktop.Robot.Linux.Evdev
{
    // IRobot for the Wayland-era backends (uinput, portal/libei), written once against
    // IEvdevSink. Keys are physical positions (see EvdevKeys); characters go through the
    // compositor's text input when available, otherwise through the active keymap.
    internal class EvdevRobot : AbstractRobot, IDisposable
    {
        private readonly IEvdevSink sink;
        private readonly bool ownsSink;

        internal EvdevRobot(IEvdevSink sink, bool ownsSink)
        {
            this.sink = sink;
            this.ownsSink = ownsSink;
        }

        internal IEvdevSink Sink => sink;

        public override Point GetMousePosition() => sink.LastPosition;

        public override void MouseMove(int x, int y)
        {
            ApplyAutoDelay();
            sink.MoveAbsolute(x, y);
        }

        public override void MouseScroll(int value)
        {
            ApplyAutoDelay();
            DoScroll(value, 100);
        }

        public override void MouseScroll(int value, TimeSpan duration) => MouseScroll(value, duration, 100);

        public override void MouseScroll(int value, TimeSpan duration, int steps)
        {
            ApplyAutoDelay();
            for (var i = 0; i < steps; i++)
                DoScroll(value / steps, (int)duration.TotalMilliseconds / steps);
        }

        // One event per notch with a pause in between, like the X11 backend, so apps
        // see separate wheel events instead of one coalesced delta.
        private void DoScroll(int value, int pauseMs)
        {
            var step = Math.Sign(value);
            for (var i = 0; i < Math.Abs(value); i++)
            {
                sink.ScrollNotches(step);
                if (pauseMs > 0) Thread.Sleep(pauseMs);
            }
        }

        public override void KeyDown(Key key)
        {
            ApplyAutoDelay();
            if (EvdevKeys.TryGetCode(key, out var code)) sink.Key(code, true);
            else CharDown(CharacterFor(key));
        }

        public override void KeyUp(Key key)
        {
            ApplyAutoDelay();
            if (EvdevKeys.TryGetCode(key, out var code)) sink.Key(code, false);
            else CharUp(CharacterFor(key));
        }

        public override void KeyPress(Key key)
        {
            ApplyAutoDelay();
            if (EvdevKeys.TryGetCode(key, out var code))
            {
                sink.Key(code, true);
                sink.Key(code, false);
            }
            else
            {
                CharPress(CharacterFor(key));
            }
        }

        public override void KeyDown(char key)
        {
            ApplyAutoDelay();
            CharDown(key);
        }

        public override void KeyUp(char key)
        {
            ApplyAutoDelay();
            CharUp(key);
        }

        public override void KeyPress(char key)
        {
            ApplyAutoDelay();
            CharPress(key);
        }

        private static char CharacterFor(Key key)
        {
            if (EvdevKeys.TryGetCharacter(key, out var character)) return character;
            throw new NotSupportedException($"Key.{key} has no physical key mapping on this backend");
        }

        // Pause after each character typed through the keymap. Clients feed keys through
        // their input method (IBus on GNOME), which handles them asynchronously: at zero
        // spacing a dead-key composition is overtaken by the keys after it (GTK showed
        // "Ação,é p,ê vocÃ!" for "Ação, pé, você!"). xdotool's type uses 12 ms for the same
        // reason; compositions need a little longer.
        private const int CharacterSpacingMs = 12;
        private const int CompositionSettleMs = 40;

        private void CharPress(char key)
        {
            if (sink.TryTypeText(key.ToString())) return;
            var plan = PlanFor(key);
            foreach (var stroke in plan.Prefix) Stroke(stroke);
            Stroke(plan.Final);
            Thread.Sleep(plan.Prefix.Length > 0 ? CompositionSettleMs : CharacterSpacingMs);
        }

        private void CharDown(char key)
        {
            if (sink.TryTextKeysym(KeysymOf(key), true)) return;
            var plan = PlanFor(key);
            foreach (var stroke in plan.Prefix) Stroke(stroke);
            foreach (var modifier in plan.Final.Modifiers) sink.Key(modifier, true);
            sink.Key(plan.Final.Code, true);
        }

        private void CharUp(char key)
        {
            if (sink.TryTextKeysym(KeysymOf(key), false)) return;
            var plan = PlanFor(key);
            sink.Key(plan.Final.Code, false);
            for (var i = plan.Final.Modifiers.Length - 1; i >= 0; i--) sink.Key(plan.Final.Modifiers[i], false);
        }

        private void Stroke(KeyStroke stroke)
        {
            foreach (var modifier in stroke.Modifiers) sink.Key(modifier, true);
            sink.Key(stroke.Code, true);
            sink.Key(stroke.Code, false);
            for (var i = stroke.Modifiers.Length - 1; i >= 0; i--) sink.Key(stroke.Modifiers[i], false);
        }

        private CharacterPlan PlanFor(char key)
        {
            if (sink.Keymap.TryPlan(key, out var plan)) return plan;
            throw new ArgumentException(
                $"No key on the active keyboard layout ({sink.Keymap.Description}) produces '{key}' (U+{(int)key:X4}), " +
                "and the compositor doesn't accept direct text input.", nameof(key));
        }

        private static uint KeysymOf(char key)
        {
            switch (key)
            {
                case '\n':
                case '\r': return 0xff0d;
                case '\t': return 0xff09;
                case '\b': return 0xff08;
                default: return key < 0x100 ? key : 0x01000000u + key; // XKB's Unicode keysym range
            }
        }

        protected override MouseContext CreateMouseContext() => new MouseContext(GetMousePosition(), sink);

        public void Dispose()
        {
            if (ownsSink) sink.Dispose();
        }
    }
}
