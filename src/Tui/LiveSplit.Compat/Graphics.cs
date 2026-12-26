// Graphics forwards everything that is drawn to a sink. By default there is none, which lets the original
// components lay themselves out without producing pixels. The terminal frontend plugs in a rasterizer.

using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace System.Drawing
{
    public interface IGraphicsSink
    {
        void FillRectangle(Brush brush, RectangleF rect);
        void FillPolygon(Brush brush, PointF[] points);
        void FillEllipse(Brush brush, RectangleF rect);
        void DrawLine(Pen pen, PointF from, PointF to);
        void DrawImage(Image image, RectangleF rect);
        void DrawString(string text, Font font, Brush brush, RectangleF rect, StringFormat format);
    }

    public sealed class Graphics : IDisposable
    {
        /// <summary>Text is measured as if every character occupied a cell of this size.</summary>
        public const float CellWidth = 8, CellHeight = 16;

        private readonly IGraphicsSink sink;
        private Matrix3x2 transform = Matrix3x2.Identity;

        public Graphics(IGraphicsSink sink = null) { this.sink = sink; }
        public static Graphics FromImage(Image image) => new();
        public static Graphics FromHwnd(IntPtr handle) => new();

        public Drawing2D.Matrix Transform { get => new(transform); set => transform = value.Value; }
        public Region Clip { get; set; } = new();
        public RectangleF ClipBounds => new(0, 0, 100000, 100000);
        public Drawing2D.SmoothingMode SmoothingMode { get; set; }
        public Drawing2D.InterpolationMode InterpolationMode { get; set; }
        public Drawing2D.CompositingMode CompositingMode { get; set; }
        public Drawing2D.CompositingQuality CompositingQuality { get; set; }
        public Drawing2D.PixelOffsetMode PixelOffsetMode { get; set; }
        public Text.TextRenderingHint TextRenderingHint { get; set; }
        public float DpiX => 96;
        public float DpiY => 96;

        public void TranslateTransform(float x, float y) => transform = Matrix3x2.CreateTranslation(x, y) * transform;
        public void ScaleTransform(float x, float y) => transform = Matrix3x2.CreateScale(x, y) * transform;
        public void ResetTransform() => transform = Matrix3x2.Identity;
        public void IntersectClip(RectangleF rect) { }
        public void IntersectClip(Rectangle rect) { }
        public void IntersectClip(Region region) { }
        public void ResetClip() { }
        public void SetClip(RectangleF rect) { }
        public void Clear(Color color) { }
        public Drawing2D.GraphicsState Save() => new() { Transform = transform };
        public void Restore(Drawing2D.GraphicsState state) => transform = state.Transform;
        public void Dispose() { }

        private PointF Map(float x, float y)
        {
            var v = Vector2.Transform(new Vector2(x, y), transform);
            return new PointF(v.X, v.Y);
        }

        private RectangleF Map(RectangleF r)
        {
            PointF a = Map(r.Left, r.Top), b = Map(r.Right, r.Bottom);
            return RectangleF.FromLTRB(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Max(a.X, b.X), Math.Max(a.Y, b.Y));
        }

        public void FillRectangle(Brush brush, RectangleF rect) => sink?.FillRectangle(brush, Map(rect));
        public void FillRectangle(Brush brush, float x, float y, float w, float h) => FillRectangle(brush, new RectangleF(x, y, w, h));
        public void FillRectangle(Brush brush, Rectangle rect) => FillRectangle(brush, (RectangleF)rect);
        public void DrawRectangle(Pen pen, float x, float y, float w, float h)
        {
            DrawLine(pen, x, y, x + w, y);
            DrawLine(pen, x + w, y, x + w, y + h);
            DrawLine(pen, x + w, y + h, x, y + h);
            DrawLine(pen, x, y + h, x, y);
        }

        public void DrawLine(Pen pen, float x1, float y1, float x2, float y2) => sink?.DrawLine(pen, Map(x1, y1), Map(x2, y2));
        public void DrawLine(Pen pen, PointF a, PointF b) => DrawLine(pen, a.X, a.Y, b.X, b.Y);
        public void DrawLines(Pen pen, PointF[] points)
        {
            for (int i = 1; i < points.Length; i++)
            {
                DrawLine(pen, points[i - 1], points[i]);
            }
        }

        public void FillPolygon(Brush brush, PointF[] points) => sink?.FillPolygon(brush, [.. points.Select(p => Map(p.X, p.Y))]);
        public void FillEllipse(Brush brush, float x, float y, float w, float h) => sink?.FillEllipse(brush, Map(new RectangleF(x, y, w, h)));
        public void FillEllipse(Brush brush, RectangleF r) => FillEllipse(brush, r.X, r.Y, r.Width, r.Height);
        public void DrawEllipse(Pen pen, float x, float y, float w, float h) { }

        public void DrawImage(Image image, float x, float y, float w, float h) => sink?.DrawImage(image, Map(new RectangleF(x, y, w, h)));
        public void DrawImage(Image image, float x, float y) => DrawImage(image, x, y, image.Width, image.Height);
        public void DrawImage(Image image, RectangleF rect) => DrawImage(image, rect.X, rect.Y, rect.Width, rect.Height);
        public void DrawImage(Image image, Rectangle rect) => DrawImage(image, (RectangleF)rect);
        public void DrawImage(Image image, Rectangle dest, int sx, int sy, int sw, int sh, GraphicsUnit unit) => DrawImage(image, dest);
        public void DrawImage(Image image, Rectangle dest, int sx, int sy, int sw, int sh, GraphicsUnit unit, Imaging.ImageAttributes a) => DrawImage(image, dest);
        public void DrawImage(Image image, RectangleF dest, RectangleF src, GraphicsUnit unit) => DrawImage(image, dest);
        public void DrawImageUnscaled(Image image, int x, int y) => DrawImage(image, x, y);

        public void DrawString(string text, Font font, Brush brush, RectangleF rect, StringFormat format = null)
        {
            if (sink == null || string.IsNullOrEmpty(text))
            {
                return;
            }

            // An unbounded layout rectangle would turn into infinities when transformed.
            rect.Width = Math.Min(rect.Width, 100000);
            rect.Height = Math.Min(rect.Height, 100000);
            sink.DrawString(text, font, brush, Map(rect), format ?? new StringFormat());
        }

        public void DrawString(string text, Font font, Brush brush, float x, float y, StringFormat format = null)
            => DrawString(text, font, brush, new RectangleF(x, y, 100000, 100000), format);

        public void DrawPath(Pen pen, Drawing2D.GraphicsPath path) { }
        public void FillPath(Brush brush, Drawing2D.GraphicsPath path)
        {
            foreach ((string text, RectangleF rect, StringFormat format) in path.Strings)
            {
                DrawString(text, SystemFonts.DefaultFont, brush, rect, format);
            }
        }

        public SizeF MeasureString(string text, Font font) => new((text ?? "").Length * CellWidth, CellHeight);
        public SizeF MeasureString(string text, Font font, int width) => MeasureString(text, font);
        public SizeF MeasureString(string text, Font font, int width, StringFormat format) => MeasureString(text, font);
        public SizeF MeasureString(string text, Font font, SizeF area) => MeasureString(text, font);
        public SizeF MeasureString(string text, Font font, SizeF area, StringFormat format) => MeasureString(text, font);
    }
}

namespace System.Drawing.Drawing2D
{
    public enum SmoothingMode { Default, HighSpeed, HighQuality, None, AntiAlias }
    public enum InterpolationMode { Default, Low, High, Bilinear, Bicubic, NearestNeighbor, HighQualityBilinear, HighQualityBicubic }
    public enum CompositingMode { SourceOver, SourceCopy }
    public enum CompositingQuality { Default, HighSpeed, HighQuality }
    public enum PixelOffsetMode { Default, HighSpeed, HighQuality, None, Half }
    public enum LineJoin { Miter, Bevel, Round }
    public enum LineCap { Flat, Square, Round }
    public enum WrapMode { Tile, TileFlipX, TileFlipY, TileFlipXY, Clamp }
    public enum LinearGradientMode { Horizontal, Vertical }

    public sealed class GraphicsState { internal Matrix3x2 Transform; }

    public sealed class Matrix(Matrix3x2 value) : IDisposable
    {
        public Matrix() : this(Matrix3x2.Identity) { }
        internal Matrix3x2 Value { get; private set; } = value;
        public float[] Elements => [Value.M11, Value.M12, Value.M21, Value.M22, Value.M31, Value.M32];
        public float OffsetX => Value.M31;
        public float OffsetY => Value.M32;
        public void Translate(float x, float y) => Value = Matrix3x2.CreateTranslation(x, y) * Value;
        public void Scale(float x, float y) => Value = Matrix3x2.CreateScale(x, y) * Value;
        public void TransformPoints(PointF[] points)
        {
            for (int i = 0; i < points.Length; i++)
            {
                var v = Vector2.Transform(new Vector2(points[i].X, points[i].Y), Value);
                points[i] = new PointF(v.X, v.Y);
            }
        }
        public void TransformPoints(Point[] points)
        {
            for (int i = 0; i < points.Length; i++)
            {
                var v = Vector2.Transform(new Vector2(points[i].X, points[i].Y), Value);
                points[i] = new Point((int)v.X, (int)v.Y);
            }
        }
        public Matrix Clone() => new(Value);
        public void Dispose() { }
    }

    public sealed class LinearGradientBrush : Brush
    {
        public Color[] LinearColors { get; set; }
        private readonly bool horizontal;

        public LinearGradientBrush(PointF from, PointF to, Color a, Color b)
        {
            LinearColors = [a, b];
            horizontal = Math.Abs(to.X - from.X) > Math.Abs(to.Y - from.Y);
        }

        public LinearGradientBrush(RectangleF rect, Color a, Color b, LinearGradientMode mode)
        {
            LinearColors = [a, b];
            horizontal = mode == LinearGradientMode.Horizontal;
        }

        public LinearGradientBrush(Rectangle rect, Color a, Color b, LinearGradientMode mode) : this((RectangleF)rect, a, b, mode) { }

        public override object Clone() => MemberwiseClone();

        public override Color ColorAt(float x, float y)
        {
            float t = Math.Clamp(horizontal ? x : y, 0, 1);
            Color a = LinearColors[0], b = LinearColors[1];
            int Mix(byte p, byte q) => (int)MathF.Round(p + ((q - p) * t));
            return Color.FromArgb(Mix(a.A, b.A), Mix(a.R, b.R), Mix(a.G, b.G), Mix(a.B, b.B));
        }
    }

    public sealed class GraphicsPath : IDisposable
    {
        internal List<(string, RectangleF, StringFormat)> Strings { get; } = [];
        public void AddString(string s, FontFamily family, int style, float size, RectangleF rect, StringFormat format) => Strings.Add((s, rect, new StringFormat(format)));
        public void AddLine(float x1, float y1, float x2, float y2) { }
        public void AddEllipse(float x, float y, float w, float h) { }
        public void CloseFigure() { }
        public void Reset() => Strings.Clear();
        public void Dispose() { }
    }
}
