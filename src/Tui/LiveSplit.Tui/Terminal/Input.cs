using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Windows.Forms;

namespace LiveSplit.Tui.Terminal;

public abstract record InputEvent;

/// <param name="Key">The key including modifiers.</param>
/// <param name="Text">What it types, if anything.</param>
public sealed record KeyInput(Keys Key, string Text = null) : InputEvent
{
    public Keys Code => Key & Keys.KeyCode;
    public bool Ctrl => Key.HasFlag(Keys.Control);
    public bool Alt => Key.HasFlag(Keys.Alt);
    public bool Shift => Key.HasFlag(Keys.Shift);
    public bool IsText => Text != null && !Ctrl && !Alt;
}

public enum MouseAction { Down, Up, Drag, Move, WheelUp, WheelDown }
public sealed record MouseInput(int X, int Y, MouseAction Action, MouseButtons Button, bool Ctrl = false) : InputEvent;
public sealed record PasteInput(string Text) : InputEvent;
public sealed record FocusInput(bool Focused) : InputEvent;
public sealed record ResizeInput : InputEvent;
public sealed record TerminalReply(string Kind, string Value) : InputEvent;

/// <summary>Turns the byte stream of a terminal into events. Understands both classic encodings and the kitty keyboard protocol.</summary>
public sealed class InputParser
{
    private readonly List<byte> buffer = [];
    private StringBuilder paste;

    public bool HasPending => buffer.Count > 0;

    /// <param name="flush">No more bytes are coming, so a lone escape really is the escape key.</param>
    public IEnumerable<InputEvent> Feed(ReadOnlySpan<byte> data, bool flush = false)
    {
        buffer.AddRange(data);
        var events = new List<InputEvent>();
        while (buffer.Count > 0)
        {
            int used = Parse(events, flush);
            if (used == 0)
            {
                break;
            }

            buffer.RemoveRange(0, used);
        }

        return events;
    }

    private int Parse(List<InputEvent> events, bool flush)
    {
        byte b = buffer[0];
        if (paste != null)
        {
            return ParsePaste(events);
        }

        if (b == 0x1b)
        {
            if (buffer.Count == 1)
            {
                if (flush)
                {
                    events.Add(new KeyInput(Keys.Escape));
                    return 1;
                }

                return 0;
            }

            switch (buffer[1])
            {
                case (byte)'[':
                    return ParseCsi(events, flush);
                case (byte)'O' when buffer.Count > 2:
                    return ParseSs3(events);
                case (byte)'O' when !flush:
                    return 0;
                case (byte)']':
                case (byte)'P':
                case (byte)'_':
                    return ParseString(events, flush);
                case 0x1b:
                    events.Add(new KeyInput(Keys.Escape));
                    return 1;
            }

            // Alt sends an escape in front of the key.
            var inner = new List<InputEvent>();
            int used = ParseCharacter(inner, 1, flush);
            events.AddRange(inner.OfType<KeyInput>().Select(x => new KeyInput(x.Key | Keys.Alt)));
            return used == 0 ? 0 : used + 1;
        }

        return ParseCharacter(events, 0, flush);
    }

    private int ParsePaste(List<InputEvent> events)
    {
        byte[] end = "\x1b[201~"u8.ToArray();
        for (int i = 0; i + end.Length <= buffer.Count; i++)
        {
            if (buffer.Skip(i).Take(end.Length).SequenceEqual(end))
            {
                events.Add(new PasteInput(Encoding.UTF8.GetString([.. buffer.Take(i)]).Replace("\r\n", "\n").Replace('\r', '\n')));
                paste = null;
                return i + end.Length;
            }
        }

        return 0;
    }

    private int ParseCharacter(List<InputEvent> events, int at, bool flush)
    {
        byte b = buffer[at];
        if (b < 0x20 || b == 0x7f)
        {
            events.Add(new KeyInput(b switch
            {
                0 => Keys.Space | Keys.Control,
                8 => Keys.Back | Keys.Control,
                9 => Keys.Tab,
                10 or 13 => Keys.Enter,
                0x7f => Keys.Back,
                < 27 => (Keys)('A' + b - 1) | Keys.Control,
                _ => Keys.None
            }));
            return 1;
        }

        int length = b < 0x80 ? 1 : b < 0xE0 ? 2 : b < 0xF0 ? 3 : 4;
        if (buffer.Count < at + length)
        {
            return flush ? 1 : 0;
        }

        string text = Encoding.UTF8.GetString([.. buffer.Skip(at).Take(length)]);
        events.Add(new KeyInput(KeyFor(text), text));
        return length;
    }

    public static Keys KeyFor(string text)
    {
        if (text.Length != 1)
        {
            return Keys.None;
        }

        char c = text[0];
        return c switch
        {
            >= 'a' and <= 'z' => (Keys)(c - 32),
            >= 'A' and <= 'Z' => (Keys)c | Keys.Shift,
            >= '0' and <= '9' => (Keys)c,
            ' ' => Keys.Space,
            '-' => Keys.OemMinus,
            '_' => Keys.OemMinus | Keys.Shift,
            '=' => Keys.Oemplus,
            '+' => Keys.Oemplus | Keys.Shift,
            ',' => Keys.Oemcomma,
            '.' => Keys.OemPeriod,
            ';' => Keys.OemSemicolon,
            '/' => Keys.OemQuestion,
            '?' => Keys.OemQuestion | Keys.Shift,
            '`' => Keys.Oemtilde,
            '[' => Keys.OemOpenBrackets,
            ']' => Keys.OemCloseBrackets,
            '\\' => Keys.OemPipe,
            '\'' => Keys.OemQuotes,
            _ => Keys.None
        };
    }

    private int ParseSs3(List<InputEvent> events)
    {
        Keys key = (char)buffer[2] switch
        {
            'A' => Keys.Up,
            'B' => Keys.Down,
            'C' => Keys.Right,
            'D' => Keys.Left,
            'H' => Keys.Home,
            'F' => Keys.End,
            'M' => Keys.Enter,
            'P' => Keys.F1,
            'Q' => Keys.F2,
            'R' => Keys.F3,
            'S' => Keys.F4,
            'j' => Keys.Multiply,
            'k' => Keys.Add,
            'm' => Keys.Subtract,
            'n' => Keys.Decimal,
            'o' => Keys.Divide,
            >= 'p' and <= 'y' and var c => Keys.NumPad0 + (c - 'p'),
            _ => Keys.None
        };
        if (key != Keys.None)
        {
            events.Add(new KeyInput(key));
        }

        return 3;
    }

    private int ParseString(List<InputEvent> events, bool flush)
    {
        // OSC, DCS and APC all end with either BEL or ST.
        for (int i = 2; i < buffer.Count; i++)
        {
            bool st = buffer[i] == 0x1b && i + 1 < buffer.Count && buffer[i + 1] == '\\';
            if (buffer[i] == 7 || st)
            {
                string text = Encoding.UTF8.GetString([.. buffer.Skip(2).Take(i - 2)]);
                int separator = text.IndexOf(';');
                events.Add(new TerminalReply(separator < 0 ? text : text[..separator], separator < 0 ? "" : text[(separator + 1)..]));
                return i + (st ? 2 : 1);
            }
        }

        return flush ? buffer.Count : 0;
    }

    private int ParseCsi(List<InputEvent> events, bool flush)
    {
        int end = 2;
        while (end < buffer.Count && buffer[end] is < 0x40 or > 0x7e)
        {
            end++;
        }

        if (end >= buffer.Count)
        {
            return flush ? buffer.Count : 0;
        }

        string body = Encoding.ASCII.GetString([.. buffer.Skip(2).Take(end - 2)]);
        char final = (char)buffer[end];
        int used = end + 1;

        if (body.StartsWith('<') && final is 'M' or 'm')
        {
            ParseMouse(events, body[1..], final == 'm');
            return used;
        }

        if (body.StartsWith('?'))
        {
            events.Add(new TerminalReply("?" + final, body[1..]));
            return used;
        }

        string[] fields = body.Split(';');
        int Number(int index, int fallback) => index < fields.Length && int.TryParse(fields[index].Split(':')[0], out int n) ? n : fallback;

        int modifierBits = Number(1, 1) - 1;
        Keys modifiers = ((modifierBits & 1) != 0 ? Keys.Shift : 0) | ((modifierBits & 2) != 0 ? Keys.Alt : 0) | ((modifierBits & 4) != 0 ? Keys.Control : 0);

        switch (final)
        {
            case 'I':
            case 'O':
                events.Add(new FocusInput(final == 'I'));
                return used;
            case 'Z':
                events.Add(new KeyInput(Keys.Tab | Keys.Shift));
                return used;
            case 'u':
                ParseKitty(events, fields, Number(0, 0), modifiers);
                return used;
            case '~':
                int code = Number(0, 0);
                if (code == 200)
                {
                    paste = new StringBuilder();
                    return used;
                }

                Keys key = code switch
                {
                    1 or 7 => Keys.Home,
                    2 => Keys.Insert,
                    3 => Keys.Delete,
                    4 or 8 => Keys.End,
                    5 => Keys.PageUp,
                    6 => Keys.PageDown,
                    >= 11 and <= 15 => Keys.F1 + (code - 11),
                    >= 17 and <= 21 => Keys.F6 + (code - 17),
                    23 => Keys.F11,
                    24 => Keys.F12,
                    29 => Keys.Apps,
                    57427 => Keys.NumPad5,
                    _ => Keys.None
                };
                if (key != Keys.None)
                {
                    events.Add(new KeyInput(key | modifiers));
                }

                return used;
        }

        Keys letter = final switch
        {
            'A' => Keys.Up,
            'B' => Keys.Down,
            'C' => Keys.Right,
            'D' => Keys.Left,
            'E' => Keys.NumPad5,
            'H' => Keys.Home,
            'F' => Keys.End,
            'P' => Keys.F1,
            'Q' => Keys.F2,
            'R' => Keys.F3,
            'S' => Keys.F4,
            _ => Keys.None
        };
        if (letter != Keys.None)
        {
            events.Add(new KeyInput(letter | modifiers));
        }

        return used;
    }

    private static void ParseKitty(List<InputEvent> events, string[] fields, int code, Keys modifiers)
    {
        string text = fields.Length > 2 && fields[2].Length > 0
            ? string.Concat(fields[2].Split(':').Where(x => int.TryParse(x, out _)).Select(x => char.ConvertFromUtf32(int.Parse(x))))
            : null;

        Keys key = code switch
        {
            9 => Keys.Tab,
            13 or 57414 => Keys.Enter,
            27 => Keys.Escape,
            127 => Keys.Back,
            >= 57399 and <= 57408 => Keys.NumPad0 + (code - 57399),
            57409 => Keys.Decimal,
            57410 => Keys.Divide,
            57411 => Keys.Multiply,
            57412 => Keys.Subtract,
            57413 => Keys.Add,
            57417 => Keys.Left,
            57418 => Keys.Right,
            57419 => Keys.Up,
            57420 => Keys.Down,
            57421 => Keys.PageUp,
            57422 => Keys.PageDown,
            57423 => Keys.Home,
            57424 => Keys.End,
            57425 => Keys.Insert,
            57426 => Keys.Delete,
            57358 => Keys.CapsLock,
            57359 => Keys.Scroll,
            57361 => Keys.PrintScreen,
            57362 => Keys.Pause,
            57363 => Keys.Apps,
            >= 57376 and <= 57387 => Keys.F13 + (code - 57376),
            >= 57344 and <= 63743 => Keys.None, // Modifiers and media keys
            >= 32 and < 0x110000 => KeyFor(char.ConvertFromUtf32(code)) & Keys.KeyCode,
            _ => Keys.None
        };

        if (text == null && code is >= 32 and < 57344 and not 127 && (modifiers & (Keys.Control | Keys.Alt)) == 0)
        {
            text = char.ConvertFromUtf32(code);
        }

        if (key != Keys.None || text != null)
        {
            events.Add(new KeyInput(key | modifiers, text is { Length: > 0 } && !char.IsControl(text[0]) ? text : null));
        }
    }

    private static void ParseMouse(List<InputEvent> events, string body, bool release)
    {
        int[] v = [.. body.Split(';').Select(x => int.TryParse(x, out int n) ? n : 0)];
        if (v.Length < 3)
        {
            return;
        }

        int code = v[0];
        MouseButtons button = (code & 3) switch { 0 => MouseButtons.Left, 1 => MouseButtons.Middle, 2 => MouseButtons.Right, _ => MouseButtons.None };
        MouseAction action = (code & 64) != 0
            ? (code & 1) == 0 ? MouseAction.WheelUp : MouseAction.WheelDown
            : release ? MouseAction.Up
            : (code & 32) != 0 ? (button == MouseButtons.None ? MouseAction.Move : MouseAction.Drag)
            : MouseAction.Down;
        events.Add(new MouseInput(v[1] - 1, v[2] - 1, action, (code & 64) != 0 ? MouseButtons.None : button, (code & 16) != 0));
    }
}
