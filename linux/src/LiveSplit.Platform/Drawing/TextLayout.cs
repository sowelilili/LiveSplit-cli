using SkiaSharp;
using System.Collections.Generic;
using System.Text;

namespace System.Drawing
{
    /// <summary>
    /// GDI+'s text layout: unhinted advances with tracking, 1/6 em margin on both sides of every line, no kerning and no ligatures.
    /// </summary>
    internal static class TextLayout
    {
        internal struct Glyph { public FontFace Face; public ushort Id; public float X, Y; }

        internal sealed class Result
        {
            public readonly List<Glyph> Glyphs = [];
            public float Width, Height;
            public int Lines;
            public List<(float x, float baseline, float width)> LineInfo = [];
        }

        private const float Margin = 1f / 6f;
        // StringFormat's default tracking is 1.03. Positions in screenshots are only consistent with 1.0305 when drawing, but with 1.03 when
        // measuring.
        private const float DrawTracking = 1.0305f, MeasureTracking = 1.03f;
        // GDI+ adds this to the height of a block of text, both in MeasureString and for vertical alignment.
        private const float ExtraHeight = 1f / 8f;

        private struct Item { public FontFace Face; public ushort Id; public float Advance; public int Ch; }

        public static Result Layout(string text, Font font, float em, RectangleF rect, StringFormat format, bool measuring = false)
        {
            var result = new Result();
            float tracking = format.Typographic ? 1 : measuring ? MeasureTracking : DrawTracking;
            FontFace main = font.Face;
            float margin = format.Typographic ? 0 : em * Margin;
            float lineHeight = em * main.LineSpacing / main.EmHeight;
            float ascent = em * main.Ascent / main.EmHeight;
            float available = rect.Width > 0 ? rect.Width - (2 * margin) : float.MaxValue;
            bool wrap = (format.FormatFlags & StringFormatFlags.NoWrap) == 0;

            var lines = new List<List<Item>>();
            foreach (string paragraph in text.Replace("\r\n", "\n").Split('\n'))
                Break(Shape(paragraph, main, em * tracking), available, wrap, lines);
            if (lines.Count > 1 && lines[^1].Count == 0) lines.RemoveAt(lines.Count - 1);

            if (rect.Height > 0 && (format.FormatFlags & StringFormatFlags.LineLimit) != 0)
            {
                int fit = Math.Max(1, (int)(rect.Height / lineHeight));
                if (lines.Count > fit) lines.RemoveRange(fit, lines.Count - fit);
            }

            float totalHeight = (lines.Count * lineHeight) + (format.Typographic ? 0 : ExtraHeight * em);
            float y = format.LineAlignment switch
            {
                StringAlignment.Center => rect.Y + ((rect.Height - totalHeight) / 2),
                StringAlignment.Far => rect.Y + rect.Height - totalHeight,
                _ => rect.Y
            };

            foreach (List<Item> line in lines)
            {
                float width = Sum(line);
                if (width > available * 1.00001f && format.Trimming != StringTrimming.None) width = Trim(line, available, format.Trimming, main, em * tracking);
                float x = format.Alignment switch
                {
                    StringAlignment.Center => rect.X + ((rect.Width - width) / 2),
                    StringAlignment.Far => rect.X + rect.Width - margin - width,
                    _ => rect.X + margin
                };
                // Text that does not fit into its rectangle sits a trace higher in GDI+. Only visible because baselines snap to quarter pixels.
                float baseline = y + ascent - (rect.Width > 0 && width + (2 * margin) > rect.Width ? em * 0.0062f : 0);
                result.LineInfo.Add((x, baseline, width));
                foreach (Item item in line)
                {
                    result.Glyphs.Add(new Glyph { Face = item.Face, Id = item.Id, X = x, Y = baseline });
                    x += item.Advance;
                }
                float full = width + (2 * margin);
                if (width > 0) result.Width = Math.Max(result.Width, full);
                y += lineHeight;
            }
            result.Height = text.Length == 0 ? 0 : totalHeight;
            result.Lines = lines.Count;
            return result;
        }

        private static List<Item> Shape(string text, FontFace main, float em)
        {
            var items = new List<Item>(text.Length);
            foreach (Rune r in text.EnumerateRunes())
            {
                int c = r.Value;
                if (c == '\t') { for (int i = 0; i < 4; i++) items.Add(Make(' ', main, em)); continue; }
                if (c < 32 || c is 0x200B or 0xFE0F) continue;
                items.Add(Make(c, main, em));
            }
            return items;
        }

        private static Item Make(int c, FontFace main, float em)
        {
            (FontFace face, ushort glyph) = main.Lookup(c);
            return new Item { Face = face, Id = glyph, Ch = c, Advance = face.Advance(glyph) * em / face.EmHeight };
        }

        private static float Sum(List<Item> line)
        {
            // Trailing spaces do not count towards the width.
            int end = line.Count;
            while (end > 0 && line[end - 1].Ch == ' ') end--;
            float w = 0;
            for (int i = 0; i < end; i++) w += line[i].Advance;
            return w;
        }

        private static void Break(List<Item> items, float available, bool wrap, List<List<Item>> lines)
        {
            if (!wrap || Sum(items) <= available * 1.00001f) { lines.Add(items); return; }
            int start = 0;
            while (start < items.Count)
            {
                float w = 0;
                int i = start, lastSpace = -1;
                for (; i < items.Count; i++)
                {
                    if (items[i].Ch == ' ') lastSpace = i;
                    w += items[i].Advance;
                    if (w > available * 1.00001f && items[i].Ch != ' ' && i > start) break;
                }
                int end = i >= items.Count ? items.Count : lastSpace > start ? lastSpace + 1 : i;
                lines.Add(items.GetRange(start, end - start));
                start = end;
            }
        }

        private static float Trim(List<Item> line, float available, StringTrimming trimming, FontFace main, float em)
        {
            bool ellipsis = trimming is StringTrimming.EllipsisCharacter or StringTrimming.EllipsisWord or StringTrimming.EllipsisPath;
            Item dots = Make('…', main, em);
            float limit = available - (ellipsis ? dots.Advance : 0);
            float w = 0;
            int n = 0;
            while (n < line.Count && w + line[n].Advance <= limit) w += line[n++].Advance;
            if (n == 0 && !ellipsis && line.Count > 0) { w = line[0].Advance; n = 1; }
            line.RemoveRange(n, line.Count - n);
            if (ellipsis && dots.Advance <= Math.Max(available, 0)) { line.Add(dots); w += dots.Advance; }
            return w;
        }

        public static void AddTo(SKPathBuilder path, Result layout, float em)
        {
            foreach (Glyph g in layout.Glyphs)
            {
                using SKPath glyph = g.Face.GlyphPath(g.Id);
                if (glyph == null || glyph.IsEmpty) continue;
                float s = em / g.Face.EmHeight;
                SKMatrix m = SKMatrix.CreateScaleTranslation(s, s, g.X, g.Y);
                using SKPath placed = new();
                glyph.Transform(in m, placed);
                path.AddPath(placed);
            }
        }
    }
}
