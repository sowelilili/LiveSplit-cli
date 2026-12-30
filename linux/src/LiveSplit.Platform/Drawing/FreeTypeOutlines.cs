using SkiaSharp;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace System.Drawing
{
    /// <summary>
    /// Glyph outlines as GDI sees them: at a whole pixel size, with the font's TrueType instructions applied and all points rounded to
    /// 1/64 pixel. Skia only hands out unhinted, unrounded outlines, so this talks to FreeType.
    /// </summary>
    internal sealed unsafe class FreeTypeOutlines
    {
        private const string Lib = "libfreetype.so.6";
        [DllImport(Lib)] private static extern int FT_Init_FreeType(out IntPtr library);
        [DllImport(Lib)] private static extern int FT_New_Memory_Face(IntPtr library, byte* data, nint size, nint index, out IntPtr face);
        [DllImport(Lib)] private static extern int FT_Set_Pixel_Sizes(IntPtr face, uint width, uint height);
        [DllImport(Lib)] private static extern int FT_Load_Glyph(IntPtr face, uint glyph, int flags);

        [DllImport(Lib)] private static extern int FT_Set_Var_Design_Coordinates(IntPtr face, uint count, nint* coordinates);

        private const int NoBitmap = 1 << 3, NoAutohint = 1 << 15;
        // Offsets in the public FT_FaceRec and FT_GlyphSlotRec structures on 64 bit systems.
        private const int FaceGlyph = 152, SlotOutline = 200;

        private static readonly object sync = new();
        private static IntPtr library;
        private readonly IntPtr face;

        private FreeTypeOutlines(IntPtr face) => this.face = face;

        public static FreeTypeOutlines Create(SKTypeface typeface)
        {
            using SKStreamAsset stream = typeface.OpenStream(out int index);
            if (stream == null) return null;
            // FreeType keeps using the data, so it is never freed; there is one copy per hinted font.
            int length = stream.Length;
            byte* data = (byte*)NativeMemory.Alloc((nuint)length);
            if (stream.Read((IntPtr)data, length) != length) { NativeMemory.Free(data); return null; }
            AnswerLikeGdi(new Span<byte>(data, length));
            lock (sync)
            {
                try
                {
                    if (library == IntPtr.Zero && FT_Init_FreeType(out library) != 0) return null;
                    if (FT_New_Memory_Face(library, data, length, index & 0xFFFF, out IntPtr face) == 0)
                    {
                        // The axes are given in the order of the font's fvar table, as Skia reports them too.
                        SKFontVariationPositionCoordinate[] position = typeface.VariationDesignPosition;
                        if (position.Length > 0)
                        {
                            nint* fixedPoint = stackalloc nint[position.Length];
                            for (int i = 0; i < position.Length; i++) fixedPoint[i] = (nint)MathF.Round(position[i].Value * 65536f);
                            FT_Set_Var_Design_Coordinates(face, (uint)position.Length, fixedPoint);
                        }
                        return new FreeTypeOutlines(face);
                    }
                }
                catch (DllNotFoundException) { }
            }
            NativeMemory.Free(data);
            return null;
        }

        /// <summary>
        /// Fonts processed by ttfautohint (nearly all free ones) choose how strictly stems snap to pixels by asking the rasteriser whether
        /// it is DirectWrite: GETINFO with selector 2048. FreeType answers yes and gets soft stems, GDI+ answers no. Asking for nothing
        /// instead of 2048 has the same effect as GDI+'s answer.
        /// </summary>
        private static void AnswerLikeGdi(Span<byte> data)
        {
            int tables = BinaryPrimitives.ReadUInt16BigEndian(data[4..]);
            for (int t = 0; t < tables; t++)
            {
                Span<byte> entry = data.Slice(12 + (t * 16), 16);
                if (BinaryPrimitives.ReadUInt32BigEndian(entry) != 0x70726570) continue;   // prep
                Span<byte> prep = data.Slice((int)BinaryPrimitives.ReadUInt32BigEndian(entry[8..]), (int)BinaryPrimitives.ReadUInt32BigEndian(entry[12..]));
                for (int i = 0; i + 4 <= prep.Length; i++)
                    if (prep[i] == 0xB8 && prep[i + 1] == 0x08 && prep[i + 2] == 0 && prep[i + 3] == 0x88) prep[i + 1] = 0;
            }
        }

        /// <summary>Line segments x0, y0, x1, y1 in pixels with y pointing down, relative to the glyph origin. Null on failure.</summary>
        public float[] Get(ushort glyph, int size)
        {
            lock (sync)
            {
                if (FT_Set_Pixel_Sizes(face, 0, (uint)size) != 0 || FT_Load_Glyph(face, glyph, NoBitmap | NoAutohint) != 0) return null;
                byte* outline = *(byte**)(face + FaceGlyph) + SlotOutline;
                int contours = *(ushort*)outline;
                nint* points = *(nint**)(outline + 8);
                byte* tags = *(byte**)(outline + 16);
                ushort* ends = *(ushort**)(outline + 24);
                var segments = new List<float>();
                int start = 0;
                for (int c = 0; c < contours; c++)
                {
                    int end = ends[c], n = end - start + 1;
                    if (n > 1) Contour(segments, points + (start * 2), tags + start, n);
                    start = end + 1;
                }
                return [.. segments];
            }
        }

        private static void Contour(List<float> segments, nint* points, byte* tags, int n)
        {
            SKPoint P(int i) => new(points[i % n * 2] / 64f, -points[(i % n * 2) + 1] / 64f);
            bool On(int i) => (tags[i % n] & 1) != 0;
            static SKPoint Mid(SKPoint a, SKPoint b) => new((a.X + b.X) / 2, (a.Y + b.Y) / 2);
            SKPoint current = default;
            void Line(SKPoint to) { segments.Add(current.X); segments.Add(current.Y); segments.Add(to.X); segments.Add(to.Y); current = to; }
            void Quad(SKPoint c, SKPoint to)
            {
                SKPoint a = current;
                const int steps = 16;
                for (int i = 1; i < steps; i++)
                {
                    float t = i / (float)steps, u = 1 - t;
                    Line(new SKPoint((u * u * a.X) + (2 * u * t * c.X) + (t * t * to.X), (u * u * a.Y) + (2 * u * t * c.Y) + (t * t * to.Y)));
                }
                Line(to);
            }

            int first = 0;
            while (first < n && !On(first)) first++;
            // A contour may consist of control points only.
            SKPoint begin = first < n ? P(first) : Mid(P(0), P(n - 1));
            int from = first < n ? first + 1 : 0, count = first < n ? n - 1 : n;
            current = begin;
            for (int k = 0; k < count; k++)
            {
                int i = from + k;
                if (On(i)) Line(P(i));
                else if (k == count - 1) Quad(P(i), begin);
                else if (On(i + 1)) { Quad(P(i), P(i + 1)); k++; }
                else Quad(P(i), Mid(P(i), P(i + 1)));
            }
            Line(begin);
        }
    }
}
