using LiveSplit.Tui.Terminal;
using System;
using System.Drawing;
using System.Runtime.CompilerServices;

namespace LiveSplit.Tui.Rendering;

/// <summary>Shows images with quadrant blocks: every cell gets the two colors and the pattern that match four pixels best.</summary>
public static class ImageView
{
    private static readonly string[] Quadrants = [" ", "▘", "▝", "▀", "▖", "▌", "▞", "▛", "▗", "▚", "▐", "▜", "▄", "▙", "▟", "█"];
    private static readonly ConditionalWeakTable<Image, Cached> cache = [];

    private sealed class Cached
    {
        public Size Size;
        public (float r, float g, float b, float a)[] Pixels;
    }

    /// <summary>Scales down by averaging, which is what keeps tiny icons recognizable.</summary>
    private static (float r, float g, float b, float a)[] Scale(Image image, int width, int height)
    {
        Cached cached = cache.GetOrCreateValue(image);
        if (cached.Size == new Size(width, height))
        {
            return cached.Pixels;
        }

        byte[] source = image.Rgba;
        // Cells are twice as high as wide, and there are two pixels in both directions, so pixels are 1:2.
        double scale = Math.Min((double)width / image.Width, height * 2.0 / image.Height);
        double w = image.Width * scale, h = image.Height * scale / 2, ox = (width - w) / 2, oy = (height - h) / 2;
        var pixels = new (float, float, float, float)[width * height];
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                double x0 = (x - ox) / w * image.Width, x1 = (x + 1 - ox) / w * image.Width, y0 = (y - oy) / h * image.Height, y1 = (y + 1 - oy) / h * image.Height;
                int fromX = Math.Max(0, (int)x0), toX = Math.Min(image.Width, Math.Max((int)x0 + 1, (int)Math.Ceiling(x1)));
                int fromY = Math.Max(0, (int)y0), toY = Math.Min(image.Height, Math.Max((int)y0 + 1, (int)Math.Ceiling(y1)));
                float r = 0, g = 0, b = 0, a = 0;
                int count = 0;
                if (x1 > 0 && y1 > 0)
                {
                    for (int j = fromY; j < toY; j++)
                    {
                        for (int i = fromX; i < toX; i++)
                        {
                            int p = ((j * image.Width) + i) * 4;
                            float alpha = source[p + 3] / 255f;
                            r += source[p] * alpha;
                            g += source[p + 1] * alpha;
                            b += source[p + 2] * alpha;
                            a += alpha;
                            count++;
                        }
                    }
                }

                pixels[(y * width) + x] = count == 0 || a == 0 ? default : (r / a, g / a, b / a, a / count);
            }
        }

        cached.Size = new Size(width, height);
        cached.Pixels = pixels;
        return pixels;
    }

    public static void Draw(Canvas canvas, Image image, int x, int y, int columns, int rows)
    {
        if (columns < 1 || rows < 1 || !image.IsDecodable)
        {
            return;
        }

        var pixels = Scale(image, columns * 2, rows * 2);
        Span<Rgb> four = stackalloc Rgb[4];
        for (int j = 0; j < rows; j++)
        {
            for (int i = 0; i < columns; i++)
            {
                if (!canvas.Contains(x + i, y + j))
                {
                    continue;
                }

                Rgb background = canvas[x + i, y + j].Bg;
                bool any = false;
                for (int k = 0; k < 4; k++)
                {
                    var (r, g, b, a) = pixels[(((j * 2) + (k / 2)) * columns * 2) + (i * 2) + (k % 2)];
                    any |= a > 0.03f;
                    four[k] = new Rgb((int)r, (int)g, (int)b).Over(background.IsDefault ? Rgb.TerminalBackground : background, a);
                }

                if (any)
                {
                    (string glyph, Rgb fg, Rgb bg) = Match(four);
                    canvas.Set(x + i, y + j, glyph, fg, bg);
                }
            }
        }
    }

    private static (string, Rgb, Rgb) Match(ReadOnlySpan<Rgb> p)
    {
        double best = double.MaxValue;
        (string, Rgb, Rgb) result = default;
        for (int mask = 1; mask < 9; mask++)
        {
            // Every pattern has an inverse, so half of them are enough. The last round is a single color.
            int m = mask == 8 ? 15 : mask;
            Rgb on = Average(p, m), off = m == 15 ? on : Average(p, 15 - m);
            double error = 0;
            for (int k = 0; k < 4; k++)
            {
                Rgb c = (m >> k & 1) != 0 ? on : off;
                error += Math.Pow(c.R - p[k].R, 2) + Math.Pow(c.G - p[k].G, 2) + Math.Pow(c.B - p[k].B, 2);
            }

            if (error < best)
            {
                best = error;
                result = (Quadrants[m], on, off);
            }
        }

        return result;
    }

    private static Rgb Average(ReadOnlySpan<Rgb> p, int mask)
    {
        int r = 0, g = 0, b = 0, n = 0;
        for (int k = 0; k < 4; k++)
        {
            if ((mask >> k & 1) != 0)
            {
                r += p[k].R;
                g += p[k].G;
                b += p[k].B;
                n++;
            }
        }

        return n == 0 ? default : new Rgb(r / n, g / n, b / n);
    }

    /// <summary>Tints the background of an area with an image, leaving whatever is written on it readable.</summary>
    public static void DrawBackground(Canvas canvas, Image image, float opacity)
    {
        if (!image.IsDecodable)
        {
            return;
        }

        byte[] source = image.Rgba;
        double scale = Math.Max((double)canvas.Width / image.Width, canvas.Height * 2.0 / image.Height);
        for (int y = 0; y < canvas.Height; y++)
        {
            for (int x = 0; x < canvas.Width; x++)
            {
                int sx = Math.Clamp((int)(((x + 0.5 - (canvas.Width / 2.0)) / scale) + (image.Width / 2.0)), 0, image.Width - 1);
                int sy = Math.Clamp((int)(((((y + 0.5) * 2) - canvas.Height) / scale) + (image.Height / 2.0)), 0, image.Height - 1);
                int p = ((sy * image.Width) + sx) * 4;
                ref Cell cell = ref canvas[x, y];
                cell.Bg = new Rgb(source[p], source[p + 1], source[p + 2]).Over(cell.Bg, source[p + 3] / 255.0 * opacity);
            }
        }
    }
}
