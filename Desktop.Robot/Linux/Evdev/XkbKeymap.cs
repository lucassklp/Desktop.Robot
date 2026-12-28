using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

namespace Desktop.Robot.Linux.Evdev
{
    // One key press needed to produce a character: the modifier keys to hold (Shift,
    // AltGr, ...) and the key itself, all as evdev codes.
    internal readonly struct KeyStroke
    {
        internal KeyStroke(ushort code, ushort[] modifiers)
        {
            Code = code;
            Modifiers = modifiers;
        }

        internal ushort Code { get; }
        internal ushort[] Modifiers { get; }
    }

    // How to type one character: zero or more complete strokes first (dead keys), then
    // the final stroke, which KeyDown(char) leaves held until KeyUp(char).
    internal sealed class CharacterPlan
    {
        internal CharacterPlan(KeyStroke[] prefix, KeyStroke final)
        {
            Prefix = prefix;
            Final = final;
        }

        internal KeyStroke[] Prefix { get; }
        internal KeyStroke Final { get; }
    }

    // Answers "which physical key, with which modifiers, produces this character on the
    // active layout?" by searching an XKB keymap with libxkbcommon: the reverse of what
    // the compositor does with our key events. Same idea as xdotool's lookup, minus its
    // keymap remapping fallback, which a uinput/libei client can't do (the compositor
    // owns the keymap).
    internal sealed class XkbKeymap : IDisposable
    {
        private const uint XKB_KEYSYM_NoSymbol = 0;
        private const uint XKB_MOD_INVALID = 0xffffffff;
        private const int XKB_KEYMAP_FORMAT_TEXT_V1 = 1;

        private readonly IntPtr context;
        private IntPtr keymap;
        private readonly Dictionary<int, CharacterPlan> cache = new Dictionary<int, CharacterPlan>();

        internal string Description { get; }

        private XkbKeymap(IntPtr context, IntPtr keymap, string description)
        {
            this.context = context;
            this.keymap = keymap;
            Description = description;
        }

        // Compile a keymap from layout names (what uinput has to guess, since it never
        // sees the compositor's keymap). Null fields fall back to XKB_DEFAULT_* and then
        // the system configuration written by localectl.
        internal static XkbKeymap FromNames(string layout, string variant, string model, string options)
        {
            if (layout == null)
            {
                var system = ReadSystemKeyboardConfig();
                layout = Environment.GetEnvironmentVariable("XKB_DEFAULT_LAYOUT") ?? system.layout;
                if (variant == null) variant = Environment.GetEnvironmentVariable("XKB_DEFAULT_VARIANT") ?? system.variant;
                if (model == null) model = Environment.GetEnvironmentVariable("XKB_DEFAULT_MODEL") ?? system.model;
                if (options == null) options = Environment.GetEnvironmentVariable("XKB_DEFAULT_OPTIONS") ?? system.options;
            }

            var context = xkb_context_new(0);
            if (context == IntPtr.Zero) throw new InvalidOperationException("xkb_context_new failed");

            var strings = new List<IntPtr>();
            IntPtr Utf8(string s)
            {
                if (string.IsNullOrEmpty(s)) return IntPtr.Zero;
                var bytes = Encoding.UTF8.GetBytes(s + "\0");
                var p = Marshal.AllocHGlobal(bytes.Length);
                Marshal.Copy(bytes, 0, p, bytes.Length);
                strings.Add(p);
                return p;
            }

            try
            {
                var names = new XkbRuleNames
                {
                    Rules = IntPtr.Zero,
                    Model = Utf8(model),
                    Layout = Utf8(layout),
                    Variant = Utf8(variant),
                    Options = Utf8(options),
                };
                var keymap = xkb_keymap_new_from_names(context, ref names, 0);
                if (keymap == IntPtr.Zero)
                {
                    xkb_context_unref(context);
                    throw new InvalidOperationException(
                        $"Couldn't compile an XKB keymap for layout '{layout}' variant '{variant}'. Pass a valid layout in UinputOptions.");
                }
                var description = string.IsNullOrEmpty(layout) ? "system default" : layout + (string.IsNullOrEmpty(variant) ? "" : $" ({variant})");
                return new XkbKeymap(context, keymap, description);
            }
            finally
            {
                foreach (var p in strings) Marshal.FreeHGlobal(p);
            }
        }

        // Use the keymap the compositor itself sends (libei hands it to us).
        internal static XkbKeymap FromString(byte[] keymapText)
        {
            var length = keymapText.Length;
            while (length > 0 && keymapText[length - 1] == 0) length--;

            var context = xkb_context_new(0);
            if (context == IntPtr.Zero) throw new InvalidOperationException("xkb_context_new failed");
            var keymap = xkb_keymap_new_from_buffer(context, keymapText, (UIntPtr)length, XKB_KEYMAP_FORMAT_TEXT_V1, 0);
            if (keymap == IntPtr.Zero)
            {
                xkb_context_unref(context);
                throw new InvalidOperationException("The compositor's keymap couldn't be parsed by libxkbcommon");
            }
            return new XkbKeymap(context, keymap, "compositor keymap");
        }

        internal bool TryPlan(int codepoint, out CharacterPlan plan)
        {
            lock (cache)
            {
                if (cache.TryGetValue(codepoint, out plan)) return plan != null;
                plan = BuildPlan(codepoint);
                cache[codepoint] = plan;
                return plan != null;
            }
        }

        private CharacterPlan BuildPlan(int codepoint)
        {
            var keysym = KeysymFor(codepoint);
            if (keysym != XKB_KEYSYM_NoSymbol && TryFindStroke(keysym, out var direct))
                return new CharacterPlan(Array.Empty<KeyStroke>(), direct);

            // Not on any key: try composing it with a dead key, the way a person on a
            // layout like ABNT2 types it. "ã" is dead_tilde then "a"; a spacing accent
            // like "~" on its own is dead_tilde then space.
            if (SpacingAccents.TryGetValue(codepoint, out var deadForSpacing)
                && TryFindStroke(deadForSpacing, out var deadStroke)
                && TryFindStroke(KeysymFor(' '), out var space))
                return new CharacterPlan(new[] { deadStroke }, space);

            var decomposed = char.ConvertFromUtf32(codepoint).Normalize(NormalizationForm.FormD);
            if (decomposed.Length == 2
                && CombiningToDead.TryGetValue(decomposed[1], out var dead)
                && TryFindStroke(dead, out var accentStroke)
                && TryPlan(decomposed[0], out var basePlan)
                && basePlan.Prefix.Length == 0)
                return new CharacterPlan(new[] { accentStroke }, basePlan.Final);

            return null;
        }

        private static uint KeysymFor(int codepoint)
        {
            switch (codepoint)
            {
                case '\n':
                case '\r': return 0xff0d; // Return
                case '\t': return 0xff09; // Tab
                case '\b': return 0xff08; // BackSpace
                case 0x1b: return 0xff1b; // Escape
                default: return xkb_utf32_to_keysym((uint)codepoint);
            }
        }

        // Search every key, at layout 0 (the first configured layout, which is the active
        // one unless the user switched), for a shift level that produces this keysym.
        // Prefer the lowest level: plain before Shift before AltGr.
        private bool TryFindStroke(uint keysym, out KeyStroke stroke)
        {
            stroke = default;
            var best = (level: uint.MaxValue, keycode: 0u, modifiers: (ushort[])null);
            var min = xkb_keymap_min_keycode(keymap);
            var max = xkb_keymap_max_keycode(keymap);
            var masks = new uint[8];

            for (var keycode = min; keycode <= max; keycode++)
            {
                if (keycode < EvdevCodes.XkbKeycodeOffset) continue;
                if (xkb_keymap_num_layouts_for_key(keymap, keycode) == 0) continue;
                var levels = xkb_keymap_num_levels_for_key(keymap, keycode, 0);
                for (uint level = 0; level < levels && level < best.level; level++)
                {
                    var count = xkb_keymap_key_get_syms_by_level(keymap, keycode, 0, level, out var symsPtr);
                    if (count != 1 || (uint)Marshal.ReadInt32(symsPtr) != keysym) continue;

                    var maskCount = (int)xkb_keymap_key_get_mods_for_level(keymap, keycode, 0, level, masks, (UIntPtr)masks.Length);
                    for (var i = 0; i < Math.Min(maskCount, masks.Length); i++)
                    {
                        if (TryModifierKeys(masks[i], out var modifierKeys))
                        {
                            best = (level, keycode, modifierKeys);
                            break;
                        }
                    }
                }
            }

            if (best.modifiers == null) return false;
            stroke = new KeyStroke((ushort)(best.keycode - EvdevCodes.XkbKeycodeOffset), best.modifiers);
            return true;
        }

        // Turn a modifier mask into the keys that set it. Masks needing Lock or NumLock
        // are skipped (those toggle state instead of being held).
        private bool TryModifierKeys(uint mask, out ushort[] keys)
        {
            keys = null;
            var result = new List<ushort>();
            var count = xkb_keymap_num_mods(keymap);
            for (uint index = 0; index < count && index < 32; index++)
            {
                if ((mask & (1u << (int)index)) == 0) continue;
                var name = Marshal.PtrToStringAnsi(xkb_keymap_mod_get_name(keymap, index));
                if (!ModifierKeysyms.TryGetValue(name ?? "", out var modifierKeysym)) return false;
                if (!TryFindLevelZeroKey(modifierKeysym, out var code)) return false;
                if (!result.Contains(code)) result.Add(code);
            }
            keys = result.ToArray();
            return true;
        }

        private bool TryFindLevelZeroKey(uint keysym, out ushort code)
        {
            code = 0;
            var min = xkb_keymap_min_keycode(keymap);
            var max = xkb_keymap_max_keycode(keymap);
            for (var keycode = min; keycode <= max; keycode++)
            {
                if (keycode < EvdevCodes.XkbKeycodeOffset) continue;
                if (xkb_keymap_num_layouts_for_key(keymap, keycode) == 0) continue;
                var count = xkb_keymap_key_get_syms_by_level(keymap, keycode, 0, 0, out var symsPtr);
                if (count == 1 && (uint)Marshal.ReadInt32(symsPtr) == keysym)
                {
                    code = (ushort)(keycode - EvdevCodes.XkbKeycodeOffset);
                    return true;
                }
            }
            return false;
        }

        // Real modifiers and the virtual ones newer libxkbcommon reports, mapped to the
        // keysym of a key that sets them.
        private static readonly Dictionary<string, uint> ModifierKeysyms = new Dictionary<string, uint>
        {
            ["Shift"] = 0xffe1,      // Shift_L
            ["Control"] = 0xffe3,    // Control_L
            ["Mod1"] = 0xffe9,       // Alt_L
            ["Alt"] = 0xffe9,
            ["Mod4"] = 0xffeb,       // Super_L
            ["Super"] = 0xffeb,
            ["Mod5"] = 0xfe03,       // ISO_Level3_Shift (AltGr)
            ["LevelThree"] = 0xfe03,
            ["Mod3"] = 0xfe11,       // ISO_Level5_Shift
            ["LevelFive"] = 0xfe11,
        };

        private static readonly Dictionary<char, uint> CombiningToDead = new Dictionary<char, uint>
        {
            ['\u0300'] = 0xfe50, // dead_grave
            ['\u0301'] = 0xfe51, // dead_acute
            ['\u0302'] = 0xfe52, // dead_circumflex
            ['\u0303'] = 0xfe53, // dead_tilde
            ['\u0308'] = 0xfe57, // dead_diaeresis
            ['\u0327'] = 0xfe5b, // dead_cedilla
        };

        private static readonly Dictionary<int, uint> SpacingAccents = new Dictionary<int, uint>
        {
            ['`'] = 0xfe50,
            ['\u00b4'] = 0xfe51, // ´
            ['\''] = 0xfe51,     // US-International types ' as dead_acute + space
            ['^'] = 0xfe52,
            ['~'] = 0xfe53,
            ['\u00a8'] = 0xfe57, // ¨
            ['"'] = 0xfe57,      // US-International: dead_diaeresis + space
        };

        // localectl writes the system layout here; it's also what X11 sessions use.
        private static (string layout, string variant, string model, string options) ReadSystemKeyboardConfig()
        {
            const string path = "/etc/X11/xorg.conf.d/00-keyboard.conf";
            string layout = null, variant = null, model = null, options = null;
            try
            {
                foreach (var line in File.ReadAllLines(path))
                {
                    var parts = line.Trim().Split('"');
                    if (parts.Length < 4 || !parts[0].Trim().Equals("Option", StringComparison.Ordinal)) continue;
                    switch (parts[1])
                    {
                        case "XkbLayout": layout = parts[3]; break;
                        case "XkbVariant": variant = parts[3]; break;
                        case "XkbModel": model = parts[3]; break;
                        case "XkbOptions": options = parts[3]; break;
                    }
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            return (layout, variant, model, options);
        }

        public void Dispose()
        {
            if (keymap != IntPtr.Zero)
            {
                xkb_keymap_unref(keymap);
                xkb_context_unref(context);
                keymap = IntPtr.Zero;
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct XkbRuleNames
        {
            public IntPtr Rules;
            public IntPtr Model;
            public IntPtr Layout;
            public IntPtr Variant;
            public IntPtr Options;
        }

        private const string Lib = "libxkbcommon.so.0";

        [DllImport(Lib)] private static extern IntPtr xkb_context_new(int flags);
        [DllImport(Lib)] private static extern void xkb_context_unref(IntPtr context);
        [DllImport(Lib)] private static extern IntPtr xkb_keymap_new_from_names(IntPtr context, ref XkbRuleNames names, int flags);
        [DllImport(Lib)] private static extern IntPtr xkb_keymap_new_from_buffer(IntPtr context, byte[] buffer, UIntPtr length, int format, int flags);
        [DllImport(Lib)] private static extern void xkb_keymap_unref(IntPtr keymap);
        [DllImport(Lib)] private static extern uint xkb_keymap_min_keycode(IntPtr keymap);
        [DllImport(Lib)] private static extern uint xkb_keymap_max_keycode(IntPtr keymap);
        [DllImport(Lib)] private static extern uint xkb_keymap_num_layouts_for_key(IntPtr keymap, uint key);
        [DllImport(Lib)] private static extern uint xkb_keymap_num_levels_for_key(IntPtr keymap, uint key, uint layout);
        [DllImport(Lib)] private static extern int xkb_keymap_key_get_syms_by_level(IntPtr keymap, uint key, uint layout, uint level, out IntPtr symsOut);
        [DllImport(Lib)] private static extern UIntPtr xkb_keymap_key_get_mods_for_level(IntPtr keymap, uint key, uint layout, uint level, [Out] uint[] masksOut, UIntPtr masksSize);
        [DllImport(Lib)] private static extern uint xkb_keymap_num_mods(IntPtr keymap);
        [DllImport(Lib)] private static extern IntPtr xkb_keymap_mod_get_name(IntPtr keymap, uint index);
        [DllImport(Lib)] private static extern uint xkb_utf32_to_keysym(uint ucs);
    }
}
