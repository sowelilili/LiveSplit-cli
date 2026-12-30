using SkiaSharp;

namespace System.Drawing.Drawing2D
{
    public sealed class GraphicsPath : MarshalByRefObject, IDisposable
    {
        internal SKPathBuilder B = new();
        public FillMode FillMode { get; set; }
        internal SKPath Snapshot()
        {
            SKPath p = B.Snapshot();
            // Variable fonts have overlapping contours, so text is always filled non-zero.
            p.FillType = hasText || FillMode == FillMode.Winding ? SKPathFillType.Winding : SKPathFillType.EvenOdd;
            return p;
        }
        public GraphicsPath() { }
        public GraphicsPath(FillMode mode) => FillMode = mode;
        public void Reset() { B.Dispose(); B = new SKPathBuilder(); hasText = false; }
        internal bool hasText;
        public void AddString(string s, FontFamily family, int style, float emSize, RectangleF rect, StringFormat format)
        {
            hasText = true;
            TextLayout.AddTo(B, TextLayout.Layout(s, new Font(family, emSize, (FontStyle)style, GraphicsUnit.Pixel), emSize, rect, format ?? new StringFormat()), emSize);
        }
        public void AddString(string s, FontFamily family, int style, float emSize, PointF origin, StringFormat format)
            => AddString(s, family, style, emSize, new RectangleF(origin, SizeF.Empty), format);
        public void AddRectangle(RectangleF r) => B.AddRect(r.ToSK());
        public void AddRectangle(Rectangle r) => B.AddRect(r.ToSK());
        public void AddEllipse(RectangleF r) => B.AddOval(r.ToSK());
        public void AddEllipse(float x, float y, float w, float h) => B.AddOval(new SKRect(x, y, x + w, y + h));
        public void AddLine(PointF a, PointF b) { B.MoveTo(a.ToSK()); B.LineTo(b.ToSK()); }
        public void AddPolygon(PointF[] p) { B.MoveTo(p[0].ToSK()); for (int i = 1; i < p.Length; i++) B.LineTo(p[i].ToSK()); B.Close(); }
        public void CloseFigure() => B.Close();
        public RectangleF GetBounds() { using SKPath p = B.Snapshot(); SKRect b = p.TightBounds; return new RectangleF(b.Left, b.Top, b.Width, b.Height); }
        public void Dispose() => B.Dispose();
    }
}
