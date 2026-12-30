using SkiaSharp;
using System.Drawing.Drawing2D;

namespace System.Drawing
{
    internal static class SkConvert
    {
        /// <summary>System colours as in current Windows versions; .NET's built-in table for Linux is that of Windows XP.</summary>
        public static SKColor ToSK(this Color c) => !c.IsSystemColor ? new SKColor(c.R, c.G, c.B, c.A) : new SKColor(0xFF000000 | c.ToKnownColor() switch
        {
            KnownColor.Control or KnownColor.ButtonFace or KnownColor.MenuBar or KnownColor.InactiveBorder => 0xF0F0F0,
            KnownColor.Highlight or KnownColor.MenuHighlight or KnownColor.HotTrack => 0x0078D7,
            KnownColor.ControlDark or KnownColor.ButtonShadow => 0xA0A0A0,
            KnownColor.ControlLight => 0xE3E3E3,
            KnownColor.ControlDarkDark => 0x696969,
            KnownColor.GrayText => 0x6D6D6D,
            KnownColor.AppWorkspace => 0xABABAB,
            KnownColor.Info => 0xFFFFE1,
            _ => (uint)c.ToArgb() & 0xFFFFFF
        });
        public static SKRect ToSK(this RectangleF r) => new(r.Left, r.Top, r.Right, r.Bottom);
        public static SKRect ToSK(this Rectangle r) => new(r.Left, r.Top, r.Right, r.Bottom);
        public static SKPoint ToSK(this PointF p) => new(p.X, p.Y);
    }

    public abstract class Brush : MarshalByRefObject, ICloneable, IDisposable
    {
        internal abstract void Apply(SKPaint paint);
        public abstract object Clone();
        public void Dispose() { }
    }

    public sealed class SolidBrush : Brush
    {
        public Color Color { get; set; }
        public SolidBrush(Color color) => Color = color;
        internal override void Apply(SKPaint paint) => paint.Color = Color.ToSK();
        public override object Clone() => new SolidBrush(Color);
    }

    public sealed class TextureBrush : Brush
    {
        public Image Image { get; }
        public WrapMode WrapMode { get; set; }
        public TextureBrush(Image image, WrapMode mode = WrapMode.Tile) { Image = image; WrapMode = mode; }
        internal override void Apply(SKPaint paint)
        {
            paint.Color = SKColors.White;
            paint.Shader = SKShader.CreateImage(Image.Snapshot(), SKShaderTileMode.Repeat, SKShaderTileMode.Repeat);
        }
        public override object Clone() => new TextureBrush(Image, WrapMode);
    }

    public static class Brushes
    {
        public static Brush Transparent => new SolidBrush(Color.Transparent);
        public static Brush Black => new SolidBrush(Color.Black);
        public static Brush White => new SolidBrush(Color.White);
        public static Brush Gray => new SolidBrush(Color.Gray);
        public static Brush Red => new SolidBrush(Color.Red);
        public static Brush LightGray => new SolidBrush(Color.LightGray);
    }

    public static class SystemBrushes
    {
        public static Brush Control => new SolidBrush(SystemColors.Control);
        public static Brush ControlText => new SolidBrush(SystemColors.ControlText);
        public static Brush Window => new SolidBrush(SystemColors.Window);
        public static Brush WindowText => new SolidBrush(SystemColors.WindowText);
        public static Brush Highlight => new SolidBrush(SystemColors.Highlight);
        public static Brush HighlightText => new SolidBrush(SystemColors.HighlightText);
        public static Brush GrayText => new SolidBrush(SystemColors.GrayText);
        public static Brush FromSystemColor(Color c) => new SolidBrush(c);
    }

    public sealed class Pen : MarshalByRefObject, ICloneable, IDisposable
    {
        public object Clone() { var p = (Pen)MemberwiseClone(); p.Brush = (Brush)Brush.Clone(); return p; }
        public Color Color { get => ((SolidBrush)Brush).Color; set => Brush = new SolidBrush(value); }
        public Brush Brush { get; set; }
        public float Width { get; set; }
        public LineJoin LineJoin { get; set; }
        public LineCap StartCap { get; set; }
        public LineCap EndCap { get; set; }
        public DashStyle DashStyle { get; set; }
        public Pen(Color color, float width = 1f) { Brush = new SolidBrush(color); Width = width; }
        public Pen(Brush brush, float width = 1f) { Brush = brush; Width = width; }

        internal void Apply(SKPaint paint, float scale)
        {
            Brush.Apply(paint);
            paint.Style = SKPaintStyle.Stroke;
            // GDI+ never draws a pen thinner than one device pixel.
            paint.StrokeWidth = Math.Max(Width, scale > 0 ? 1f / scale : 1f);
            paint.StrokeJoin = LineJoin switch { LineJoin.Round => SKStrokeJoin.Round, LineJoin.Bevel => SKStrokeJoin.Bevel, _ => SKStrokeJoin.Miter };
            paint.StrokeMiter = 10;
            paint.StrokeCap = StartCap switch { LineCap.Round => SKStrokeCap.Round, LineCap.Square => SKStrokeCap.Square, _ => SKStrokeCap.Butt };
            if (DashStyle is DashStyle.Dash) paint.PathEffect = SKPathEffect.CreateDash([3 * Width, Width], 0);
            else if (DashStyle is DashStyle.Dot) paint.PathEffect = SKPathEffect.CreateDash([Width, Width], 0);
        }

        public void Dispose() { }
    }

    public static class Pens
    {
        public static Pen Black => new(Color.Black);
        public static Pen White => new(Color.White);
        public static Pen Gray => new(Color.Gray);
        public static Pen Transparent => new(Color.Transparent);
    }

    public static class SystemPens
    {
        public static Pen ControlText => new(SystemColors.ControlText);
        public static Pen ControlDark => new(SystemColors.ControlDark);
        public static Pen ControlDarkDark => new(SystemColors.ControlDarkDark);
        public static Pen ControlLightLight => new(SystemColors.ControlLightLight);
        public static Pen ControlLight => new(SystemColors.ControlLight);
        public static Pen Highlight => new(SystemColors.Highlight);
        public static Pen WindowText => new(SystemColors.WindowText);
    }
}

namespace System.Drawing.Drawing2D
{
    public sealed class ColorBlend
    {
        public Color[] Colors { get; set; }
        public float[] Positions { get; set; }
        public ColorBlend(int count = 1) { Colors = new Color[count]; Positions = new float[count]; }
    }

    public sealed class HatchBrush : Brush
    {
        private readonly Color fore, back;
        public HatchBrush(HatchStyle style, Color fore, Color back) { this.fore = fore; this.back = back; }
        internal override void Apply(SKPaint paint)
        {
            using var bmp = new SKBitmap(8, 8);
            for (int y = 0; y < 8; y++) for (int x = 0; x < 8; x++) bmp.SetPixel(x, y, ((x / 4) + (y / 4)) % 2 == 0 ? fore.ToSK() : back.ToSK());
            paint.Color = SKColors.White;
            paint.Shader = SKShader.CreateImage(SKImage.FromBitmap(bmp), SKShaderTileMode.Repeat, SKShaderTileMode.Repeat);
        }
        public override object Clone() => new HatchBrush(HatchStyle.LargeCheckerBoard, fore, back);
    }

    public sealed class LinearGradientBrush : Brush
    {
        private PointF p1, p2;
        public Color[] LinearColors { get; set; }
        public ColorBlend InterpolationColors { get; set; }
        public WrapMode WrapMode { get; set; }
        public bool GammaCorrection { get; set; }
        public RectangleF Rectangle => RectangleF.FromLTRB(Math.Min(p1.X, p2.X), Math.Min(p1.Y, p2.Y), Math.Max(p1.X, p2.X), Math.Max(p1.Y, p2.Y));

        public LinearGradientBrush(PointF a, PointF b, Color c1, Color c2) { p1 = a; p2 = b; LinearColors = [c1, c2]; }
        public LinearGradientBrush(Point a, Point b, Color c1, Color c2) : this((PointF)a, (PointF)b, c1, c2) { }
        public LinearGradientBrush(Rectangle r, Color c1, Color c2, LinearGradientMode mode) : this((RectangleF)r, c1, c2, mode) { }
        public LinearGradientBrush(RectangleF r, Color c1, Color c2, LinearGradientMode mode)
            : this(r.Location, mode == LinearGradientMode.Horizontal ? new PointF(r.Right, r.Top) : mode == LinearGradientMode.Vertical ? new PointF(r.Left, r.Bottom) : new PointF(r.Right, r.Bottom), c1, c2) { }
        public LinearGradientBrush(Rectangle r, Color c1, Color c2, float angle) : this((RectangleF)r, c1, c2, angle) { }
        public LinearGradientBrush(RectangleF r, Color c1, Color c2, float angle) : this(r, c1, c2, angle % 180 == 90 ? LinearGradientMode.Vertical : LinearGradientMode.Horizontal)
        {
            if (angle % 360 is 180 or 270) (p1, p2) = (p2, p1);
        }

        internal override void Apply(SKPaint paint)
        {
            paint.Color = SKColors.White;
            Color[] stops = InterpolationColors?.Colors ?? LinearColors;
            float[] positions = InterpolationColors?.Positions ?? [0f, 1f];

            if (Array.TrueForAll(stops, c => c.ToArgb() == stops[0].ToArgb()))
            {
                paint.Color = stops[0].ToSK();
                return;
            }

            // GDI+ interpolates non-premultiplied sRGB values, even when blending in linear light. Skia would
            // interpolate in the space of the target, so the ramp is subdivided finely enough not to matter.
            const int steps = 64;
            var colors = new SKColorF[((stops.Length - 1) * steps) + 1];
            var pos = new float[colors.Length];
            int n = 0;
            for (int s = 0; s < stops.Length - 1; s++)
            {
                for (int i = s == 0 ? 0 : 1; i <= steps; i++)
                {
                    float t = i / (float)steps;
                    Color a = stops[s], b = stops[s + 1];
                    colors[n] = new SKColorF(L(a.R, b.R, t), L(a.G, b.G, t), L(a.B, b.B, t), L(a.A, b.A, t));
                    pos[n++] = positions[s] + ((positions[s + 1] - positions[s]) * t);
                }
            }
            SKShaderTileMode tile = WrapMode switch { WrapMode.Tile => SKShaderTileMode.Repeat, WrapMode.Clamp => SKShaderTileMode.Clamp, _ => SKShaderTileMode.Mirror };
            paint.Shader = SKShader.CreateLinearGradient(p1.ToSK(), p2.ToSK(), colors, SKColorSpace.CreateSrgb(), pos, tile);
        }

        private static float L(byte a, byte b, float t) => (a + ((b - a) * t)) / 255f;
        public override object Clone() => new LinearGradientBrush(p1, p2, LinearColors[0], LinearColors[1]) { InterpolationColors = InterpolationColors, WrapMode = WrapMode };
    }
}
