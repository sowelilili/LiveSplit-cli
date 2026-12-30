using SkiaSharp;
using System.Collections.Generic;
using System.Drawing;
using System.Text;

namespace System.Windows.Forms
{
    internal static class Theme
    {
        public static readonly Color Border = Color.FromArgb(172, 172, 172), BorderHot = Color.FromArgb(0, 120, 215), Button = Color.FromArgb(225, 225, 225), ButtonHot = Color.FromArgb(229, 241, 251),
            ButtonDown = Color.FromArgb(204, 228, 247), Accent = Color.FromArgb(0, 120, 215), Disabled = Color.FromArgb(131, 131, 131), Menu = Color.FromArgb(242, 242, 242), MenuHot = Color.FromArgb(197, 220, 242);
    }

    /// <summary>Text for user interface controls. Uses whole pixel advances like GDI, which MeasureText exposes to layouts.</summary>
    public static class TextRenderer
    {
        private readonly record struct RunKey(FontFace Face, int Size, bool Embolden);
        private static readonly Dictionary<RunKey, SKFont> fonts = [];

        private static SKFont Get(FontFace face, int size)
        {
            var key = new RunKey(face, size, face.FakeBold);
            if (!fonts.TryGetValue(key, out SKFont f))
            {
                f = face.CreateFont(size);
                f.Hinting = SKFontHinting.Slight;
                fonts[key] = f;
            }
            return f;
        }

        private static int Advance(FontFace face, ushort glyph, int size) => (int)MathF.Round(face.Advance(glyph) * size / face.EmHeight, MidpointRounding.AwayFromZero);

        internal static int LineWidth(string s, Font font)
        {
            int size = font.GdiPixelSize, w = 0;
            FontFace main = font.Face;
            foreach (Rune r in s.EnumerateRunes())
            {
                if (r.Value < 32) { if (r.Value == '\t') w += 8 * Advance(main, main.Lookup(' ').glyph, size); continue; }
                (FontFace face, ushort g) = main.Lookup(r.Value);
                w += Advance(face, g, size);
            }
            return w;
        }

        internal static int LineHeight(Font font) { FontFace f = font.Face; return (int)MathF.Ceiling(font.GdiPixelSize * (float)(f.Ascent + f.Descent) / f.EmHeight); }
        private static int Ascent(Font font) { FontFace f = font.Face; return (int)MathF.Round(font.GdiPixelSize * (float)f.Ascent / f.EmHeight); }

        internal static string StripMnemonic(string s)
        {
            if (!s.Contains('&')) return s;
            var b = new StringBuilder();
            for (int i = 0; i < s.Length; i++) { if (s[i] == '&' && i + 1 < s.Length) i++; else if (s[i] == '&') continue; b.Append(s[i]); }
            return b.ToString();
        }

        internal static List<string> Lines(string text, Font font, int width, bool wrap)
        {
            var lines = new List<string>();
            foreach (string p in text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n'))
            {
                if (!wrap || width <= 0 || LineWidth(p, font) <= width) { lines.Add(p); continue; }
                int start = 0;
                while (start < p.Length)
                {
                    int end = start, space = -1, w = 0;
                    while (end < p.Length)
                    {
                        if (p[end] == ' ') space = end;
                        w += LineWidth(p[end].ToString(), font);
                        if (w > width && p[end] != ' ' && end > start) break;
                        end++;
                    }
                    if (end < p.Length && space > start) end = space + 1;
                    lines.Add(p[start..end]);
                    start = end;
                }
            }
            return lines;
        }

        public static Size MeasureText(string text, Font font) => MeasureText(text, font, Size.Empty, TextFormatFlags.Default);
        public static Size MeasureText(string text, Font font, Size proposed) => MeasureText(text, font, proposed, TextFormatFlags.Default);
        public static Size MeasureText(Graphics g, string text, Font font) => MeasureText(text, font);
        public static Size MeasureText(Graphics g, string text, Font font, Size proposed, TextFormatFlags flags) => MeasureText(text, font, proposed, flags);
        public static Size MeasureText(string text, Font font, Size proposed, TextFormatFlags flags)
        {
            if (string.IsNullOrEmpty(text) || font == null) return Size.Empty;
            // GDI pads a string by about a third of an em unless told not to.
            int pad = (flags & TextFormatFlags.NoPadding) != 0 ? 0 : (int)MathF.Ceiling(font.GdiPixelSize / 6f * 2.5f);
            bool wrap = (flags & TextFormatFlags.WordBreak) != 0 && proposed.Width > 0;
            List<string> lines = Lines(text, font, proposed.Width - pad, wrap);
            int w = 0;
            foreach (string l in lines) w = Math.Max(w, LineWidth(wrap ? l.TrimEnd() : l, font));
            return new Size(w + pad, lines.Count * LineHeight(font));
        }

        public static void DrawText(Graphics g, string text, Font font, Point p, Color color) => DrawText(g, text, font, new Rectangle(p, new Size(int.MaxValue / 2, 1000)), color, TextFormatFlags.Default);
        public static void DrawText(Graphics g, string text, Font font, Rectangle r, Color color) => DrawText(g, text, font, r, color, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        public static void DrawText(Graphics g, string text, Font font, Rectangle r, Color color, TextFormatFlags flags)
        {
            if (string.IsNullOrEmpty(text) || r.Width <= 0) return;
            List<string> lines = Lines(text, font, r.Width, (flags & TextFormatFlags.WordBreak) != 0);
            int lh = LineHeight(font), total = lh * lines.Count;
            int y = (flags & TextFormatFlags.VerticalCenter) != 0 ? r.Y + ((r.Height - total) / 2) : (flags & TextFormatFlags.Bottom) != 0 ? r.Bottom - total : r.Y;
            foreach (string l in lines)
            {
                string line = l;
                int w = LineWidth(line, font);
                if (w > r.Width && (flags & (TextFormatFlags.EndEllipsis | TextFormatFlags.WordEllipsis)) != 0)
                {
                    while (line.Length > 0 && LineWidth(line + "…", font) > r.Width) line = line[..^1];
                    line += "…";
                    w = LineWidth(line, font);
                }
                int x = (flags & TextFormatFlags.HorizontalCenter) != 0 ? r.X + ((r.Width - w) / 2) : (flags & TextFormatFlags.Right) != 0 ? r.Right - w : r.X;
                DrawLine(g, line, font, x, y, color);
                y += lh;
            }
        }

        internal static void DrawLine(Graphics g, string s, Font font, int x, int y, Color color)
        {
            if (color.A == 0) return;
            int size = font.GdiPixelSize, baseline = y + Ascent(font), start = x;
            FontFace main = font.Face;
            SKFont current = null;
            var glyphs = new List<ushort>();
            var points = new List<SKPoint>();
            using var paint = new SKPaint { Color = color.ToSK(), IsAntialias = true };
            SKMatrix m = g.TextMatrix();
            g.Canvas.SetMatrix(in m);
            void Flush()
            {
                if (glyphs.Count == 0) return;
                using var b = new SKTextBlobBuilder();
                b.AddPositionedRun([.. glyphs], current, [.. points]);
                using SKTextBlob blob = b.Build();
                g.Canvas.DrawText(blob, 0, 0, paint);
                glyphs.Clear(); points.Clear();
            }
            foreach (Rune r in s.EnumerateRunes())
            {
                if (r.Value < 32) { if (r.Value == '\t') x += 8 * Advance(main, main.Lookup(' ').glyph, size); continue; }
                (FontFace face, ushort id) = main.Lookup(r.Value);
                SKFont f = Get(face, size);
                if (f != current) { Flush(); current = f; }
                glyphs.Add(id); points.Add(new SKPoint(x, baseline));
                x += Advance(face, id, size);
            }
            Flush();
            if (font.Underline) g.Canvas.DrawRect(new SKRect(start, baseline + 1, x, baseline + 2), paint);
            if (font.Strikeout) g.Canvas.DrawRect(new SKRect(start, baseline - (size / 3), x, baseline - (size / 3) + 1), paint);
        }

        internal static TextFormatFlags Flags(ContentAlignment a) => (a switch
        {
            ContentAlignment.TopCenter or ContentAlignment.MiddleCenter or ContentAlignment.BottomCenter => TextFormatFlags.HorizontalCenter,
            ContentAlignment.TopRight or ContentAlignment.MiddleRight or ContentAlignment.BottomRight => TextFormatFlags.Right,
            _ => TextFormatFlags.Left
        }) | (a switch
        {
            ContentAlignment.MiddleLeft or ContentAlignment.MiddleCenter or ContentAlignment.MiddleRight => TextFormatFlags.VerticalCenter,
            ContentAlignment.BottomLeft or ContentAlignment.BottomCenter or ContentAlignment.BottomRight => TextFormatFlags.Bottom,
            _ => TextFormatFlags.Top
        });
    }
}
