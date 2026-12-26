// Replaces LiveSplit.Core/Model/Input/{LowLevelKeyboardHook,KeyboardHook,HotkeyHook}.cs.
// Global hotkeys are read from the kernel's input devices, which works in every desktop environment,
// on Wayland, and even on a plain console, but needs read access to /dev/input/event*.

using LiveSplit.Compat;
using LiveSplit.Options;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;
using System.Windows.Input;

namespace LiveSplit.Model.Input;

public class LowLevelKeyboardHook
{
    public event KeyEventHandler KeyPressed;
    private static event Func<Keys, bool> Pressed;
    private readonly List<Keys> registered = [];

    public LowLevelKeyboardHook()
    {
        Pressed += OnPressed;
    }

    private bool OnPressed(Keys key)
    {
        if (!registered.Contains(key))
        {
            return false;
        }

        KeyPressed?.Invoke(this, new KeyEventArgs(key));
        return true;
    }

    /// <summary>
    /// Hands a key to every hook and tells whether any of them had a use for it. Has to be called on the UI thread.
    /// Keys come from the terminal, or from <see cref="EvdevKeyboard"/> if global hotkeys are enabled.
    /// </summary>
    public static bool Press(Keys key)
    {
        bool used = false;
        foreach (Func<Keys, bool> hook in Pressed?.GetInvocationList().Cast<Func<Keys, bool>>() ?? [])
        {
            used |= hook(key);
        }

        return used;
    }

    public static bool IsRegistered(Keys key)
        => Pressed?.GetInvocationList().Any(x => ((LowLevelKeyboardHook)x.Target).registered.Contains(key)) ?? false;

    public void RegisterHotKey(Keys key)
    {
        if (!registered.Contains(key))
        {
            registered.Add(key);
        }
    }

    public void UnregisterAllHotkeys() => registered.Clear();
    public void Poll() { }
}

/// <summary>Would keep other programs from seeing the hotkeys. Not possible without grabbing the whole keyboard.</summary>
public sealed class HotkeyHook
{
    public static HotkeyHook Instance { get; } = new();
    public void RegisterHotKey(ModifierKeys modifier, Keys key) { }
    public void UnregisterAllHotkeys() { }
}

public static class EvdevKeyboard
{
    /// <summary>How many keyboards are being read. Zero means global hotkeys can't work.</summary>
    public static int DeviceCount { get; private set; }
    public static string Problem { get; private set; }

    private static readonly HashSet<ushort> down = [];
    private static bool started;

    public static void Start()
    {
        if (started)
        {
            return;
        }

        started = true;
        if (!File.Exists("/proc/bus/input/devices"))
        {
            Problem = "Global hotkeys are only available on Linux.";
            return;
        }

        if (Environment.GetEnvironmentVariable("SSH_CONNECTION") != null)
        {
            Problem = "Global hotkeys would listen to the keyboard of the remote computer, so they are off in SSH sessions.";
            return;
        }

        int denied = 0;
        foreach (string device in FindKeyboards())
        {
            try
            {
                var stream = new FileStream(device, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 0);
                new Thread(() => Read(stream)) { IsBackground = true, Name = "Keyboard", Priority = ThreadPriority.Highest }.Start();
                DeviceCount++;
            }
            catch (UnauthorizedAccessException)
            {
                denied++;
            }
            catch (IOException ex)
            {
                Log.Error(ex);
            }
        }

        if (DeviceCount == 0)
        {
            Problem = denied > 0
                ? "No permission to read the keyboard. Add yourself to the \"input\" group and log in again to use global hotkeys."
                : "No keyboard was found in /dev/input.";
        }
    }

    private static IEnumerable<string> FindKeyboards()
    {
        foreach (string block in File.ReadAllText("/proc/bus/input/devices").Split("\n\n"))
        {
            Match handler = Regex.Match(block, @"^H: Handlers=.*\bkbd\b.*", RegexOptions.Multiline);
            Match number = Regex.Match(handler.Value, @"\bevent(\d+)\b");
            Match keys = Regex.Match(block, @"^B: KEY=(.*)$", RegexOptions.Multiline);

            // Power buttons and headset remotes are "keyboards" as well. A real one has letters.
            string lowest = keys.Success ? keys.Groups[1].Value.Trim().Split(' ')[^1] : "";
            if (number.Success && ulong.TryParse(lowest, System.Globalization.NumberStyles.HexNumber, null, out ulong mask) && (mask & (1UL << 30)) != 0)
            {
                yield return "/dev/input/event" + number.Groups[1].Value;
            }
        }
    }

    private static void Read(FileStream stream)
    {
        // struct input_event { timeval time; u16 type; u16 code; s32 value; }
        int time = IntPtr.Size * 2;
        byte[] e = new byte[time + 8];
        try
        {
            while (true)
            {
                stream.ReadExactly(e);
                if (BitConverter.ToUInt16(e, time) == 1)
                {
                    Handle(BitConverter.ToUInt16(e, time + 2), BitConverter.ToInt32(e, time + 4));
                }
            }
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException)
        {
            DeviceCount--;
        }
    }

    private static void Handle(ushort code, int value)
    {
        lock (down)
        {
            if (value == 0)
            {
                down.Remove(code);
                return;
            }

            // Holding a key must not split over and over.
            if (!down.Add(code) || value != 1 || !Map.TryGetValue(code, out Keys key))
            {
                return;
            }

            if (key is not (Keys.LShiftKey or Keys.RShiftKey or Keys.LControlKey or Keys.RControlKey or Keys.LMenu or Keys.RMenu))
            {
                key |= (down.Contains(42) || down.Contains(54) ? Keys.Shift : 0)
                    | (down.Contains(29) || down.Contains(97) ? Keys.Control : 0)
                    | (down.Contains(56) || down.Contains(100) ? Keys.Alt : 0);
            }

            // Dispatched immediately instead of waiting for the next poll, so splits aren't quantized to the refresh rate.
            UiHost.Current.Post(() => LowLevelKeyboardHook.Press(key));
        }
    }

    private static readonly Dictionary<ushort, Keys> Map = CreateMap();

    private static Dictionary<ushort, Keys> CreateMap()
    {
        var map = new Dictionary<ushort, Keys>();
        void Row(ushort first, params Keys[] keys)
        {
            foreach (Keys key in keys)
            {
                map[first++] = key;
            }
        }

        Row(1, Keys.Escape, Keys.D1, Keys.D2, Keys.D3, Keys.D4, Keys.D5, Keys.D6, Keys.D7, Keys.D8, Keys.D9, Keys.D0, Keys.OemMinus, Keys.Oemplus, Keys.Back, Keys.Tab);
        Row(16, Keys.Q, Keys.W, Keys.E, Keys.R, Keys.T, Keys.Y, Keys.U, Keys.I, Keys.O, Keys.P, Keys.OemOpenBrackets, Keys.OemCloseBrackets, Keys.Enter, Keys.LControlKey);
        Row(30, Keys.A, Keys.S, Keys.D, Keys.F, Keys.G, Keys.H, Keys.J, Keys.K, Keys.L, Keys.OemSemicolon, Keys.OemQuotes, Keys.Oemtilde, Keys.LShiftKey, Keys.OemPipe);
        Row(44, Keys.Z, Keys.X, Keys.C, Keys.V, Keys.B, Keys.N, Keys.M, Keys.Oemcomma, Keys.OemPeriod, Keys.OemQuestion, Keys.RShiftKey, Keys.Multiply, Keys.LMenu, Keys.Space, Keys.CapsLock);
        Row(59, Keys.F1, Keys.F2, Keys.F3, Keys.F4, Keys.F5, Keys.F6, Keys.F7, Keys.F8, Keys.F9, Keys.F10, Keys.NumLock, Keys.Scroll);
        Row(71, Keys.NumPad7, Keys.NumPad8, Keys.NumPad9, Keys.Subtract, Keys.NumPad4, Keys.NumPad5, Keys.NumPad6, Keys.Add, Keys.NumPad1, Keys.NumPad2, Keys.NumPad3, Keys.NumPad0, Keys.Decimal);
        Row(86, Keys.OemBackslash, Keys.F11, Keys.F12);
        Row(96, Keys.Enter, Keys.RControlKey, Keys.Divide, Keys.PrintScreen, Keys.RMenu);
        Row(102, Keys.Home, Keys.Up, Keys.PageUp, Keys.Left, Keys.Right, Keys.End, Keys.Down, Keys.PageDown, Keys.Insert, Keys.Delete);
        Row(119, Keys.Pause);
        Row(125, Keys.LWin, Keys.RWin, Keys.Apps);
        Row(183, Keys.F13, Keys.F14, Keys.F15, Keys.F16, Keys.F17, Keys.F18, Keys.F19, Keys.F20, Keys.F21, Keys.F22, Keys.F23, Keys.F24);
        return map;
    }
}
