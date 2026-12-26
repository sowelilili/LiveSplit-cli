using LiveSplit.Tui.Terminal;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;

namespace LiveSplit.Tui.Rendering;

/// <summary>
/// Receives what a component draws, and turns it into cells. Areas become half blocks and lines braille patterns, which
/// have eight dots per cell. This is how the graph is shown, along with any component that has no view of its own.
/// </summary>
public sealed class RasterSink(int columns, int rows, float width, float height) : IGraphicsSink
{
    private readonly int w = columns * 2, h = rows * 4;
    private readonly (float r, float g, float b, float a)[] fill = new (float, float, float, float)[columns * 2 * rows * 4];
    private readonly Color?[] dots = new Color?[columns * 2 * rows * 4];
    private readonly List<(string text, Rgb color, RectangleF rect, StringFormat format)> texts = [];

    /// <summary>Brushes that covered everything.</summary>
    public List<Brush> Backgrounds { get; } = [];

    private PointF Map(PointF p) => new(p.X / width * w, p.Y / height * h);

    private void Blend(int x, int y, Color c)
    {
        if (x < 0 || y < 0 || x >= w || y >= h || c.A == 0)
        {
            return;
        }

        ref var p = ref fill[(y * w) + x];
        float a = c.A / 255f, below = p.a * (1 - a), total = a + below;
        p = (((c.R * a) + (p.r * below)) / total, ((c.G * a) + (p.g * below)) / total, ((c.B * a) + (p.b * below)) / total, total);
    }

    public void FillRectangle(Brush brush, RectangleF rect)
    {
        if (rect.Width >= width * 0.95f && rect.Height >= height * 0.9f)
        {
            Backgrounds.Add((Brush)brush.Clone());
        }

        PointF a = Map(rect.Location), b = Map(new PointF(rect.Right, rect.Bottom));
        int x0 = (int)MathF.Round(a.X), x1 = (int)MathF.Round(b.X), y0 = (int)MathF.Round(a.Y), y1 = (int)MathF.Round(b.Y);
        for (int y = Math.Max(0, y0); y < Math.Min(h, y1); y++)
        {
            for (int x = Math.Max(0, x0); x < Math.Min(w, x1); x++)
            {
                Blend(x, y, brush.ColorAt((float)(x - x0) / Math.Max(1, x1 - x0 - 1), (float)(y - y0) / Math.Max(1, y1 - y0 - 1)));
            }
        }
    }

    public void FillPolygon(Brush brush, PointF[] points)
    {
        PointF[] p = [.. points.Select(Map)];
        for (int y = 0; y < h; y++)
        {
            float cy = y + 0.5f;
            var crossings = new List<float>();
            for (int i = 0; i < p.Length; i++)
            {
                PointF a = p[i], b = p[(i + 1) % p.Length];
                if ((a.Y <= cy) != (b.Y <= cy))
                {
                    crossings.Add(a.X + ((cy - a.Y) / (b.Y - a.Y) * (b.X - a.X)));
                }
            }

            crossings.Sort();
            for (int i = 0; i + 1 < crossings.Count; i += 2)
            {
                for (int x = Math.Max(0, (int)MathF.Round(crossings[i])); x < Math.Min(w, (int)MathF.Round(crossings[i + 1])); x++)
                {
                    Blend(x, y, brush.ColorAt(0, 0));
                }
            }
        }
    }

    private void Dot(int x, int y, Color c)
    {
        if (x >= 0 && y >= 0 && x < w && y < h)
        {
            dots[(y * w) + x] = c;
        }
    }

    // Shadows are translucent. They'd only smear at this resolution.
    private static bool IsShadow(Color c) => c.A < 180;

    public void FillEllipse(Brush brush, RectangleF rect)
    {
        Color c = brush.ColorAt(0.5f, 0.5f);
        if (IsShadow(c))
        {
            return;
        }

        PointF center = Map(new PointF(rect.X + (rect.Width / 2), rect.Y + (rect.Height / 2)));
        int x = (int)MathF.Round(center.X - 1), y = (int)MathF.Round(center.Y - 1);
        x = Math.Clamp(x, 0, w - 2);
        for (int i = 0; i < 4; i++)
        {
            Dot(x + (i % 2), y + (i / 2), c);
        }
    }

    public void DrawLine(Pen pen, PointF from, PointF to)
    {
        PointF a = Map(from), b = Map(to);
        bool grid = (from.X == to.X && Math.Abs(from.Y - to.Y) >= height * 0.95f) || (from.Y == to.Y && Math.Abs(from.X - to.X) >= width * 0.95f);
        if (!grid && IsShadow(pen.Color))
        {
            return;
        }

        int steps = (int)Math.Max(Math.Abs(b.X - a.X), Math.Abs(b.Y - a.Y)) + 1;
        for (int i = 0; i <= steps; i++)
        {
            float t = (float)i / steps;
            int x = Math.Clamp((int)(a.X + ((b.X - a.X) * t)), 0, w - 1), y = Math.Clamp((int)(a.Y + ((b.Y - a.Y) * t)), 0, h - 1);
            if (grid)
            {
                Blend(x, y, Color.FromArgb(pen.Color.A / 2, pen.Color));
            }
            else
            {
                Dot(x, y, pen.Color);
            }
        }
    }

    public void DrawImage(Image image, RectangleF rect) => images.Add((image, rect));
    private readonly List<(Image image, RectangleF rect)> images = [];

    public void DrawString(string text, Font font, Brush brush, RectangleF rect, StringFormat format)
    {
        Color c = brush.ColorAt(0.5f, 0.3f);
        if (!IsShadow(c))
        {
            texts.Add((text, c, rect, new StringFormat(format)));
        }
    }

    public void DrawTo(Canvas canvas, bool withText)
    {
        for (int y = 0; y < rows; y++)
        {
            for (int x = 0; x < columns; x++)
            {
                if (!canvas.Contains(x, y))
                {
                    continue;
                }

                ref Cell cell = ref canvas[x, y];
                Rgb upper = Average(x, y, 0, cell.Bg), lower = Average(x, y, 2, cell.Bg);
                int pattern = 0;
                Color? color = null;
                for (int i = 0; i < 8; i++)
                {
                    int dx = i % 2, dy = i / 2;
                    if (dots[(((y * 4) + dy) * w) + (x * 2) + dx] is { } c)
                    {
                        pattern |= dy == 3 ? 0x40 << dx : 1 << (dy + (dx * 3));
                        color = c;
                    }
                }

                cell.Style = 0;
                if (pattern != 0)
                {
                    cell.Glyph = ((char)(0x2800 + pattern)).ToString();
                    cell.Fg = color.Value;
                    cell.Bg = upper.IsDefault && lower.IsDefault ? Rgb.Default : lower.Over(upper, 0.5);
                }
                else if (upper == lower)
                {
                    (cell.Glyph, cell.Bg) = (" ", upper);
                }
                else
                {
                    (cell.Glyph, cell.Fg, cell.Bg) = ("▀", upper.IsDefault ? Rgb.TerminalBackground : upper, lower.IsDefault ? Rgb.TerminalBackground : lower);
                }
            }
        }

        if (!withText)
        {
            return;
        }

        foreach ((Image image, RectangleF rect) in images)
        {
            ImageView.Draw(canvas, image, (int)(rect.X / width * columns), (int)(rect.Y / height * rows), Math.Max(1, (int)(rect.Width / width * columns)), Math.Max(1, (int)MathF.Round(rect.Height / height * rows)));
        }

        foreach ((string text, Rgb color, RectangleF rect, StringFormat format) in texts)
        {
            float textWidth = text.Length * Graphics.CellWidth;
            float x = format.Alignment switch
            {
                StringAlignment.Far => rect.Right - textWidth,
                StringAlignment.Center => rect.X + ((rect.Width - textWidth) / 2),
                _ => rect.X
            };
            float bottom = Math.Min(rect.Bottom, height);
            float y = format.LineAlignment switch
            {
                StringAlignment.Far => bottom - 1,
                StringAlignment.Center => (rect.Y + bottom) / 2,
                _ => rect.Y + 1
            };
            canvas.Text((int)MathF.Round(x / Graphics.CellWidth), Math.Clamp((int)(y / height * rows), 0, rows - 1), text, color);
        }
    }

    private Rgb Average(int x, int y, int from, Rgb background)
    {
        float r = 0, g = 0, b = 0, a = 0;
        for (int i = 0; i < 4; i++)
        {
            var p = fill[(((y * 4) + from + (i / 2)) * w) + (x * 2) + (i % 2)];
            r += p.r * p.a;
            g += p.g * p.a;
            b += p.b * p.a;
            a += p.a;
        }

        return a < 0.01f ? background : new Rgb((int)(r / a), (int)(g / a), (int)(b / a)).Over(background, a / 4);
    }
}
