using SkiaSharp;
using System.Collections.Generic;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;

namespace System.Drawing.Imaging
{
    public sealed class ImageFormat
    {
        public Guid Guid { get; }
        internal string Name { get; }
        private ImageFormat(string name, string guid) { Name = name; Guid = new Guid(guid); }
        public static ImageFormat Png { get; } = new("Png", "b96b3caf-0728-11d3-9d7b-0000f81ef32e");
        public static ImageFormat Jpeg { get; } = new("Jpeg", "b96b3cae-0728-11d3-9d7b-0000f81ef32e");
        public static ImageFormat Gif { get; } = new("Gif", "b96b3cb0-0728-11d3-9d7b-0000f81ef32e");
        public static ImageFormat Bmp { get; } = new("Bmp", "b96b3cab-0728-11d3-9d7b-0000f81ef32e");
        public static ImageFormat Icon { get; } = new("Icon", "b96b3cb5-0728-11d3-9d7b-0000f81ef32e");
        public static ImageFormat MemoryBmp { get; } = new("MemoryBmp", "b96b3caa-0728-11d3-9d7b-0000f81ef32e");
        public override string ToString() => Name;
    }

    public sealed class FrameDimension
    {
        public Guid Guid { get; }
        public FrameDimension(Guid guid) => Guid = guid;
        public static FrameDimension Time { get; } = new(new Guid("6aedbd6d-3fb5-418a-83a6-7f45229dc872"));
        public static FrameDimension Page { get; } = new(new Guid("7462dc86-6180-4c7e-8e3f-ee7333a7a483"));
    }

    public sealed class BitmapData
    {
        public int Width { get; set; }
        public int Height { get; set; }
        public int Stride { get; set; }
        public PixelFormat PixelFormat { get; set; }
        public IntPtr Scan0 { get; set; }
        internal ImageLockMode Mode;
    }

    public sealed class ColorMatrix
    {
        private readonly float[][] m;
        public ColorMatrix() => m = [[1, 0, 0, 0, 0], [0, 1, 0, 0, 0], [0, 0, 1, 0, 0], [0, 0, 0, 1, 0], [0, 0, 0, 0, 1]];
        public ColorMatrix(float[][] values) => m = values;
        public float this[int r, int c] { get => m[r][c]; set => m[r][c] = value; }
        public float Matrix00 { get => m[0][0]; set => m[0][0] = value; }
        public float Matrix11 { get => m[1][1]; set => m[1][1] = value; }
        public float Matrix22 { get => m[2][2]; set => m[2][2] = value; }
        public float Matrix33 { get => m[3][3]; set => m[3][3] = value; }
        internal SKColorFilter ToFilter()
        {
            var f = new float[20];
            for (int row = 0; row < 4; row++)
                for (int col = 0; col < 5; col++) f[(row * 5) + col] = m[col][row];
            return SKColorFilter.CreateColorMatrix(f);
        }
        internal bool IsOpacityOnly => Enumerable.Range(0, 5).All(r => Enumerable.Range(0, 5).All(c => (r == 3 && c == 3) || m[r][c] == (r == c ? 1 : 0)));
    }

    public sealed class ImageAttributes : ICloneable, IDisposable
    {
        internal ColorMatrix Matrix;
        internal Drawing2D.WrapMode? Wrap;
        public void SetColorMatrix(ColorMatrix matrix, ColorMatrixFlag flag = ColorMatrixFlag.Default, ColorAdjustType type = ColorAdjustType.Default) => Matrix = matrix;
        public void ClearColorMatrix() => Matrix = null;
        public void SetWrapMode(Drawing2D.WrapMode mode) => Wrap = mode;
        public object Clone() => MemberwiseClone();
        public void Dispose() { }
    }
}

namespace System.Drawing
{
    public abstract class Image : MarshalByRefObject, ICloneable, IDisposable
    {
        internal SKBitmap Pixels;        // BGRA, not premultiplied
        internal byte[] Encoded;         // the original file, kept so that saving is lossless
        internal bool IsDisposed;
        private SKImage snapshot;
        private SKCodec codec;
        private List<SKBitmap> frames;
        private int[] delays;
        internal int CurrentFrame;

        public int Width { get { Check(); return Pixels.Width; } }
        public int Height { get { Check(); return Pixels.Height; } }
        public Size Size => new(Width, Height);
        public float HorizontalResolution { get; internal set; } = 96;
        public float VerticalResolution { get; internal set; } = 96;
        public PixelFormat PixelFormat { get; internal set; } = PixelFormat.Format32bppArgb;
        public ImageFormat RawFormat { get; internal set; } = ImageFormat.MemoryBmp;
        public object Tag { get; set; }
        public Guid[] FrameDimensionsList => [FrameDimension.Time.Guid];
        private void Check() { if (IsDisposed) throw new ArgumentException("Parameter is not valid."); }

        public int GetFrameCount(FrameDimension d) => frames?.Count ?? Math.Max(1, codec?.FrameCount ?? 1);
        internal int FrameCount => GetFrameCount(null);

        internal int FrameDelay(int i)
        {
            LoadFrames();
            return delays == null ? 100 : delays[i];
        }

        public int SelectActiveFrame(FrameDimension d, int index)
        {
            LoadFrames();
            if (frames == null || index == CurrentFrame) return 0;
            CurrentFrame = index;
            Pixels = frames[index];
            Changed();
            return 0;
        }

        private void LoadFrames()
        {
            if (frames != null || codec == null || codec.FrameCount < 2) return;
            SKCodecFrameInfo[] info = codec.FrameInfo;
            var list = new List<SKBitmap>();
            delays = new int[info.Length];
            var imageInfo = new SKImageInfo(Width, Height, SKColorType.Bgra8888, SKAlphaType.Unpremul);
            for (int i = 0; i < info.Length; i++)
            {
                delays[i] = Math.Max(20, info[i].Duration);
                var bmp = new SKBitmap(imageInfo);
                if (codec.GetPixels(imageInfo, bmp.GetPixels(), new SKCodecOptions(i)) is not (SKCodecResult.Success or SKCodecResult.IncompleteInput)) break;
                list.Add(bmp);
            }
            frames = list;
        }

        /// <summary>Must be called after every modification of <see cref="Pixels"/>.</summary>
        internal void Changed() { snapshot = null; if (frames == null) Encoded = null; }

        internal SKImage Snapshot()
        {
            Check();
            if (snapshot != null) return snapshot;
            // Premultiplied, so that filtering does not drag in the colour of transparent pixels.
            using var premultiplied = new SKBitmap(Pixels.Info.WithAlphaType(SKAlphaType.Premul));
            using (SKPixmap from = Pixels.PeekPixels()) from.ReadPixels(premultiplied.Info, premultiplied.GetPixels(), premultiplied.RowBytes, 0, 0);
            premultiplied.SetImmutable();
            return snapshot = SKImage.FromBitmap(premultiplied);
        }

        public static Image FromFile(string path) => FromBytes(File.ReadAllBytes(path));
        public static Image FromStream(Stream stream)
        {
            using var ms = new MemoryStream();
            stream.CopyTo(ms);
            return FromBytes(ms.ToArray());
        }
        public static Image FromStream(Stream stream, bool useIcm, bool validate = true) => FromStream(stream);

        internal static Bitmap FromBytes(byte[] data)
        {
            if (data.Length > 6 && data[0] == 0 && data[1] == 0 && data[2] == 1) return new Icon(new MemoryStream(data)).ToBitmap();
            var bitmap = new Bitmap();
            bitmap.Load(data);
            return bitmap;
        }

        internal void Load(byte[] data)
        {
            SKCodec c = SKCodec.Create(new MemoryStream(data)) ?? throw new ArgumentException("Parameter is not valid.");
            var info = new SKImageInfo(c.Info.Width, c.Info.Height, SKColorType.Bgra8888, SKAlphaType.Unpremul);
            Pixels = new SKBitmap(info);
            if (c.GetPixels(info, Pixels.GetPixels()) is not (SKCodecResult.Success or SKCodecResult.IncompleteInput)) throw new ArgumentException("Parameter is not valid.");
            Encoded = data;
            RawFormat = c.EncodedFormat switch
            {
                SKEncodedImageFormat.Png => ImageFormat.Png, SKEncodedImageFormat.Jpeg => ImageFormat.Jpeg, SKEncodedImageFormat.Gif => ImageFormat.Gif,
                SKEncodedImageFormat.Bmp => ImageFormat.Bmp, _ => ImageFormat.MemoryBmp
            };
            PixelFormat = c.Info.AlphaType == SKAlphaType.Opaque ? PixelFormat.Format24bppRgb : PixelFormat.Format32bppArgb;
            if (c.FrameCount > 1) codec = c; else c.Dispose();
        }

        public void SetResolution(float x, float y) { HorizontalResolution = x; VerticalResolution = y; }

        internal byte[] ToBytes(ImageFormat format)
        {
            if (Encoded != null && format == RawFormat) return Encoded;
            SKEncodedImageFormat f = format == ImageFormat.Jpeg ? SKEncodedImageFormat.Jpeg : SKEncodedImageFormat.Png;
            using SKData data = Snapshot().Encode(f, f == SKEncodedImageFormat.Jpeg ? 90 : 100);
            return data.ToArray();
        }

        public void Save(Stream stream, ImageFormat format) { byte[] b = ToBytes(format); stream.Write(b, 0, b.Length); }
        public void Save(string path, ImageFormat format) => File.WriteAllBytes(path, ToBytes(format));
        public void Save(string path) => Save(path, Path.GetExtension(path).ToLowerInvariant() is ".jpg" or ".jpeg" ? ImageFormat.Jpeg : ImageFormat.Png);

        public object Clone()
        {
            Check();
            var b = new Bitmap();
            if (Encoded != null) b.Load(Encoded);
            else b.Pixels = Pixels.Copy();
            b.PixelFormat = PixelFormat;
            b.SetResolution(HorizontalResolution, VerticalResolution);
            return b;
        }

        public Image GetThumbnailImage(int w, int h, GetThumbnailImageAbort callback, IntPtr data) => new Bitmap(this, w, h);
        public delegate bool GetThumbnailImageAbort();

        public static bool IsAlphaPixelFormat(PixelFormat f) => ((int)f & 0x40000) != 0;

        public void RotateFlip(RotateFlipType type)
        {
            var copy = new SKBitmap(Pixels.Info);
            for (int y = 0; y < Height; y++)
                for (int x = 0; x < Width; x++)
                {
                    int sx = type is RotateFlipType.RotateNoneFlipX or RotateFlipType.Rotate180FlipNone ? Width - 1 - x : x;
                    int sy = type is RotateFlipType.RotateNoneFlipY or RotateFlipType.Rotate180FlipNone ? Height - 1 - y : y;
                    copy.SetPixel(x, y, Pixels.GetPixel(sx, sy));
                }
            Pixels = copy;
            Changed();
        }

        public void Dispose() { IsDisposed = true; snapshot = null; codec = null; }
    }

    public sealed class Bitmap : Image
    {
        internal Bitmap() { }
        public Bitmap(int width, int height) : this(width, height, PixelFormat.Format32bppArgb) { }
        public Bitmap(int width, int height, PixelFormat format)
        {
            if (width <= 0 || height <= 0) throw new ArgumentException("Parameter is not valid.");
            Pixels = new SKBitmap(new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Unpremul));
            Pixels.Erase(IsAlphaPixelFormat(format) || format == PixelFormat.Undefined ? SKColors.Transparent : SKColors.Black);
            PixelFormat = format;
        }
        public Bitmap(Image image) : this(image, image.Width, image.Height) { }
        public Bitmap(Image image, Size size) : this(image, size.Width, size.Height) { }
        public Bitmap(Image image, int width, int height) : this(width, height)
        {
            using Graphics g = Graphics.FromImage(this);
            g.DrawImage(image, 0, 0, width, height);
        }
        public Bitmap(Stream stream) { using var ms = new MemoryStream(); stream.CopyTo(ms); Load(ms.ToArray()); }
        public Bitmap(string path) => Load(File.ReadAllBytes(path));

        public Color GetPixel(int x, int y) { SKColor c = Pixels.GetPixel(x, y); return Color.FromArgb(c.Alpha, c.Red, c.Green, c.Blue); }
        public void SetPixel(int x, int y, Color c) { Pixels.SetPixel(x, y, c.ToSK()); Changed(); }

        public unsafe BitmapData LockBits(Rectangle r, ImageLockMode mode, PixelFormat format)
        {
            if (format is not (PixelFormat.Format32bppArgb or PixelFormat.Format32bppRgb)) throw new NotSupportedException(format.ToString());
            return new BitmapData
            {
                Width = r.Width, Height = r.Height, Stride = Pixels.RowBytes, PixelFormat = format, Mode = mode,
                Scan0 = Pixels.GetPixels() + (r.Y * Pixels.RowBytes) + (r.X * 4)
            };
        }
        public void UnlockBits(BitmapData data) { if (data.Mode != ImageLockMode.ReadOnly) Changed(); }
        public void MakeTransparent() { }
        public IntPtr GetHicon() => IntPtr.Zero;
    }

    public sealed class Icon : MarshalByRefObject, ICloneable, IDisposable
    {
        private readonly byte[] data;
        private Bitmap bitmap;
        public Icon(Stream stream) { using var ms = new MemoryStream(); stream.CopyTo(ms); data = ms.ToArray(); }
        public Icon(string path) => data = File.ReadAllBytes(path);
        internal Icon(Bitmap b) => bitmap = b;
        public int Width => ToBitmap().Width;
        public int Height => ToBitmap().Height;
        public Size Size => new(Width, Height);
        public static Icon FromHandle(IntPtr h) => null;
        public static Icon ExtractAssociatedIcon(string path) => null;

        public Bitmap ToBitmap()
        {
            if (bitmap != null) return bitmap;
            // Use the largest image in the .ico file.
            SKCodec best = SKCodec.Create(new MemoryStream(data)) ?? throw new ArgumentException("Parameter is not valid.");
            var b = new Bitmap(best.Info.Width, best.Info.Height);
            var info = new SKImageInfo(b.Width, b.Height, SKColorType.Bgra8888, SKAlphaType.Unpremul);
            best.GetPixels(info, b.Pixels.GetPixels());
            b.Changed();
            return bitmap = b;
        }
        public void Save(Stream s) => s.Write(data, 0, data.Length);
        public object Clone() => this;
        public void Dispose() { }
    }

    public static class SystemIcons
    {
        private static Icon Make(string glyph, Color color)
        {
            var b = new Bitmap(32, 32);
            using (Graphics g = Graphics.FromImage(b))
            {
                g.SmoothingMode = Drawing2D.SmoothingMode.AntiAlias;
                g.FillEllipse(new SolidBrush(color), 1, 1, 30, 30);
                g.TextRenderingHint = Text.TextRenderingHint.AntiAlias;
                g.DrawString(glyph, new Font("Segoe UI", 22, FontStyle.Bold, GraphicsUnit.Pixel), Brushes.White, new RectangleF(0, 0, 32, 32),
                    new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center });
            }
            return new Icon(b);
        }
        public static Icon Error { get; } = Make("×", Color.FromArgb(200, 40, 40));
        public static Icon Warning { get; } = Make("!", Color.FromArgb(220, 150, 0));
        public static Icon Information { get; } = Make("i", Color.FromArgb(30, 110, 200));
        public static Icon Question { get; } = Make("?", Color.FromArgb(30, 110, 200));
        public static Icon Exclamation => Warning;
        public static Icon Asterisk => Information;
        public static Icon Hand => Error;
    }

    public static class ImageAnimator
    {
        private static readonly ConditionalTable started = new();
        private sealed class ConditionalTable { public readonly Runtime.CompilerServices.ConditionalWeakTable<Image, object> Map = []; }

        public static bool CanAnimate(Image image) => image is { IsDisposed: false } && image.FrameCount > 1;
        public static void Animate(Image image, EventHandler onFrameChanged)
        {
            if (CanAnimate(image) && !started.Map.TryGetValue(image, out _)) started.Map.Add(image, Environment.TickCount64);
        }
        public static void StopAnimate(Image image, EventHandler onFrameChanged) { if (image != null) started.Map.Remove(image); }

        public static void UpdateFrames(Image image)
        {
            if (image is not { IsDisposed: false } || !started.Map.TryGetValue(image, out object start)) return;
            int count = image.FrameCount, total = 0;
            for (int i = 0; i < count; i++) total += image.FrameDelay(i);
            count = image.FrameCount;
            if (total <= 0 || count < 2) return;
            long t = (Environment.TickCount64 - (long)start) % total;
            int frame = 0;
            while (frame < count - 1 && (t -= image.FrameDelay(frame)) >= 0) frame++;
            image.SelectActiveFrame(FrameDimension.Time, frame);
        }
        public static void UpdateFrames() { }
    }
}
