using LiveSplit.Tui.Terminal;
using System;
using System.Drawing;

namespace LiveSplit.Tui.Rendering;

/// <summary>Draws times with large digits. The glyphs are constructed, so they work at any size.</summary>
public static class BigText
{
    // Segments of a seven segment display: top, top left, top right, middle, bottom left, bottom right, bottom.
    private static readonly string[] Digits = ["1110111", "0010010", "1011101", "1011011", "0111010", "1101011", "1101111", "1010010", "1111111", "1111011"];

    private readonly record struct Metrics(int Height, int Width, int Stroke)
    {
        public int Advance(char c) => (c switch
        {
            >= '0' and <= '9' => Width,
            ':' or '.' or ',' => Stroke,
            '-' or '−' or '+' => Math.Max(2, Width - 1),
            _ => Width
        }) + Stroke;
    }

    private static Metrics For(int height) => height switch
    {
        <= 5 => new(5, 3, 1),
        <= 7 => new(height, 4, 1),
        <= 9 => new(height, 6, 2),
        <= 13 => new(height, 7, 2),
        _ => new(height, height * 6 / 10, Math.Max(2, height / 6))
    };

    public static int Measure(string text, int height)
    {
        Metrics m = For(height);
        int width = 0;
        foreach (char c in text)
        {
            width += m.Advance(c);
        }

        return width;
    }

    /// <summary>
    /// Draws with two pixels per cell vertically.
    /// </summary>
    /// <param name="bottom">The pixel row the text stands on, exclusive.</param>
    public static void Draw(Canvas canvas, int x, int bottom, string text, int height, Brush brush)
    {
        Metrics m = For(height);
        int top = bottom - m.Height;
        foreach (char c in text)
        {
            for (int j = 0; j < m.Height; j++)
            {
                Color color = brush.ColorAt(0, m.Height < 2 ? 0 : (float)j / (m.Height - 1));
                for (int i = 0; i < m.Width; i++)
                {
                    if (IsSet(c, i, j, m))
                    {
                        Pixel(canvas, x + i, top + j, color);
                    }
                }
            }

            x += m.Advance(c);
        }
    }

    private static bool IsSet(char c, int x, int y, Metrics m)
    {
        int s = m.Stroke, w = m.Width, h = m.Height, half = (h - s) / 2;
        // Horizontal strokes look twice as heavy when they are as thick as vertical ones at small sizes.
        int hs = Math.Max(1, h <= 9 ? 1 : s - (h < 14 ? 1 : 0));
        if (hs != s)
        {
            half = (h - hs) / 2;
        }

        switch (c)
        {
            case >= '0' and <= '9':
                string d = Digits[c - '0'];
                bool upper = y < half + hs, lower = y >= half;
                bool corner = s > 1 && h >= 8 && ((x == 0 || x == w - 1) && (y == 0 || y == h - 1));
                if (corner && c != '1' && c != '7' && c != '4')
                {
                    return false;
                }

                return (d[0] == '1' && y < hs)
                    || (d[3] == '1' && y >= half && y < half + hs)
                    || (d[6] == '1' && y >= h - hs)
                    || (d[1] == '1' && x < s && upper)
                    || (d[2] == '1' && x >= w - s && upper)
                    || (d[4] == '1' && x < s && lower)
                    || (d[5] == '1' && x >= w - s && lower);
            case '.' or ',':
                return x < s && y >= h - Math.Max(1, Math.Min(s, h / 5));
            case ':':
                int dot = Math.Max(1, Math.Min(s, h / 5));
                return x < s && ((y >= h / 4 && y < (h / 4) + dot) || (y >= h - (h / 4) - dot && y < h - (h / 4)));
            case '-' or '−':
                return x < Math.Max(2, w - 1) && y >= half && y < half + hs;
            case '+':
                int cw = Math.Max(2, w - 1);
                return (x < cw && y >= half && y < half + hs) || (x >= (cw - s) / 2 && x < ((cw - s) / 2) + s && Math.Abs(y - half) <= h / 4);
            default:
                return false;
        }
    }

    /// <summary>Sets one half of a cell while keeping the other.</summary>
    public static void Pixel(Canvas canvas, int x, int y, Color color)
    {
        if (y < 0 || !canvas.Contains(x, y / 2))
        {
            return;
        }

        ref Cell cell = ref canvas[x, y / 2];
        bool upper = y % 2 == 0;
        Rgb value = Rgb.Blend(color, cell.Bg);
        if (cell.Glyph is "▀" or "▄" && cell.Glyph == (upper ? "▄" : "▀"))
        {
            // The other half is taken already, so this one has to become the background.
            if (value == cell.Fg)
            {
                cell.Glyph = "█";
            }
            else
            {
                cell.Bg = value;
            }
        }
        else
        {
            cell.Glyph = upper ? "▀" : "▄";
            cell.Fg = value;
            cell.Style = 0;
        }
    }
}
