using SkiaSharp;
using System.Collections.Generic;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;

namespace System.Drawing
{
    public sealed class Graphics : MarshalByRefObject, IDisposable
    {
        internal readonly SKCanvas Canvas;
        internal readonly SKMatrix Base;          // device scale of the window (HiDPI) and position of the control
        private readonly SKRectI device;
        private readonly Bitmap target;
        private readonly SKSurface targetSurface;
        private readonly int saveCount;
        private SKMatrix transform = SKMatrix.Identity;
        private Region clip = new();              // in coordinates before Base
        private bool stateDirty = true;
        private SKMatrix deviceMatrix;            // Base * transform, without the half pixel offset

        internal Graphics(SKCanvas canvas, SKMatrix baseMatrix, SKRectI deviceBounds)
        {
            Canvas = canvas;
            Base = baseMatrix;
            device = deviceBounds;
            saveCount = canvas.Save();
        }

        private Graphics(Bitmap bitmap)
        {
            target = bitmap;
            var info = new SKImageInfo(bitmap.Width, bitmap.Height, SKColorType.Bgra8888, SKAlphaType.Premul);
            targetSurface = SKSurface.Create(info);
            Canvas = targetSurface.Canvas;
            Base = SKMatrix.Identity;
            device = info.Rect;
            Canvas.Clear(SKColors.Transparent);
            using (var p = new SKPaint { BlendMode = SKBlendMode.Src }) Canvas.DrawImage(bitmap.Snapshot(), 0, 0, SKSamplingOptions.Default, p);
            saveCount = Canvas.Save();
        }

        public static Graphics FromImage(Image image) => new((Bitmap)image);
        private static readonly Lazy<Graphics> measuring = new(() => new Graphics(new Bitmap(1, 1)));
        internal static Graphics Measuring => measuring.Value;
        public static Graphics FromHwnd(IntPtr h) => new(new Bitmap(1, 1));

        public SmoothingMode SmoothingMode { get; set; }
        public TextRenderingHint TextRenderingHint { get; set; }
        public CompositingMode CompositingMode { get; set; }
        /// <summary>Informational: linear-light blending is a property of the window surface, see WindowSurface.</summary>
        public CompositingQuality CompositingQuality { get; set; }
        public InterpolationMode InterpolationMode { get; set; } = InterpolationMode.Bilinear;
        public PixelOffsetMode PixelOffsetMode { get; set; }
        public int TextContrast { get; set; } = 4;
        public float DpiX => target?.HorizontalResolution ?? 96;
        public float DpiY => target?.VerticalResolution ?? 96;
        public GraphicsUnit PageUnit { get; set; } = GraphicsUnit.Display;

        #region State
        public Matrix Transform { get => new(transform); set { transform = value.M; stateDirty = true; } }
        public void ResetTransform() { transform = SKMatrix.Identity; stateDirty = true; }
        public void TranslateTransform(float x, float y, MatrixOrder order = MatrixOrder.Prepend) => Apply(SKMatrix.CreateTranslation(x, y), order);
        public void ScaleTransform(float x, float y, MatrixOrder order = MatrixOrder.Prepend) => Apply(SKMatrix.CreateScale(x, y), order);
        public void RotateTransform(float a, MatrixOrder order = MatrixOrder.Prepend) => Apply(SKMatrix.CreateRotationDegrees(a), order);
        public void MultiplyTransform(Matrix m, MatrixOrder order = MatrixOrder.Prepend) => Apply(m.M, order);
        private void Apply(SKMatrix m, MatrixOrder order)
        {
            transform = order == MatrixOrder.Prepend ? SKMatrix.Concat(transform, m) : SKMatrix.Concat(m, transform);
            stateDirty = true;
        }

        public Region Clip
        {
            get => clip.Transformed(transform.Invert());
            set { clip = value.Transformed(transform); stateDirty = true; }
        }
        public RectangleF ClipBounds => Clip.GetBounds(this);
        public RectangleF VisibleClipBounds => ClipBounds;
        public void SetClip(Rectangle r) => SetClip((RectangleF)r);
        public void SetClip(RectangleF r) => Clip = new Region(r);
        public void ResetClip() { clip = new Region(); stateDirty = true; }
        public void IntersectClip(RectangleF r) { clip = clip.Clone(); clip.Intersect(Region.Map(r, transform)); stateDirty = true; }
        public void IntersectClip(Rectangle r) => IntersectClip((RectangleF)r);
        public void IntersectClip(Region r) { clip = clip.Clone(); clip.Intersect(r.Transformed(transform)); stateDirty = true; }

        public GraphicsState Save() => new() { Transform = transform, Clip = clip, Smoothing = SmoothingMode, Hint = TextRenderingHint, Mode = CompositingMode, Interpolation = InterpolationMode, Offset = PixelOffsetMode };
        public void Restore(GraphicsState s)
        {
            transform = s.Transform; clip = s.Clip; SmoothingMode = s.Smoothing; TextRenderingHint = s.Hint; CompositingMode = s.Mode;
            InterpolationMode = s.Interpolation; PixelOffsetMode = s.Offset; stateDirty = true;
        }

        private bool HalfPixelOffset => PixelOffsetMode is PixelOffsetMode.Half or PixelOffsetMode.HighQuality;

        // GDI+ puts pixel centres on integer coordinates unless told otherwise; Skia puts them on halves.
        private float Offset => HalfPixelOffset ? 0f : 0.5f;

        private void Prepare()
        {
            if (!stateDirty) return;
            stateDirty = false;
            deviceMatrix = SKMatrix.Concat(Base, transform);
            Canvas.RestoreToCount(saveCount);
            Canvas.Save();
            if (!clip.Infinite)
            {
                if (clip.Rects.Count == 1) Canvas.ClipRect(PixelRect(clip.Rects[0], Base), SKClipOperation.Intersect, false);
                else
                {
                    using var region = new SKRegion();
                    foreach (RectangleF r in clip.Rects) region.Op(SKRectI.Round(PixelRect(r, Base)), SKRegionOperation.Union);
                    Canvas.ClipRegion(region);
                }
            }
        }

        /// <summary>The whole pixels whose centres lie inside a rectangle.</summary>
        private SKRect PixelRect(RectangleF r, SKMatrix m)
        {
            SKRect d = m.MapRect(r.ToSK());
            float o = HalfPixelOffset ? 0.5f : 0f;
            const float eps = 1e-3f;
            return new SKRect(MathF.Ceiling(d.Left - o - eps), MathF.Ceiling(d.Top - o - eps), MathF.Ceiling(d.Right - o - eps), MathF.Ceiling(d.Bottom - o - eps));
        }

        private SKMatrix ShapeMatrix() => SKMatrix.Concat(SKMatrix.CreateTranslation(Offset, Offset), deviceMatrix);
        private bool Antialias => SmoothingMode is SmoothingMode.AntiAlias or SmoothingMode.HighQuality;
        private float ScaleOf(SKMatrix m) => MathF.Sqrt(MathF.Abs((m.ScaleX * m.ScaleY) - (m.SkewX * m.SkewY)));

        private SKPaint Paint(Brush brush)
        {
            var paint = new SKPaint { IsAntialias = Antialias, BlendMode = CompositingMode == CompositingMode.SourceCopy ? SKBlendMode.Src : SKBlendMode.SrcOver };
            brush.Apply(paint);
            return paint;
        }

        private SKPaint Paint(Pen pen)
        {
            var paint = new SKPaint { IsAntialias = Antialias, BlendMode = CompositingMode == CompositingMode.SourceCopy ? SKBlendMode.Src : SKBlendMode.SrcOver };
            pen.Apply(paint, ScaleOf(deviceMatrix));
            return paint;
        }

        /// <summary>Prepares clipping and returns the matrix for drawing user interface text on whole pixels.</summary>
        internal SKMatrix TextMatrix() { Prepare(); return deviceMatrix; }

        private void WithMatrix(SKMatrix m, Action<SKCanvas> draw)
        {
            Canvas.SetMatrix(in m);
            draw(Canvas);
        }
        #endregion

        #region Shapes
        public void Clear(Color c) { Prepare(); Canvas.Clear(c.ToSK()); }

        public void FillRectangle(Brush b, float x, float y, float w, float h)
        {
            if (w <= 0 || h <= 0) return;
            Prepare();
            using SKPaint p = Paint(b);
            var rect = new RectangleF(x, y, w, h);
            if (!Antialias && deviceMatrix.SkewX == 0)
            {
                // Aliased fill: whole pixels, but the brush keeps its unrounded coordinates.
                SKRect d = PixelRect(rect, deviceMatrix);
                if (p.Shader != null) p.Shader = p.Shader.WithLocalMatrix(ShapeMatrix());
                WithMatrix(SKMatrix.Identity, c => c.DrawRect(d, p));
                return;
            }
            WithMatrix(ShapeMatrix(), c => c.DrawRect(rect.ToSK(), p));
        }
        public void FillRectangle(Brush b, RectangleF r) => FillRectangle(b, r.X, r.Y, r.Width, r.Height);
        public void FillRectangle(Brush b, Rectangle r) => FillRectangle(b, r.X, r.Y, r.Width, r.Height);
        public void FillRectangle(Brush b, int x, int y, int w, int h) => FillRectangle(b, (float)x, y, w, h);
        public void FillRectangles(Brush b, RectangleF[] rects) { foreach (RectangleF r in rects) FillRectangle(b, r); }

        public void DrawRectangle(Pen pen, float x, float y, float w, float h) { Prepare(); using SKPaint p = Paint(pen); WithMatrix(ShapeMatrix(), c => c.DrawRect(new SKRect(x, y, x + w, y + h), p)); }
        public void DrawRectangle(Pen pen, int x, int y, int w, int h) => DrawRectangle(pen, (float)x, y, w, h);
        public void DrawRectangle(Pen pen, Rectangle r) => DrawRectangle(pen, (float)r.X, r.Y, r.Width, r.Height);

        public void DrawLine(Pen pen, float x1, float y1, float x2, float y2) { Prepare(); using SKPaint p = Paint(pen); WithMatrix(ShapeMatrix(), c => c.DrawLine(x1, y1, x2, y2, p)); }
        public void DrawLine(Pen pen, int x1, int y1, int x2, int y2) => DrawLine(pen, (float)x1, y1, x2, y2);
        public void DrawLine(Pen pen, PointF a, PointF b) => DrawLine(pen, a.X, a.Y, b.X, b.Y);
        public void DrawLine(Pen pen, Point a, Point b) => DrawLine(pen, (float)a.X, a.Y, b.X, b.Y);

        private static SKPath Poly(PointF[] pts, bool close)
        {
            using var b = new SKPathBuilder();
            b.MoveTo(pts[0].ToSK());
            for (int i = 1; i < pts.Length; i++) b.LineTo(pts[i].ToSK());
            if (close) b.Close();
            return b.Detach();
        }

        public void DrawLines(Pen pen, PointF[] pts) { Prepare(); using SKPaint p = Paint(pen); using SKPath path = Poly(pts, false); WithMatrix(ShapeMatrix(), c => c.DrawPath(path, p)); }
        public void DrawLines(Pen pen, Point[] pts) => DrawLines(pen, Array.ConvertAll(pts, x => (PointF)x));
        public void DrawPolygon(Pen pen, PointF[] pts) { Prepare(); using SKPaint p = Paint(pen); using SKPath path = Poly(pts, true); WithMatrix(ShapeMatrix(), c => c.DrawPath(path, p)); }
        public void FillPolygon(Brush b, PointF[] pts)
        {
            if (pts.Length < 3) return;
            Prepare();
            using SKPaint p = Paint(b);
            using SKPath path = Poly(pts, true);
            path.FillType = SKPathFillType.EvenOdd;
            WithMatrix(ShapeMatrix(), c => c.DrawPath(path, p));
        }
        public void FillPolygon(Brush b, Point[] pts) => FillPolygon(b, Array.ConvertAll(pts, x => (PointF)x));

        public void FillEllipse(Brush b, float x, float y, float w, float h) { Prepare(); using SKPaint p = Paint(b); WithMatrix(ShapeMatrix(), c => c.DrawOval(new SKRect(x, y, x + w, y + h), p)); }
        public void FillEllipse(Brush b, int x, int y, int w, int h) => FillEllipse(b, (float)x, y, w, h);
        public void FillEllipse(Brush b, Rectangle r) => FillEllipse(b, (float)r.X, r.Y, r.Width, r.Height);
        public void FillEllipse(Brush b, RectangleF r) => FillEllipse(b, r.X, r.Y, r.Width, r.Height);
        public void DrawEllipse(Pen pen, float x, float y, float w, float h) { Prepare(); using SKPaint p = Paint(pen); WithMatrix(ShapeMatrix(), c => c.DrawOval(new SKRect(x, y, x + w, y + h), p)); }
        public void DrawEllipse(Pen pen, int x, int y, int w, int h) => DrawEllipse(pen, (float)x, y, w, h);
        public void DrawEllipse(Pen pen, Rectangle r) => DrawEllipse(pen, (float)r.X, r.Y, r.Width, r.Height);

        public void FillPath(Brush b, GraphicsPath path) { Prepare(); using SKPaint p = Paint(b); using SKPath s = path.Snapshot(); WithMatrix(ShapeMatrix(), c => c.DrawPath(s, p)); }
        public void DrawPath(Pen pen, GraphicsPath path) { Prepare(); using SKPaint p = Paint(pen); using SKPath s = path.Snapshot(); WithMatrix(ShapeMatrix(), c => c.DrawPath(s, p)); }
        #endregion

        #region Images
        public void DrawImage(Image image, RectangleF dest, RectangleF src, ImageAttributes attributes)
        {
            if (image == null) throw new ArgumentNullException(nameof(image));
            if (dest.Width <= 0 || dest.Height <= 0 || src.Width <= 0 || src.Height <= 0) return;
            Prepare();
            using var paint = new SKPaint { BlendMode = CompositingMode == CompositingMode.SourceCopy ? SKBlendMode.Src : SKBlendMode.SrcOver };
            ColorMatrix cm = attributes?.Matrix;
            if (cm != null)
            {
                if (cm.IsOpacityOnly) paint.Color = SKColors.White.WithAlpha((byte)Math.Clamp((int)MathF.Round(cm.Matrix33 * 255), 0, 255));
                else paint.ColorFilter = cm.ToFilter();
            }

            SKRect mapped = deviceMatrix.MapRect(dest.ToSK());
            SKRect pixels = PixelRect(dest, deviceMatrix);
            SKImage source = image.Snapshot();
            bool highQuality = InterpolationMode is InterpolationMode.High or InterpolationMode.HighQualityBicubic or InterpolationMode.HighQualityBilinear;
            bool identity = mapped.Width == src.Width && mapped.Height == src.Height && mapped.Left == MathF.Floor(mapped.Left) && mapped.Top == MathF.Floor(mapped.Top)
                && src.X == MathF.Floor(src.X) && src.Y == MathF.Floor(src.Y);

            if (identity || InterpolationMode == InterpolationMode.NearestNeighbor)
            {
                Canvas.SetMatrix(SKMatrix.Identity);
                Canvas.DrawImage(source, src.ToSK(), identity ? mapped : pixels, new SKSamplingOptions(SKFilterMode.Nearest), paint);
                return;
            }

            if (highQuality)
            {
                // Resampled on the CPU once; GPU filters have no equivalent of GDI+'s prefiltered bicubic.
                int w = (int)pixels.Width, h = (int)pixels.Height;
                if (w <= 0 || h <= 0) return;
                using SKBitmap scaled = Resampler.Resize(image, src, w, h);
                using SKImage si = SKImage.FromBitmap(scaled);
                Canvas.SetMatrix(SKMatrix.Identity);
                Canvas.DrawImage(si, pixels.Left, pixels.Top, new SKSamplingOptions(SKFilterMode.Nearest), paint);
                return;
            }

            // Source pixel centres are on integers too, hence the additional half source pixel.
            float o = Offset;
            var local = new SKMatrix(mapped.Width / src.Width, 0, mapped.Left + o - ((src.X + o) * mapped.Width / src.Width),
                0, mapped.Height / src.Height, mapped.Top + o - ((src.Y + o) * mapped.Height / src.Height), 0, 0, 1);
            paint.Shader = SKShader.CreateImage(source, SKShaderTileMode.Clamp, SKShaderTileMode.Clamp, new SKSamplingOptions(SKFilterMode.Linear), local);
            Canvas.SetMatrix(SKMatrix.Identity);
            Canvas.DrawRect(pixels, paint);
        }

        public void DrawImage(Image i, Rectangle dest, float sx, float sy, float sw, float sh, GraphicsUnit u, ImageAttributes a = null) => DrawImage(i, dest, new RectangleF(sx, sy, sw, sh), a);
        public void DrawImage(Image i, Rectangle dest, int sx, int sy, int sw, int sh, GraphicsUnit u, ImageAttributes a = null) => DrawImage(i, dest, new RectangleF(sx, sy, sw, sh), a);
        public void DrawImage(Image i, Rectangle dest, Rectangle src, GraphicsUnit u) => DrawImage(i, dest, src, (ImageAttributes)null);
        public void DrawImage(Image i, RectangleF dest, RectangleF src, GraphicsUnit u) => DrawImage(i, dest, src, (ImageAttributes)null);
        public void DrawImage(Image i, float x, float y, float w, float h) => DrawImage(i, new RectangleF(x, y, w, h), new RectangleF(0, 0, i.Width, i.Height), null);
        public void DrawImage(Image i, int x, int y, int w, int h) => DrawImage(i, (float)x, y, w, h);
        public void DrawImage(Image i, RectangleF r) => DrawImage(i, r.X, r.Y, r.Width, r.Height);
        public void DrawImage(Image i, Rectangle r) => DrawImage(i, (float)r.X, r.Y, r.Width, r.Height);
        public void DrawImage(Image i, float x, float y) => DrawImage(i, x, y, i.Width, i.Height);
        public void DrawImage(Image i, int x, int y) => DrawImage(i, (float)x, y, i.Width, i.Height);
        public void DrawImage(Image i, Point p) => DrawImage(i, (float)p.X, p.Y, i.Width, i.Height);
        public void DrawImageUnscaled(Image i, int x, int y) => DrawImage(i, (float)x, y, i.Width, i.Height);
        public void DrawIcon(Icon i, int x, int y) => DrawImage(i.ToBitmap(), x, y);
        public void DrawIcon(Icon i, Rectangle r) => DrawImage(i.ToBitmap(), r);
        #endregion

        #region Text
        public void DrawString(string s, Font font, Brush brush, float x, float y) => DrawString(s, font, brush, new RectangleF(x, y, 0, 0), null);
        public void DrawString(string s, Font font, Brush brush, PointF p) => DrawString(s, font, brush, new RectangleF(p, SizeF.Empty), null);
        public void DrawString(string s, Font font, Brush brush, PointF p, StringFormat f) => DrawString(s, font, brush, new RectangleF(p, SizeF.Empty), f);
        public void DrawString(string s, Font font, Brush brush, float x, float y, StringFormat f) => DrawString(s, font, brush, new RectangleF(x, y, 0, 0), f);
        public void DrawString(string s, Font font, Brush brush, RectangleF rect) => DrawString(s, font, brush, rect, null);

        public void DrawString(string s, Font font, Brush brush, RectangleF rect, StringFormat format)
        {
            if (string.IsNullOrEmpty(s)) return;
            float em = font.ToPixels(DpiY);
            float stretch = TextStretch(em);
            TextLayout.Result layout = TextLayout.Layout(s, font, em, rect, format ?? new StringFormat());
            DrawGlyphs(layout.Glyphs, em * stretch, brush);
            if (font.Underline || font.Strikeout)
            {
                float t = Math.Max(1, em / 14);
                foreach ((float x, float baseline, float width) in layout.LineInfo)
                {
                    if (font.Underline) FillRectangle(brush, x, baseline + (em * 0.1f), width, t);
                    if (font.Strikeout) FillRectangle(brush, x, baseline - (em * 0.28f), width, t);
                }
            }
        }

        /// <summary>
        /// GDI+ only rasterises text at whole pixel sizes. Everything concerning layout keeps the requested size.
        /// </summary>
        private float TextStretch(float em)
        {
            float device = em * ScaleOf(transform);
            return device < 1 ? 1 : MathF.Round(device) / device;
        }

        private void DrawGlyphs(List<TextLayout.Glyph> glyphs, float em, Brush brush)
        {
            Prepare();
            SKMatrix m = deviceMatrix;
            using SKPaint paint = Paint(brush);

            if (TextRenderingHint != TextRenderingHint.AntiAlias && target == null)
            {
                DrawHinted(glyphs, em, paint, m);
                return;
            }

            if (m.SkewX != 0 || m.SkewY != 0 || MathF.Abs(m.ScaleX - m.ScaleY) > 1e-4f * m.ScaleX)
            {
                using var builder = new SKPathBuilder();
                TextLayout.AddTo(builder, new TextLayout.Result { }, em);
                var r = new TextLayout.Result();
                r.Glyphs.AddRange(glyphs);
                TextLayout.AddTo(builder, r, em);
                using SKPath path = builder.Detach();
                path.FillType = SKPathFillType.Winding;
                paint.IsAntialias = true;
                WithMatrix(ShapeMatrix(), c => c.DrawPath(path, paint));
                return;
            }

            if (paint.Shader != null) paint.Shader = paint.Shader.WithLocalMatrix(ShapeMatrix());
            Canvas.SetMatrix(SKMatrix.Identity);
            var nearest = new SKSamplingOptions(SKFilterMode.Nearest);
            const int n = GlyphCache.Grid;
            foreach (TextLayout.Glyph g in glyphs)
            {
                // Quarter pixel positions: the nearest one horizontally, the next one down vertically.
                int fx = (int)MathF.Floor((((m.ScaleX * g.X) + m.TransX) * n) + 0.52f), fy = (int)MathF.Ceiling((((m.ScaleY * g.Y) + m.TransY) * n) - 0.04f);
                int ix = Floor(fx, n), iy = Floor(fy, n);
                GlyphCache.Mask mask = GlyphCache.Get(g.Face, g.Id, em * m.ScaleX, fx - (ix * n), fy - (iy * n));
                if (mask.Image != null) Canvas.DrawImage(mask.Image, ix + mask.Left, iy + mask.Top, nearest, paint);
            }
        }

        private static int Floor(int a, int b) => a >= 0 ? a / b : -((-a + b - 1) / b);

        /// <summary>Grid-fitted text, used for dialogs and for layouts with anti-aliasing switched off.</summary>
        private void DrawHinted(List<TextLayout.Glyph> glyphs, float em, SKPaint paint, SKMatrix m)
        {
            float scale = ScaleOf(m);
            if (paint.Shader != null) paint.Shader = paint.Shader.WithLocalMatrix(ShapeMatrix());
            Canvas.SetMatrix(SKMatrix.Identity);
            var ids = new ushort[1];
            foreach (TextLayout.Glyph g in glyphs)
            {
                using SKFont f = g.Face.CreateFont(em * scale);
                f.Hinting = SKFontHinting.Slight;
                f.Edging = TextRenderingHint == TextRenderingHint.ClearTypeGridFit ? SKFontEdging.SubpixelAntialias
                    : TextRenderingHint is TextRenderingHint.SingleBitPerPixel or TextRenderingHint.SingleBitPerPixelGridFit ? SKFontEdging.Alias : SKFontEdging.Antialias;
                f.LinearMetrics = false;
                SKPoint p = m.MapPoint(g.X, g.Y);
                ids[0] = g.Id;
                using var builder = new SKTextBlobBuilder();
                builder.AddPositionedRun(ids, f, [new SKPoint(p.X + 0.5f, MathF.Round(p.Y + 0.5f))]);
                using SKTextBlob blob = builder.Build();
                if (blob != null) Canvas.DrawText(blob, 0, 0, paint);
            }
        }

        public SizeF MeasureString(string s, Font font) => MeasureString(s, font, SizeF.Empty, null);
        public SizeF MeasureString(string s, Font font, int width) => MeasureString(s, font, new SizeF(width, 0), null);
        public SizeF MeasureString(string s, Font font, int width, StringFormat f) => MeasureString(s, font, new SizeF(width, 0), f);
        public SizeF MeasureString(string s, Font font, SizeF area) => MeasureString(s, font, area, null);
        public SizeF MeasureString(string s, Font font, PointF origin, StringFormat f) => MeasureString(s, font, SizeF.Empty, f);
        public SizeF MeasureString(string s, Font font, SizeF area, StringFormat f)
        {
            if (string.IsNullOrEmpty(s)) return SizeF.Empty;
            float em = font.ToPixels(DpiY);
            TextLayout.Result r = TextLayout.Layout(s, font, em, new RectangleF(PointF.Empty, area), f ?? new StringFormat(), true);
            return new SizeF(r.Width, r.Height);
        }
        #endregion

        public void Flush() => Canvas.Flush();
        public IntPtr GetHdc() => IntPtr.Zero;
        public void ReleaseHdc(IntPtr h) { }
        public void ReleaseHdc() { }

        public void Dispose()
        {
            Canvas.RestoreToCount(saveCount);
            if (target == null) return;
            using SKImage result = targetSurface.Snapshot();
            result.ReadPixels(target.Pixels.Info, target.Pixels.GetPixels(), target.Pixels.RowBytes, 0, 0);
            target.Changed();
            targetSurface.Dispose();
        }
    }

    public delegate bool DrawImageAbort(IntPtr data);
}

namespace System.Drawing.Drawing2D
{
    public sealed class GraphicsState
    {
        internal SKMatrix Transform;
        internal Region Clip;
        internal SmoothingMode Smoothing;
        internal TextRenderingHint Hint;
        internal CompositingMode Mode;
        internal InterpolationMode Interpolation;
        internal PixelOffsetMode Offset;
    }
}
