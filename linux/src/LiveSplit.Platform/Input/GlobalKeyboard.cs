using SDL;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace LiveSplitLinux.Input
{
    /// <summary>
    /// Reports key presses no matter which window has the focus. Uses, in this order: /dev/input (works everywhere, including Wayland),
    /// polling the X server (X11 sessions), and finally only the keys sent to LiveSplit's own windows.
    /// </summary>
    public static unsafe class GlobalKeyboard
    {
        public enum Source { None, Evdev, X11, FocusedWindow }
        private static readonly object sync = new();
        private static readonly Dictionary<string, Thread> readers = [];
        private static readonly HashSet<int> held = [];
        private static bool started;
        private static IntPtr display;
        private static readonly byte[] keymap = new byte[32];

        public static Source Active { get; private set; }
        /// <summary>Key including modifiers. Raised on a background thread.</summary>
        public static event Action<Keys> KeyPressed;

        [DllImport("libX11.so.6")] private static extern IntPtr XOpenDisplay(IntPtr name);
        [DllImport("libX11.so.6")] private static extern int XQueryKeymap(IntPtr display, byte* keys);

        public static void Start()
        {
            lock (sync)
            {
                if (started) return;
                started = true;
            }
            Scan();
            if (Active == Source.Evdev)
            {
                // Keyboards that are plugged in later.
                new Thread(() => { while (true) { Thread.Sleep(3000); Scan(); } }) { IsBackground = true, Name = "Keyboard hotplug" }.Start();
                return;
            }
            if (!WindowHost.IsWayland)
            {
                try { display = XOpenDisplay(IntPtr.Zero); } catch (DllNotFoundException) { }
                if (display != IntPtr.Zero) { Active = Source.X11; return; }
            }
            Active = Source.FocusedWindow;
            WindowHost.KeyPreview += k => KeyPressed?.Invoke(k);
            Console.Error.WriteLine("LiveSplit: hotkeys only work while a LiveSplit window is focused. For global hotkeys, add yourself to the 'input' group (sudo usermod -aG input $USER) and log in again.");
        }

        private static void Scan()
        {
            foreach (string path in Evdev.Devices())
            {
                lock (sync) if (readers.ContainsKey(path)) continue;
                Evdev device = Evdev.Open(path);
                if (device == null) continue;
                if (!device.IsKeyboard) { device.Dispose(); lock (sync) readers[path] = null; continue; }
                Active = Source.Evdev;
                var thread = new Thread(() => Read(device)) { IsBackground = true, Name = "Keyboard " + device.Name, Priority = ThreadPriority.AboveNormal };
                lock (sync) readers[path] = thread;
                thread.Start();
            }
            lock (sync) foreach (string gone in readers.Keys.Where(p => !File.Exists(p)).ToArray()) readers.Remove(gone);
        }

        private static void Read(Evdev device)
        {
            var events = new List<Evdev.Event>();
            try
            {
                while (device.Read(events, 1000))
                    foreach (Evdev.Event e in events)
                        if (e.Type == Evdev.EV_KEY && e.Code < 0x100) Changed(e.Code, e.Value);
            }
            finally { lock (sync) readers.Remove(device.Path); device.Dispose(); }
        }

        private static void Changed(int code, int value)
        {
            Keys key;
            lock (held)
            {
                if (value == 0) { held.Remove(code); return; }
                if (value != 1 || !held.Add(code)) return;   // ignore auto-repeat
                key = Translate(code);
                if (key == Keys.None) return;
                if (key is not (Keys.ControlKey or Keys.ShiftKey or Keys.Menu))
                {
                    if (held.Contains(29) || held.Contains(97)) key |= Keys.Control;
                    if (held.Contains(42) || held.Contains(54)) key |= Keys.Shift;
                    if (held.Contains(56) || held.Contains(100)) key |= Keys.Alt;
                }
            }
            KeyPressed?.Invoke(key);
        }

        /// <summary>Acts as if a key had been pressed; for tests.</summary>
        internal static void Simulate(Keys key) => KeyPressed?.Invoke(key);

        /// <summary>Has to be called regularly; only does something with the X11 source.</summary>
        public static void Poll()
        {
            if (Active != Source.X11) return;
            byte* now = stackalloc byte[32];
            XQueryKeymap(display, now);
            for (int i = 0; i < 256; i++)
            {
                bool down = (now[i / 8] & (1 << (i % 8))) != 0, before = (keymap[i / 8] & (1 << (i % 8))) != 0;
                if (down != before && i >= 8) Changed(i - 8, down ? 1 : 0);
            }
            new Span<byte>(now, 32).CopyTo(keymap);
        }

        private static Keys Translate(int evdev) => evdev < scancodes.Length && scancodes[evdev] != 0 ? KeyMap.FromScancode((SDL_Scancode)scancodes[evdev]) : Keys.None;

        // Linux key code -> USB HID usage (= SDL scancode).
        private static readonly int[] scancodes = Build();
        private static int[] Build()
        {
            var t = new int[256];
            void Run(int from, params int[] to) { for (int i = 0; i < to.Length; i++) t[from + i] = to[i]; }
            Run(1, 41, 30, 31, 32, 33, 34, 35, 36, 37, 38, 39, 45, 46, 42, 43);                                  // Esc 1-0 - = Backspace Tab
            Run(16, 20, 26, 8, 21, 23, 28, 24, 12, 18, 19, 47, 48, 40, 224);                                    // Q..P [ ] Enter LCtrl
            Run(30, 4, 22, 7, 9, 10, 11, 13, 14, 15, 51, 52, 53, 225, 49);                                      // A..L ; ' ` LShift backslash
            Run(44, 29, 27, 6, 25, 5, 17, 16, 54, 55, 56, 229, 85, 226, 44, 57);                                // Z..M , . / RShift KP* LAlt Space Caps
            Run(59, 58, 59, 60, 61, 62, 63, 64, 65, 66, 67, 83, 71);                                            // F1-F10 NumLock ScrollLock
            Run(71, 95, 96, 97, 86, 92, 93, 94, 87, 89, 90, 91, 98, 99);                                        // keypad
            Run(86, 100, 68, 69);                                                                              // <> F11 F12
            Run(96, 88, 228, 84, 70, 230);                                                                     // KPEnter RCtrl KP/ PrtSc RAlt
            Run(102, 74, 82, 75, 80, 79, 77, 81, 78, 73, 76);                                                   // Home Up PgUp Left Right End Down PgDn Ins Del
            Run(113, 127, 129, 128); t[117] = 103; t[119] = 72; t[125] = 227; t[126] = 231; t[127] = 101;
            t[163] = 267; t[164] = 271; t[165] = 268; t[166] = 269;                                           // media
            Run(183, 104, 105, 106, 107, 108, 109, 110, 111, 112, 113, 114, 115);                              // F13-F24
            return t;
        }
    }
}
