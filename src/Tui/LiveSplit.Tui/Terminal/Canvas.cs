using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;

namespace LiveSplit.Tui.Terminal;

[Flags]
public enum Style : byte { None = 0, Bold = 1, Dim = 2, Italic = 4, Underline = 8, Reverse = 16, Strike = 32 }

/// <summary>An opaque color, or the one the terminal uses by default.</summary>
public readonly record struct Rgb(int Value)
{
    public static readonly Rgb Default = new(-1);
    public Rgb(int r, int g, int b) : this((Math.Clamp(r, 0, 255) << 16) | (Math.Clamp(g, 0, 255) << 8) | Math.Clamp(b, 0, 255)) { }
    public bool IsDefault => Value < 0;
    public int R => (Value >> 16) & 255;
    public int G => (Value >> 8) & 255;
    public int B => Value & 255;

    /// <summary>What the terminal's own background looks like, used when something translucent is drawn on top.</summary>
    public static Rgb TerminalBackground { get; set; } = new(0, 0, 0);
    public static Rgb TerminalForeground { get; set; } = new(255, 255, 255);

    public Rgb Over(Rgb background, double alpha)
    {
        if (alpha <= 0)
        {
            return background;
        }

        if (alpha >= 1)
        {
            return this;
        }

        Rgb below = background.IsDefault ? TerminalBackground : background;
        return new Rgb(
            (int)Math.Round((R * alpha) + (below.R * (1 - alpha))),
            (int)Math.Round((G * alpha) + (below.G * (1 - alpha))),
            (int)Math.Round((B * alpha) + (below.B * (1 - alpha))));
    }

    public static Rgb Blend(Color color, Rgb background) => new Rgb(color.R, color.G, color.B).Over(background, color.A / 255.0);
    public static implicit operator Rgb(Color c) => new(c.R, c.G, c.B);
    public Color ToColor() => IsDefault ? Color.Transparent : Color.FromArgb(R, G, B);
    public double Luminance => ((0.2126 * R) + (0.7152 * G) + (0.0722 * B)) / 255;
}

public struct Cell
{
    /// <summary>A single grapheme. Null marks the second half of a wide one.</summary>
    public string Glyph;
    public Rgb Fg, Bg;
    public Style Style;
    public readonly bool Same(in Cell o) => Glyph == o.Glyph && Fg == o.Fg && Bg == o.Bg && Style == o.Style;
}

public enum Align { Left, Center, Right }

/// <summary>A grid of cells everything is drawn to. Views of it can be handed out, which clip and translate.</summary>
public sealed class Canvas
{
    private readonly Cell[] cells;
    private readonly int stride, rows, ox, oy;
    public int Width { get; }
    public int Height { get; }

    /// <summary>Where the text cursor should be, in absolute coordinates.</summary>
    public (int x, int y)? Cursor { get => root.cursor; private set => root.cursor = value; }
    private (int x, int y)? cursor;
    private readonly Canvas root;

    public Canvas(int width, int height)
    {
        Width = stride = Math.Max(1, width);
        Height = rows = Math.Max(1, height);
        cells = new Cell[stride * rows];
        root = this;
        Clear();
    }

    private Canvas(Canvas parent, int x, int y, int width, int height)
    {
        root = parent.root;
        cells = parent.cells;
        stride = parent.stride;
        rows = parent.rows;
        ox = parent.ox + x;
        oy = parent.oy + y;
        Width = Math.Max(0, Math.Min(width, parent.Width - x));
        Height = Math.Max(0, Math.Min(height, parent.Height - y));
    }

    public Canvas View(int x, int y, int width, int height) => new(this, x, y, width, height);
    public Rectangle Bounds => new(ox, oy, Width, Height);
    public ReadOnlySpan<Cell> Cells => cells;

    public ref Cell this[int x, int y] => ref cells[((oy + y) * stride) + ox + x];
    public bool Contains(int x, int y) => x >= 0 && y >= 0 && x < Width && y < Height && ox + x >= 0 && oy + y >= 0 && ox + x < stride && oy + y < rows;

    public void Clear() => Fill(0, 0, Width, Height, Rgb.Default);

    public void Fill(int x, int y, int width, int height, Rgb background)
    {
        for (int j = Math.Max(0, y); j < Math.Min(Height, y + height); j++)
        {
            for (int i = Math.Max(0, x); i < Math.Min(Width, x + width); i++)
            {
                if (Contains(i, j))
                {
                    this[i, j] = new Cell { Glyph = " ", Fg = Rgb.Default, Bg = background };
                }
            }
        }
    }

    public void Fill(Rgb background) => Fill(0, 0, Width, Height, background);

    /// <summary>Paints a brush over the background of what's already there.</summary>
    public void Paint(Brush brush, int x, int y, int width, int height)
    {
        for (int j = 0; j < height; j++)
        {
            for (int i = 0; i < width; i++)
            {
                if (Contains(x + i, y + j))
                {
                    Color c = brush.ColorAt(width < 2 ? 0 : (float)i / (width - 1), height < 2 ? 0.5f : (float)j / (height - 1));
                    ref Cell cell = ref this[x + i, y + j];
                    cell.Bg = Rgb.Blend(c, cell.Bg);
                }
            }
        }
    }

    public void Set(int x, int y, string glyph, Rgb fg, Rgb? bg = null, Style style = 0)
    {
        if (Contains(x, y))
        {
            ref Cell cell = ref this[x, y];
            cell.Glyph = glyph;
            cell.Fg = fg;
            cell.Bg = bg ?? cell.Bg;
            cell.Style = style;
        }
    }

    /// <summary>Writes a single line and returns how many columns it took.</summary>
    public int Text(int x, int y, string text, Rgb fg, Rgb? bg = null, Style style = 0, int maxWidth = int.MaxValue)
    {
        int start = x, end = Math.Min(Width, maxWidth > Width ? Width : x + maxWidth);
        foreach (string glyph in TextWidth.Graphemes(text))
        {
            int w = TextWidth.Of(glyph);
            if (w == 0)
            {
                continue;
            }

            if (x + w > end)
            {
                break;
            }

            Set(x, y, glyph, fg, bg, style);
            if (w == 2)
            {
                Set(x + 1, y, null, fg, bg, style);
            }

            x += w;
        }

        return x - start;
    }

    public void Text(int x, int y, int width, string text, Align align, Rgb fg, Rgb? bg = null, Style style = 0)
    {
        text = TextWidth.Fit(text, width);
        int w = TextWidth.Measure(text);
        Text(x + (align == Align.Left ? 0 : align == Align.Right ? width - w : (width - w) / 2), y, text, fg, bg, style, width);
    }

    public void HLine(int x, int y, int width, Rgb fg, string glyph = "─")
    {
        for (int i = 0; i < width; i++)
        {
            Set(x + i, y, glyph, fg);
        }
    }

    public void Box(int x, int y, int width, int height, Rgb fg, Rgb? bg = null)
    {
        for (int i = 1; i < width - 1; i++)
        {
            Set(x + i, y, "─", fg, bg);
            Set(x + i, y + height - 1, "─", fg, bg);
        }

        for (int j = 1; j < height - 1; j++)
        {
            Set(x, y + j, "│", fg, bg);
            Set(x + width - 1, y + j, "│", fg, bg);
        }

        Set(x, y, "╭", fg, bg);
        Set(x + width - 1, y, "╮", fg, bg);
        Set(x, y + height - 1, "╰", fg, bg);
        Set(x + width - 1, y + height - 1, "╯", fg, bg);
    }

    /// <summary>Fades everything towards the background, so a dialog on top stands out.</summary>
    public void Dim(double amount, Rgb? towards = null)
    {
        Rgb backdrop = towards ?? Rgb.TerminalBackground;
        for (int i = 0; i < cells.Length; i++)
        {
            ref Cell c = ref cells[i];
            c.Fg = (c.Fg.IsDefault ? Rgb.TerminalForeground : c.Fg).Over(backdrop, 1 - amount);
            if (!c.Bg.IsDefault)
            {
                c.Bg = c.Bg.Over(backdrop, 1 - amount);
            }
        }
    }

    public void PlaceCursor(int x, int y)
    {
        if (Contains(x, y))
        {
            Cursor = (ox + x, oy + y);
        }
    }

    public void HideCursor() => Cursor = null;
}

public static class TextWidth
{
    public static IEnumerable<string> Graphemes(string text)
    {
        if (string.IsNullOrEmpty(text))
        {
            yield break;
        }

        TextElementEnumerator e = StringInfo.GetTextElementEnumerator(text);
        while (e.MoveNext())
        {
            string s = e.GetTextElement();
            // Control characters would wreck the screen. File and split names may contain anything.
            if (!char.IsControl(s[0]))
            {
                yield return s;
            }
        }
    }

    public static int Of(string glyph)
    {
        if (glyph.Length == 1 && glyph[0] < 0x300)
        {
            return 1;
        }

        int c = char.ConvertToUtf32(glyph, 0) is var v ? v : 0;
        UnicodeCategory category = CharUnicodeInfo.GetUnicodeCategory(c);
        if (category is UnicodeCategory.NonSpacingMark or UnicodeCategory.EnclosingMark or UnicodeCategory.Format)
        {
            return 0;
        }

        bool wide = c is (>= 0x1100 and <= 0x115F) or (>= 0x2E80 and <= 0x303E) or (>= 0x3041 and <= 0xA4CF) or (>= 0xAC00 and <= 0xD7A3)
            or (>= 0xF900 and <= 0xFAFF) or (>= 0xFE30 and <= 0xFE6F) or (>= 0xFF00 and <= 0xFF60) or (>= 0xFFE0 and <= 0xFFE6)
            or (>= 0x1F300 and <= 0x1F64F) or (>= 0x1F680 and <= 0x1F6FF) or (>= 0x1F900 and <= 0x1FAFF) or (>= 0x20000 and <= 0x3FFFD)
            or 0x231A or 0x231B or 0x23E9 or 0x23EA or 0x23EB or 0x23EC or 0x23F0 or 0x23F3 or 0x2705 or 0x274C or 0x2728 or 0x2B50;
        return wide || glyph.Contains('️') ? 2 : 1;
    }

    public static int Measure(string text)
    {
        int w = 0;
        foreach (string g in Graphemes(text))
        {
            w += Of(g);
        }

        return w;
    }

    public static string Fit(string text, int width)
    {
        text ??= "";
        if (width <= 0)
        {
            return "";
        }

        if (Measure(text) <= width)
        {
            return text;
        }

        int w = 0;
        var result = new System.Text.StringBuilder();
        foreach (string g in Graphemes(text))
        {
            int next = Of(g);
            if (w + next > width - 1)
            {
                break;
            }

            result.Append(g);
            w += next;
        }

        return result.ToString().TrimEnd() + "…";
    }

    public static string Pad(string text, int width)
    {
        text = Fit(text, width);
        return text + new string(' ', Math.Max(0, width - Measure(text)));
    }

    public static List<string> Wrap(string text, int width)
    {
        var lines = new List<string>();
        foreach (string paragraph in (text ?? "").Replace("\r", "").Split('\n'))
        {
            string line = "";
            foreach (string word in paragraph.Split(' '))
            {
                string rest = word;
                if (line.Length > 0 && Measure(line) + 1 + Measure(rest) > width)
                {
                    lines.Add(line);
                    line = "";
                }

                while (Measure(rest) > width)
                {
                    int take = Math.Min(width, rest.Length);
                    lines.Add(rest[..take]);
                    rest = rest[take..];
                }

                line = line.Length == 0 ? rest : line + " " + rest;
            }

            lines.Add(line);
        }

        return lines;
    }
}
