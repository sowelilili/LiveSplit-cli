// A small, portable stand-in for the parts of System.Drawing (GDI+) the LiveSplit backend touches.
// Images keep their original encoded bytes so splits and layouts round-trip without re-encoding.

using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;

using LiveSplit.Compat;

namespace System.Drawing
{
    [Flags]
    public enum FontStyle { Regular = 0, Bold = 1, Italic = 2, Underline = 4, Strikeout = 8 }
    public enum GraphicsUnit { World, Display, Pixel, Point, Inch, Document, Millimeter }
    public enum StringAlignment { Near, Center, Far }
    [Flags]
    public enum StringFormatFlags { DirectionRightToLeft = 1, NoWrap = 0x1000, NoClip = 0x4000, MeasureTrailingSpaces = 0x800 }
    public enum StringTrimming { None, Character, Word, EllipsisCharacter, EllipsisWord, EllipsisPath }
    public enum ContentAlignment { TopLeft = 1, TopCenter = 2, TopRight = 4, MiddleLeft = 16, MiddleCenter = 32, MiddleRight = 64, BottomLeft = 256, BottomCenter = 512, BottomRight = 1024 }
    public enum RotateFlipType { RotateNoneFlipNone }

    public class FontFamily : IDisposable
    {
        public string Name { get; }
        public FontFamily(string name) { Name = name; }
        // Metrics of a typical sans serif face, only ever used for relative positioning.
        public int GetEmHeight(FontStyle style) => 2048;
        public int GetCellAscent(FontStyle style) => 1854;
        public int GetCellDescent(FontStyle style) => 434;
        public int GetLineSpacing(FontStyle style) => 2355;
        public bool IsStyleAvailable(FontStyle style) => true;
        public static FontFamily GenericMonospace { get; } = new("monospace");
        public static FontFamily GenericSansSerif { get; } = new("sans-serif");
        public static FontFamily[] Families => [GenericMonospace, GenericSansSerif];
        public override bool Equals(object obj) => obj is FontFamily f && f.Name == Name;
        public override int GetHashCode() => Name.GetHashCode();
        public void Dispose() { }
    }

    /// <summary>
    /// The terminal decides which font is shown, but layouts carry fonts that have to survive a round trip.
    /// </summary>
    public sealed class Font : ICloneable, IDisposable
    {
        public FontFamily FontFamily { get; }
        public string Name => FontFamily.Name;
        public float Size { get; }
        public float SizeInPoints => Unit == GraphicsUnit.Point ? Size : Size * 72 / 96;
        public int Height => (int)Math.Ceiling(Size * 1.15f);
        public FontStyle Style { get; }
        public GraphicsUnit Unit { get; }
        public byte GdiCharSet { get; } = 1;
        public bool Bold => Style.HasFlag(FontStyle.Bold);
        public bool Italic => Style.HasFlag(FontStyle.Italic);

        public Font(string name, float size) : this(name, size, FontStyle.Regular, GraphicsUnit.Point) { }
        public Font(string name, float size, FontStyle style) : this(name, size, style, GraphicsUnit.Point) { }
        public Font(string name, float size, GraphicsUnit unit) : this(name, size, FontStyle.Regular, unit) { }
        public Font(string name, float size, FontStyle style, GraphicsUnit unit) : this(new FontFamily(name), size, style, unit) { }
        public Font(string name, float size, FontStyle style, GraphicsUnit unit, byte charSet) : this(new FontFamily(name), size, style, unit) { }
        public Font(FontFamily family, float size) : this(family, size, FontStyle.Regular, GraphicsUnit.Point) { }
        public Font(FontFamily family, float size, FontStyle style) : this(family, size, style, GraphicsUnit.Point) { }
        public Font(FontFamily family, float size, FontStyle style, GraphicsUnit unit)
        {
            FontFamily = family;
            Size = size;
            Style = style;
            Unit = unit;
        }
        public Font(Font prototype, FontStyle style) : this(prototype.FontFamily, prototype.Size, style, prototype.Unit) { }

        public object Clone() => new Font(FontFamily, Size, Style, Unit);
        public void Dispose() { }
        public override bool Equals(object obj) => obj is Font f && f.Name == Name && f.Size == Size && f.Style == Style && f.Unit == Unit;
        public override int GetHashCode() => HashCode.Combine(Name, Size, Style, Unit);
        public override string ToString() => $"[Font: Name={Name}, Size={Size}, Style={Style}]";
    }

    public static class SystemFonts
    {
        public static Font DefaultFont { get; } = new("Segoe UI", 9);
        public static Font MessageBoxFont => DefaultFont;
    }

    public abstract class Brush : IDisposable, ICloneable
    {
        public abstract object Clone();
        /// <summary>The color of the brush at a relative position, both from 0 to 1.</summary>
        public abstract Color ColorAt(float x, float y);
        public void Dispose() { GC.SuppressFinalize(this); }
    }

    public sealed class SolidBrush(Color color) : Brush
    {
        public Color Color { get; set; } = color;
        public override object Clone() => new SolidBrush(Color);
        public override Color ColorAt(float x, float y) => Color;
    }

    public static class Brushes
    {
        public static Brush Black => new SolidBrush(Color.Black);
        public static Brush White => new SolidBrush(Color.White);
        public static Brush Transparent => new SolidBrush(Color.Transparent);
    }

    public sealed class Pen : IDisposable, ICloneable
    {
        public Color Color { get; set; }
        public float Width { get; set; }
        public Drawing2D.LineJoin LineJoin { get; set; }
        public Drawing2D.LineCap StartCap { get; set; }
        public Drawing2D.LineCap EndCap { get; set; }
        public Pen(Color color, float width = 1) { Color = color; Width = width; }
        public Pen(Brush brush, float width = 1) : this(brush.ColorAt(0, 0), width) { }
        public object Clone() => new Pen(Color, Width) { LineJoin = LineJoin, StartCap = StartCap, EndCap = EndCap };
        public void Dispose() { }
    }

    public static class Pens
    {
        public static Pen Black => new(Color.Black);
        public static Pen White => new(Color.White);
    }

    public sealed class StringFormat : IDisposable
    {
        public StringAlignment Alignment { get; set; }
        public StringAlignment LineAlignment { get; set; }
        public StringFormatFlags FormatFlags { get; set; }
        public StringTrimming Trimming { get; set; }
        public StringFormat() { }
        public StringFormat(StringFormat other)
        {
            Alignment = other.Alignment;
            LineAlignment = other.LineAlignment;
            FormatFlags = other.FormatFlags;
            Trimming = other.Trimming;
        }
        public static StringFormat GenericTypographic => new();
        public static StringFormat GenericDefault => new();
        public void Dispose() { }
    }

    public sealed class Region : IDisposable
    {
        public Region() { }
        public Region(RectangleF rect) { }
        public Region(Rectangle rect) { }
        public void Union(RectangleF rect) { }
        public void Union(Rectangle rect) { }
        public void Union(Region region) { }
        public void Intersect(RectangleF rect) { }
        public void Intersect(Rectangle rect) { }
        public void MakeEmpty() { }
        public bool IsVisible(RectangleF rect) => true;
        public bool IsVisible(Rectangle rect) => true;
        public RectangleF GetBounds(Graphics g) => new(0, 0, 100000, 100000);
        public void Dispose() { }
        public Region Clone() => new();
    }

    public sealed class Icon : IDisposable, ICloneable
    {
        public Icon(Stream stream) { }
        private Icon() { }
        public static Icon FromHandle(IntPtr handle) => new();
        public static Icon ExtractAssociatedIcon(string path) => new();
        public Bitmap ToBitmap() => new(1, 1);
        public object Clone() => new Icon();
        public void Dispose() { }
    }

    public abstract class Image : IDisposable, ICloneable
    {
        internal byte[] encoded;
        internal byte[] rgba; // Decoded lazily, 4 bytes per pixel.
        internal int width, height;
        private bool decodeFailed;

        /// <summary>The bytes of the image file, exactly as they were loaded.</summary>
        public byte[] EncodedBytes => encoded ??= PngEncoder.Encode(Rgba, width, height);

        /// <summary>The decoded pixels as RGBA, 4 bytes per pixel. Empty if the format isn't supported.</summary>
        public byte[] Rgba
        {
            get
            {
                Decode();
                return rgba;
            }
        }

        public bool IsDecodable { get { Decode(); return !decodeFailed; } }

        private void Decode()
        {
            if (rgba != null)
            {
                return;
            }

            try
            {
                var result = StbImageSharp.ImageResult.FromMemory(IcoUnwrapper.Unwrap(encoded), StbImageSharp.ColorComponents.RedGreenBlueAlpha);
                width = result.Width;
                height = result.Height;
                rgba = result.Data;
                format = result.SourceComp is StbImageSharp.ColorComponents.RedGreenBlue or StbImageSharp.ColorComponents.Grey
                    ? Imaging.PixelFormat.Format24bppRgb : Imaging.PixelFormat.Format32bppArgb;
            }
            catch (Exception)
            {
                decodeFailed = true;
                width = height = 1;
                rgba = new byte[4];
            }
        }

        public int Width { get { Decode(); return width; } }
        public int Height { get { Decode(); return height; } }
        public Size Size => new(Width, Height);
        public float HorizontalResolution => 96;
        public float VerticalResolution => 96;
        public Imaging.PixelFormat PixelFormat { get { Decode(); return format; } }
        internal Imaging.PixelFormat format = Imaging.PixelFormat.Format32bppArgb;
        public Imaging.ImageFormat RawFormat => Imaging.ImageFormat.Png;
        public Guid[] FrameDimensionsList => [Imaging.FrameDimension.Time.Guid];
        public int GetFrameCount(Imaging.FrameDimension dimension) => 1;
        public int SelectActiveFrame(Imaging.FrameDimension dimension, int index) => 0;
        public static bool IsAlphaPixelFormat(Imaging.PixelFormat format) => format is Imaging.PixelFormat.Format32bppArgb or Imaging.PixelFormat.Format32bppPArgb;

        public static Image FromStream(Stream stream)
        {
            using var ms = new MemoryStream();
            stream.CopyTo(ms);
            return FromBytes(ms.ToArray());
        }

        public static Image FromFile(string path) => FromBytes(File.ReadAllBytes(path));

        public static Image FromBytes(byte[] data)
        {
            if (data.Length == 0)
            {
                throw new ArgumentException("The image is empty.");
            }

            return new Bitmap(data);
        }

        public void Save(Stream stream) => stream.Write(EncodedBytes);
        public void Save(Stream stream, Imaging.ImageFormat format) => stream.Write(format == Imaging.ImageFormat.Png ? PngBytes() : EncodedBytes);
        public void Save(string path) => Save(path, Imaging.ImageFormat.Png);
        public void Save(string path, Imaging.ImageFormat format) => File.WriteAllBytes(path, PngBytes());

        private byte[] PngBytes()
        {
            bool isPng = encoded is { Length: > 8 } && encoded[0] == 0x89 && encoded[1] == 'P';
            return isPng ? encoded : PngEncoder.Encode(Rgba, width, height);
        }

        public Image GetThumbnailImage(int w, int h, Func<bool> abort, IntPtr data) => new Bitmap(this, w, h);
        public virtual object Clone() => encoded != null ? new Bitmap(encoded) : new Bitmap((byte[])rgba.Clone(), width, height);

        // Images are compared by identity in several caches, and disposed ones may still be on screen for a frame.
        public void Dispose() { GC.SuppressFinalize(this); }
    }

    public sealed class Bitmap : Image
    {
        public Bitmap(byte[] encoded) { this.encoded = encoded; }
        public Bitmap(byte[] rgba, int width, int height) { this.rgba = rgba; this.width = width; this.height = height; }
        public Bitmap(int width, int height) : this(new byte[width * height * 4], width, height) { }
        public Bitmap(int width, int height, Imaging.PixelFormat format) : this(width, height) { this.format = format; }
        public Bitmap(Stream stream) : this(((Bitmap)FromStream(stream)).encoded) { }
        public Bitmap(string path) : this(File.ReadAllBytes(path)) { }
        public Bitmap(Image image) : this((byte[])image.Rgba.Clone(), image.Width, image.Height) { }
        public Bitmap(Image image, Size size) : this(image, size.Width, size.Height) { }
        public Bitmap(Image image, int w, int h) : this(w, h)
        {
            byte[] source = image.Rgba;
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    int s = ((y * image.Height / h * image.Width) + (x * image.Width / w)) * 4;
                    Array.Copy(source, s, rgba, ((y * w) + x) * 4, 4);
                }
            }
        }

        public Color GetPixel(int x, int y)
        {
            byte[] p = Rgba;
            int i = ((y * Width) + x) * 4;
            return Color.FromArgb(p[i + 3], p[i], p[i + 1], p[i + 2]);
        }

        public void SetPixel(int x, int y, Color c)
        {
            byte[] p = Rgba;
            int i = ((y * Width) + x) * 4;
            (p[i], p[i + 1], p[i + 2], p[i + 3]) = (c.R, c.G, c.B, c.A);
            encoded = null;
        }

        public void SetResolution(float x, float y) { }
        public void MakeTransparent() { }
        public IntPtr GetHicon() => IntPtr.Zero;
        public Imaging.BitmapData LockBits(Rectangle rect, Imaging.ImageLockMode mode, Imaging.PixelFormat format) => throw new NotSupportedException();
        public void UnlockBits(Imaging.BitmapData data) { }
    }

    public static class ImageAnimator
    {
        public static bool CanAnimate(Image image) => false;
        public static void Animate(Image image, EventHandler handler) { }
        public static void StopAnimate(Image image, EventHandler handler) { }
        public static void UpdateFrames(Image image) { }
        public static void UpdateFrames() { }
    }
}

namespace System.Drawing.Imaging
{
    public enum PixelFormat { Undefined = 0, Format24bppRgb = 137224, Format32bppRgb = 139273, Format32bppArgb = 2498570, Format32bppPArgb = 925707 }
    public enum ImageLockMode { ReadOnly = 1, WriteOnly, ReadWrite }
    public sealed class BitmapData { public IntPtr Scan0; public int Stride, Width, Height; }

    public sealed class ImageFormat
    {
        public static ImageFormat Png { get; } = new();
        public static ImageFormat Jpeg { get; } = new();
        public static ImageFormat Gif { get; } = new();
        public static ImageFormat Bmp { get; } = new();
        public static ImageFormat Tiff { get; } = new();
        public static ImageFormat Icon { get; } = new();
    }

    public sealed class FrameDimension(Guid guid)
    {
        public Guid Guid { get; } = guid;
        public static FrameDimension Time { get; } = new(new Guid("6aedbd6d-3fb5-418a-83a6-7f45229dc872"));
    }

    public sealed class ColorMatrix
    {
        public ColorMatrix() { }
        public ColorMatrix(float[][] m) { }
        public float Matrix33 { get; set; }
    }

    public enum ColorMatrixFlag { Default }
    public enum ColorAdjustType { Default, Bitmap }

    public sealed class ImageAttributes : IDisposable
    {
        public void SetColorMatrix(ColorMatrix m, ColorMatrixFlag f = 0, ColorAdjustType t = 0) { }
        public void SetWrapMode(Drawing2D.WrapMode mode) { }
        public void Dispose() { }
    }
}

namespace System.Drawing.Text
{
    public enum TextRenderingHint { SystemDefault, SingleBitPerPixelGridFit, SingleBitPerPixel, AntiAliasGridFit, AntiAlias, ClearTypeGridFit }
}

namespace LiveSplit.Compat
{
    public static class PngEncoder
    {
        public static byte[] Encode(byte[] rgba, int width, int height)
        {
            using var output = new MemoryStream();
            output.Write([0x89, (byte)'P', (byte)'N', (byte)'G', 13, 10, 26, 10]);

            byte[] header = new byte[13];
            WriteInt(header, 0, width);
            WriteInt(header, 4, height);
            header[8] = 8;
            header[9] = 6;
            Chunk(output, "IHDR", header);

            using var data = new MemoryStream();
            using (var zlib = new ZLibStream(data, CompressionLevel.Optimal, true))
            {
                for (int y = 0; y < height; y++)
                {
                    zlib.WriteByte(0);
                    zlib.Write(rgba, y * width * 4, width * 4);
                }
            }

            Chunk(output, "IDAT", data.ToArray());
            Chunk(output, "IEND", []);
            return output.ToArray();
        }

        private static void WriteInt(byte[] buffer, int offset, int value) => System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(buffer.AsSpan(offset), value);

        private static void Chunk(Stream stream, string type, byte[] data)
        {
            byte[] body = new byte[data.Length + 4];
            System.Text.Encoding.ASCII.GetBytes(type).CopyTo(body, 0);
            data.CopyTo(body, 4);
            byte[] number = new byte[4];
            WriteInt(number, 0, data.Length);
            stream.Write(number);
            stream.Write(body);
            WriteInt(number, 0, unchecked((int)Crc(body)));
            stream.Write(number);
        }

        private static uint Crc(byte[] data)
        {
            uint crc = uint.MaxValue;
            foreach (byte b in data)
            {
                crc ^= b;
                for (int i = 0; i < 8; i++)
                {
                    crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xEDB88320 : crc >> 1;
                }
            }

            return ~crc;
        }
    }

    /// <summary>Game icons are frequently .ico files. Newer ones simply wrap a PNG, older ones a headerless BMP.</summary>
    internal static class IcoUnwrapper
    {
        public static byte[] Unwrap(byte[] data)
        {
            if (data.Length < 22 || data[0] != 0 || data[1] != 0 || data[2] != 1 || data[3] != 0)
            {
                return data;
            }

            int count = BitConverter.ToUInt16(data, 4), best = 6, bestSize = -1;
            for (int i = 0; i < count && 6 + (i * 16) + 16 <= data.Length; i++)
            {
                int entry = 6 + (i * 16);
                int size = data[entry] == 0 ? 256 : data[entry];
                if (size > bestSize)
                {
                    (best, bestSize) = (entry, size);
                }
            }

            int length = BitConverter.ToInt32(data, best + 8), offset = BitConverter.ToInt32(data, best + 12);
            byte[] image = data.AsSpan(offset, length).ToArray();
            if (image[0] == 0x89)
            {
                return image;
            }

            // Only 32 bit icons carry their alpha channel inline. Everything else falls back to "no icon".
            int w = BitConverter.ToInt32(image, 4), h = BitConverter.ToInt32(image, 8) / 2;
            if (BitConverter.ToInt16(image, 14) != 32)
            {
                throw new NotSupportedException();
            }

            byte[] rgba = new byte[w * h * 4];
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    int s = 40 + ((((h - 1 - y) * w) + x) * 4), d = ((y * w) + x) * 4;
                    (rgba[d], rgba[d + 1], rgba[d + 2], rgba[d + 3]) = (image[s + 2], image[s + 1], image[s], image[s + 3]);
                }
            }

            return PngEncoder.Encode(rgba, w, h);
        }
    }
}
