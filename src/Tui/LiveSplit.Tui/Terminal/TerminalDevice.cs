using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace LiveSplit.Tui.Terminal;

/// <summary>The real terminal: raw mode, input thread, and output that only ever sends what changed.</summary>
public sealed class TerminalDevice : IDisposable
{
    [DllImport("libc", SetLastError = true)] private static extern int tcgetattr(int fd, byte[] termios);
    [DllImport("libc", SetLastError = true)] private static extern int tcsetattr(int fd, int action, byte[] termios);
    [DllImport("libc")] private static extern void cfmakeraw(byte[] termios);
    [DllImport("libc", SetLastError = true)] private static extern nint read(int fd, byte[] buffer, nint count);
    [DllImport("libc", SetLastError = true)] private static extern int poll(ref PollFd fds, uint count, int timeout);
    [DllImport("libc")] private static extern int isatty(int fd);
    [StructLayout(LayoutKind.Sequential)] private struct PollFd { public int Fd; public short Events, Revents; }

    private readonly Stream output = Console.OpenStandardOutput();
    private readonly byte[] original = new byte[256];
    private readonly Action<InputEvent> receive;
    private readonly List<IDisposable> signals = [];
    private readonly bool trueColor;
    private Cell[] previous = [];
    private int previousWidth;
    private volatile bool closed;
    private string title;

    public int Width { get; private set; }
    public int Height { get; private set; }

    /// <summary>Keys on the numpad can be told apart from the ones above the letters.</summary>
    public bool HasKittyKeyboard { get; private set; }

    public static bool IsAvailable => !OperatingSystem.IsWindows() && isatty(0) == 1 && isatty(1) == 1;

    public TerminalDevice(Action<InputEvent> receive)
    {
        this.receive = receive;
        string term = Environment.GetEnvironmentVariable("TERM") ?? "", colors = Environment.GetEnvironmentVariable("COLORTERM") ?? "";
        trueColor = colors is "truecolor" or "24bit" || new[] { "kitty", "alacritty", "ghostty", "foot", "wezterm", "direct" }.Any(term.Contains);

        MeasureSize();
        if (tcgetattr(0, original) != 0)
        {
            throw new IOException("The terminal could not be configured.");
        }

        SetRaw();

        // Alternate screen, no cursor, mouse, focus, bracketed paste. Then ask for colors and keyboard support.
        Send("\x1b[?1049h\x1b[?25l\x1b[2J\x1b[?1000h\x1b[?1002h\x1b[?1006h\x1b[?1004h\x1b[?2004h\x1b[>25u\x1b]11;?\x1b\\\x1b]10;?\x1b\\\x1b[?u\x1b[22;2t");

        signals.Add(PosixSignalRegistration.Create(PosixSignal.SIGWINCH, _ =>
        {
            MeasureSize();
            Redraw();
            receive(new ResizeInput());
        }));
        signals.Add(PosixSignalRegistration.Create(PosixSignal.SIGCONT, _ =>
        {
            SetRaw();
            Redraw();
            receive(new ResizeInput());
        }));

        new Thread(ReadLoop) { IsBackground = true, Name = "Terminal", Priority = ThreadPriority.AboveNormal }.Start();
    }

    private void SetRaw()
    {
        byte[] raw = (byte[])original.Clone();
        cfmakeraw(raw);
        tcsetattr(0, 0, raw);
    }

    private void MeasureSize()
    {
        try
        {
            Width = Math.Max(1, Console.WindowWidth);
            Height = Math.Max(1, Console.WindowHeight);
        }
        catch (IOException)
        {
            Width = 80;
            Height = 24;
        }
    }

    private void ReadLoop()
    {
        var parser = new InputParser();
        byte[] buffer = new byte[4096];
        var fd = new PollFd { Fd = 0, Events = 1 };
        while (!closed)
        {
            int ready = poll(ref fd, 1, parser.HasPending ? 30 : 500);
            if (ready == 0)
            {
                if (parser.HasPending)
                {
                    Deliver(parser.Feed([], true));
                }

                continue;
            }

            nint count = ready < 0 ? -1 : read(0, buffer, buffer.Length);
            if (count > 0)
            {
                Deliver(parser.Feed(buffer.AsSpan(0, (int)count)));
            }
            else if (count == 0 || Marshal.GetLastPInvokeError() is not (4 or 11))
            {
                // The terminal is gone.
                receive(null);
                return;
            }
        }
    }

    private void Deliver(IEnumerable<InputEvent> events)
    {
        foreach (InputEvent e in events)
        {
            switch (e)
            {
                case TerminalReply { Kind: "?u" }:
                    HasKittyKeyboard = true;
                    break;
                case TerminalReply { Kind: "11" } reply when ParseColor(reply.Value) is { } color:
                    Rgb.TerminalBackground = color;
                    receive(new ResizeInput());
                    break;
                case TerminalReply { Kind: "10" } reply when ParseColor(reply.Value) is { } color:
                    Rgb.TerminalForeground = color;
                    break;
                case TerminalReply:
                    break;
                default:
                    receive(e);
                    break;
            }
        }
    }

    private static Rgb? ParseColor(string value)
    {
        // rgb:1e1e/1e1e/2e2e
        string[] parts = value.Replace("rgb:", "").Replace("rgba:", "").Split('/');
        if (parts.Length < 3)
        {
            return null;
        }

        int[] v = [.. parts.Take(3).Select(x => int.TryParse(x.PadRight(2, x.Length > 0 ? x[0] : '0')[..2], System.Globalization.NumberStyles.HexNumber, null, out int n) ? n : 0)];
        return new Rgb(v[0], v[1], v[2]);
    }

    private void Send(string text)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(text);
        lock (output)
        {
            try
            {
                output.Write(bytes);
                output.Flush();
            }
            catch (IOException) { }
        }
    }

    public void Redraw() => previous = [];

    public void SetTitle(string value)
    {
        if (title != value)
        {
            title = value;
            Send($"\x1b]2;{new string([.. value.Where(x => !char.IsControl(x))])}\x1b\\");
        }
    }

    public void CopyToClipboard(string text) => Send($"\x1b]52;c;{Convert.ToBase64String(Encoding.UTF8.GetBytes(text))}\x1b\\");

    public void Present(Canvas canvas)
    {
        string frame = FrameWriter.Write(canvas, previous, previousWidth, trueColor);
        previous = canvas.Cells.ToArray();
        previousWidth = canvas.Width;
        if (frame.Length > 0)
        {
            // Synchronized output keeps half drawn frames from being shown.
            Send("\x1b[?2026h" + frame + "\x1b[?2026l");
        }
    }

    public void Dispose()
    {
        if (closed)
        {
            return;
        }

        closed = true;
        signals.ForEach(x => x.Dispose());
        Send("\x1b[<u\x1b[?2004l\x1b[?1004l\x1b[?1006l\x1b[?1002l\x1b[?1000l\x1b[0m\x1b[?25h\x1b[?1049l\x1b[23;2t");
        tcsetattr(0, 0, original);
    }
}

public static class FrameWriter
{
    public static string Write(Canvas canvas, Cell[] previous, int previousWidth, bool trueColor)
    {
        ReadOnlySpan<Cell> cells = canvas.Cells;
        bool full = previous.Length != cells.Length || previousWidth != canvas.Width;
        var o = new StringBuilder();
        if (full)
        {
            o.Append("\x1b[0m\x1b[2J");
        }

        Rgb fg = Rgb.Default, bg = Rgb.Default;
        Style style = 0;
        bool styled = false;
        int cursorX = -1, cursorY = -1;

        for (int y = 0; y < canvas.Height; y++)
        {
            for (int x = 0; x < canvas.Width; x++)
            {
                int i = (y * canvas.Width) + x;
                Cell cell = cells[i];
                if (cell.Glyph == null || (!full && cell.Same(previous[i]) && (x + 1 >= canvas.Width || cells[i + 1].Glyph != null || previous[i + 1].Glyph == null)))
                {
                    continue;
                }

                if (cursorX != x || cursorY != y)
                {
                    o.Append("\x1b[").Append(y + 1).Append(';').Append(x + 1).Append('H');
                }

                if (!styled || cell.Style != style || cell.Fg != fg || cell.Bg != bg)
                {
                    if (!styled || cell.Style != style)
                    {
                        o.Append("\x1b[0m");
                        (fg, bg, style, styled) = (Rgb.Default, Rgb.Default, cell.Style, true);
                        foreach ((Style flag, char code) in new[] { (Style.Bold, '1'), (Style.Dim, '2'), (Style.Italic, '3'), (Style.Underline, '4'), (Style.Reverse, '7'), (Style.Strike, '9') })
                        {
                            if (style.HasFlag(flag))
                            {
                                o.Append("\x1b[").Append(code).Append('m');
                            }
                        }
                    }

                    if (cell.Fg != fg)
                    {
                        AppendColor(o, fg = cell.Fg, 38, trueColor);
                    }

                    if (cell.Bg != bg)
                    {
                        AppendColor(o, bg = cell.Bg, 48, trueColor);
                    }
                }

                o.Append(cell.Glyph);
                // Terminals disagree about the width of some glyphs, so the position is only trusted after plain ones.
                bool plain = cell.Glyph.Length == 1 && (cell.Glyph[0] < 0x300 || cell.Glyph[0] is >= '─' and < '☀' or >= '⠀' and < '⤀');
                (cursorX, cursorY) = plain ? (x + 1, y) : (-1, -1);
            }
        }

        if (o.Length > 0 || canvas.Cursor != null)
        {
            o.Append("\x1b[0m");
            if (canvas.Cursor is { } c)
            {
                o.Append("\x1b[").Append(c.y + 1).Append(';').Append(c.x + 1).Append("H\x1b[?25h");
            }
            else
            {
                o.Append("\x1b[?25l");
            }
        }

        return o.ToString();
    }

    private static void AppendColor(StringBuilder o, Rgb color, int code, bool trueColor)
    {
        if (color.IsDefault)
        {
            o.Append("\x1b[").Append(code + 1).Append('m');
        }
        else if (trueColor)
        {
            o.Append("\x1b[").Append(code).Append(";2;").Append(color.R).Append(';').Append(color.G).Append(';').Append(color.B).Append('m');
        }
        else
        {
            o.Append("\x1b[").Append(code).Append(";5;").Append(To256(color)).Append('m');
        }
    }

    private static int To256(Rgb c)
    {
        static int Level(int v) => v < 48 ? 0 : v < 115 ? 1 : (v - 35) / 40;
        static int Value(int level) => level == 0 ? 0 : 55 + (level * 40);
        int r = Level(c.R), g = Level(c.G), b = Level(c.B);
        int gray = Math.Clamp((((c.R + c.G + c.B) / 3) - 3) / 10, 0, 23), grayValue = 8 + (gray * 10);
        int Distance(int x, int y, int z) => ((x - c.R) * (x - c.R)) + ((y - c.G) * (y - c.G)) + ((z - c.B) * (z - c.B));
        return Distance(grayValue, grayValue, grayValue) < Distance(Value(r), Value(g), Value(b)) ? 232 + gray : 16 + (36 * r) + (6 * g) + b;
    }
}
