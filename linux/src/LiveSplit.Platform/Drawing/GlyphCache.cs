using SkiaSharp;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;

namespace System.Drawing
{
    /// <summary>
    /// Rasterises glyphs exactly the way GDI+ does for TextRenderingHint.AntiAlias: outlines at a whole pixel size, origins on a
    /// quarter pixel grid, 4x4 samples per pixel, and a 4 bit coverage value that goes through a fixed contrast curve. The masks are made
    /// once on the CPU; the GPU tints and blends them. How these rules were established is described in linux/RENDERING.md.
    /// </summary>
    internal static class GlyphCache
    {
        internal sealed class Mask { public SKImage Image; public int Left, Top; }

        internal const int Grid = 4;
        private readonly record struct Key(FontFace Face, ushort Glyph, float Size, byte X, byte Y);
        private static readonly Dictionary<Key, Mask> cache = [];

        /// <summary>
        /// Alpha for 0 to 16 covered samples, read off the anti-aliased edges in screenshots of the Windows version. The values fall between
        /// the steps of an 8 bit alpha channel, hence the 16 bit masks.
        /// </summary>
        private static readonly ushort[] contrast =
            [.. new[] { 0, .0471, .0972, .1476, .2, .251, .3031, .3575, .4158, .4741, .5402, .6063, .6761, .7575, .8471, 1, 1 }.Select(a => (ushort)Math.Round(a * 65535))];

        public static Mask Get(FontFace face, ushort glyph, float size, int quarterX, int quarterY)
        {
            var key = new Key(face, glyph, size, (byte)quarterX, (byte)quarterY);
            lock (cache)
            {
                if (cache.TryGetValue(key, out Mask hit)) return hit;
                if (cache.Count > 20000) cache.Clear();
                return cache[key] = Rasterize(face, glyph, size, quarterX, quarterY);
            }
        }

        private static Mask Rasterize(FontFace face, ushort glyph, float size, int quarterX, int quarterY)
        {
            float[] segments = face.Outline(glyph, (int)MathF.Round(size));
            if (segments.Length == 0) return new Mask();
            float dx = quarterX / (float)Grid, dy = quarterY / (float)Grid;
            float minX = float.MaxValue, minY = float.MaxValue, maxX = float.MinValue, maxY = float.MinValue;
            for (int i = 0; i < segments.Length; i += 2)
            {
                float px = segments[i] += dx, py = segments[i + 1] += dy;
                minX = Math.Min(minX, px); maxX = Math.Max(maxX, px); minY = Math.Min(minY, py); maxY = Math.Max(maxY, py);
            }
            int left = (int)MathF.Floor(minX), top = (int)MathF.Floor(minY);
            int width = (int)MathF.Ceiling(maxX) - left + 1, height = (int)MathF.Ceiling(maxY) - top + 1;
            if (width > 2048 || height > 2048) return new Mask();

            var covered = new byte[width * height];
            int samples = width * Grid;
            var crossings = new int[samples + 1];
            for (int row = 0; row < height * Grid; row++)
            {
                float y = top + ((row + 0.5f) / Grid);
                Array.Clear(crossings);
                for (int i = 0; i < segments.Length; i += 4)
                {
                    float x0 = segments[i], y0 = segments[i + 1], x1 = segments[i + 2], y1 = segments[i + 3];
                    int direction;
                    if (y0 <= y && y1 > y) direction = 1;
                    else if (y1 <= y && y0 > y) direction = -1;
                    else continue;
                    double x = x0 + ((double)(y - y0) / (y1 - y0) * (x1 - x0));
                    // The first sample at or to the right of the edge.
                    crossings[Math.Clamp((int)Math.Ceiling(((x - left) * Grid) - 0.5), 0, samples)] += direction;
                }
                int winding = 0;
                for (int s = 0; s < samples; s++)
                {
                    winding += crossings[s];
                    if (winding != 0) covered[(row / Grid * width) + (s / Grid)]++;
                }
            }

            using var mask = new SKBitmap(new SKImageInfo(width, height, SKColorType.Alpha16, SKAlphaType.Premul));
            Span<ushort> to = MemoryMarshal.Cast<byte, ushort>(MemoryMarshal.CreateSpan(ref MemoryMarshal.GetReference(mask.GetPixelSpan()), mask.RowBytes * height));
            for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++) to[(y * mask.RowBytes / 2) + x] = contrast[covered[(y * width) + x]];
            return new Mask { Image = SKImage.FromBitmap(mask), Left = left, Top = top };
        }
    }
}
