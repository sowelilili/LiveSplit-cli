using LiveSplit.Tui.Terminal;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;

namespace LiveSplit.Tui.Rendering;

/// <summary>
/// Turns cells into an image, for sharing. A program can't see what the terminal looks like, so it uses its own font:
/// an atlas of JetBrains Mono, which is licensed under the SIL Open Font License 1.1.
/// </summary>
public static class ScreenshotRenderer
{
    private const int W = 14, H = 28;
    private static readonly Dictionary<string, int> index = [];
    private static readonly byte[] atlas;
    private static readonly int atlasWidth;

    static ScreenshotRenderer()
    {
        var assembly = typeof(ScreenshotRenderer).Assembly;
        using var reader = new StreamReader(assembly.GetManifestResourceStream("ScreenshotFont.txt"));
        string glyphs = reader.ReadToEnd();
        for (int i = 0; i < glyphs.Length; i++)
        {
            index.TryAdd(glyphs[i].ToString(), i);
        }

        using Stream stream = assembly.GetManifestResourceStream("ScreenshotFont.png");
        var image = Image.FromStream(stream);
        atlas = image.Rgba;
        atlasWidth = image.Width;
    }

    public static Bitmap Render(Canvas canvas)
    {
        int width = canvas.Width * W, height = canvas.Height * H;
        byte[] pixels = new byte[width * height * 4];
        for (int y = 0; y < canvas.Height; y++)
        {
            for (int x = 0; x < canvas.Width; x++)
            {
                Cell cell = canvas[x, y];
                Rgb bg = cell.Bg.IsDefault ? Rgb.TerminalBackground : cell.Bg, fg = cell.Fg.IsDefault ? Rgb.TerminalForeground : cell.Fg;
                if (cell.Style.HasFlag(Style.Reverse))
                {
                    (fg, bg) = (bg, fg);
                }

                if (cell.Style.HasFlag(Style.Dim))
                {
                    fg = fg.Over(bg, 0.6);
                }

                Func<int, int, float> coverage = Coverage(cell.Glyph ?? " ", cell.Style.HasFlag(Style.Bold));
                for (int j = 0; j < H; j++)
                {
                    for (int i = 0; i < W; i++)
                    {
                        Rgb c = fg.Over(bg, coverage(i, j));
                        int p = ((((y * H) + j) * width) + (x * W) + i) * 4;
                        (pixels[p], pixels[p + 1], pixels[p + 2], pixels[p + 3]) = ((byte)c.R, (byte)c.G, (byte)c.B, 255);
                    }
                }
            }
        }

        return new Bitmap(pixels, width, height);
    }

    private static Func<int, int, float> Coverage(string glyph, bool bold)
    {
        char c = glyph[0];
        if (glyph.Length == 2 && char.ConvertToUtf32(glyph, 0) is >= 0x1FB00 and <= 0x1FB3B and int sextant)
        {
            // Six dots, row by row. The ones that existed before Unicode 13 are left out.
            int bits = sextant - 0x1FB00 + 1;
            bits += bits >= 21 ? 1 : 0;
            bits += bits >= 42 ? 1 : 0;
            return (i, j) => ((bits >> ((j * 3 / H * 2) + (i * 2 / W))) & 1) != 0 ? 1 : 0;
        }

        if (c is >= '⠀' and <= '⣿')
        {
            int pattern = c - 0x2800;
            return (i, j) =>
            {
                int dx = i / (W / 2), dy = Math.Min(3, j / (H / 4));
                int bit = dy == 3 ? 0x40 << dx : 1 << (dy + (dx * 3));
                float ox = (i % (W / 2)) - 3, oy = (j % (H / 4)) - 3;
                return (pattern & bit) != 0 ? Math.Clamp(3f - MathF.Sqrt((ox * ox) + (oy * oy)), 0, 1) : 0;
            };
        }

        const int mx = W / 2, my = H / 2;
        const float radius = 6;
        switch (c)
        {
            case ' ': return (_, _) => 0;
            case '█': return (_, _) => 1;
            case '▀': return (_, j) => j < my ? 1 : 0;
            case '▄': return (_, j) => j >= my ? 1 : 0;
            case '▐': return (i, _) => i >= mx ? 1 : 0;
            case >= '▁' and <= '▇': return (_, j) => j >= H - (H * (c - 0x2580) / 8) ? 1 : 0;
            case >= '▉' and <= '▏': return (i, _) => i < W * (0x2590 - c) / 8 ? 1 : 0;
            case '▘': return (i, j) => i < mx && j < my ? 1 : 0;
            case '▝': return (i, j) => i >= mx && j < my ? 1 : 0;
            case '▖': return (i, j) => i < mx && j >= my ? 1 : 0;
            case '▗': return (i, j) => i >= mx && j >= my ? 1 : 0;
            case '▚': return (i, j) => (i < mx) == (j < my) ? 1 : 0;
            case '▞': return (i, j) => (i < mx) != (j < my) ? 1 : 0;
            case '▛': return (i, j) => i < mx || j < my ? 1 : 0;
            case '▜': return (i, j) => i >= mx || j < my ? 1 : 0;
            case '▙': return (i, j) => i < mx || j >= my ? 1 : 0;
            case '▟': return (i, j) => i >= mx || j >= my ? 1 : 0;
            case '─': return (_, j) => j is my or my - 1 ? 1 : 0;
            case '━': return (_, j) => Math.Abs(j - my + 0.5f) < 2.5f ? 1 : 0;
            case '│': return (i, _) => i is mx or mx - 1 ? 1 : 0;
            case '┃': return (i, _) => Math.Abs(i - mx + 0.5f) < 2.5f ? 1 : 0;
            case '╭' or '╮' or '╰' or '╯':
                bool right = c is '╭' or '╰', down = c is '╭' or '╮';
                return (i, j) =>
                {
                    float x = right ? i - mx + 0.5f : mx - i - 0.5f, y = down ? j - my + 0.5f : my - j - 0.5f;
                    if (x > radius || y > radius)
                    {
                        return (x > radius && Math.Abs(y) < 1) || (y > radius && Math.Abs(x) < 1) ? 1 : 0;
                    }

                    float distance = MathF.Sqrt(((x - radius) * (x - radius)) + ((y - radius) * (y - radius)));
                    return Math.Clamp(1.5f - Math.Abs(distance - radius), 0, 1);
                };
        }

        if (!index.TryGetValue(glyph, out int at))
        {
            return (i, j) => i > 1 && i < W - 2 && j > 6 && j < 22 && (i < 4 || i > W - 5 || j < 9 || j > 18) ? 0.5f : 0;
        }

        int perRow = atlasWidth / W, left = at % perRow * W, top = at / perRow * H;
        float Sample(int i, int j) => i < 0 ? 0 : atlas[((((top + j) * atlasWidth) + left + i) * 4)] / 255f;
        return bold ? (i, j) => Math.Min(1, Sample(i, j) + (Sample(i - 1, j) * 0.6f)) : Sample;
    }
}
