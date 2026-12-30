using SkiaSharp;
using System.Collections.Generic;
using System.Linq;

namespace System.Drawing
{
    /// <summary>A region made of axis-aligned rectangles, or the infinite region. LiveSplit never uses anything else.</summary>
    public sealed class Region : MarshalByRefObject, IDisposable
    {
        internal static readonly RectangleF InfiniteBounds = new(-4194304, -4194304, 8388608, 8388608);
        internal bool Infinite;
        internal readonly List<RectangleF> Rects = [];

        public Region() => Infinite = true;
        public Region(Rectangle r) => Rects.Add(r);
        public Region(RectangleF r) => Rects.Add(r);
        private Region(Region other) { Infinite = other.Infinite; Rects.AddRange(other.Rects); }

        public Region Clone() => new(this);
        public void MakeInfinite() { Infinite = true; Rects.Clear(); }
        public void MakeEmpty() { Infinite = false; Rects.Clear(); }

        public void Union(Region other)
        {
            if (Infinite || other.Infinite) { MakeInfinite(); return; }
            foreach (RectangleF r in other.Rects) Union(r);
        }

        public void Union(Rectangle r) => Union((RectangleF)r);
        public void Union(RectangleF r)
        {
            if (Infinite || Rects.Any(x => x.Contains(r))) return;
            Rects.RemoveAll(r.Contains);
            Rects.Add(r);
        }

        public void Intersect(Rectangle r) => Intersect((RectangleF)r);
        public void Intersect(RectangleF r)
        {
            if (Infinite) { Infinite = false; Rects.Add(r); return; }
            for (int i = Rects.Count - 1; i >= 0; i--)
            {
                var x = RectangleF.Intersect(Rects[i], r);
                if (x.Width <= 0 || x.Height <= 0) Rects.RemoveAt(i);
                else Rects[i] = x;
            }
        }

        public void Intersect(Region other)
        {
            if (other.Infinite) return;
            if (Infinite) { Infinite = false; Rects.AddRange(other.Rects); return; }
            var result = new List<RectangleF>();
            foreach (RectangleF a in Rects)
                foreach (RectangleF b in other.Rects)
                {
                    var x = RectangleF.Intersect(a, b);
                    if (x.Width > 0 && x.Height > 0) result.Add(x);
                }
            Rects.Clear();
            Rects.AddRange(result);
        }

        public void Translate(float dx, float dy)
        {
            for (int i = 0; i < Rects.Count; i++) Rects[i] = new RectangleF(Rects[i].X + dx, Rects[i].Y + dy, Rects[i].Width, Rects[i].Height);
        }

        public bool IsVisible(RectangleF r) => Infinite || Rects.Any(x => x.IntersectsWith(r));
        public bool IsVisible(Rectangle r) => IsVisible((RectangleF)r);
        public bool IsVisible(PointF p) => Infinite || Rects.Any(x => x.Contains(p));
        public bool IsInfinite(Graphics g) => Infinite;
        public bool IsEmpty(Graphics g) => !Infinite && Rects.Count == 0;

        public RectangleF GetBounds(Graphics g)
        {
            if (Infinite) return InfiniteBounds;
            return Rects.Count == 0 ? RectangleF.Empty : Rects.Aggregate(RectangleF.Union);
        }

        public RectangleF[] GetRegionScans(Drawing2D.Matrix matrix)
            => Infinite ? [InfiniteBounds] : [.. Rects.Select(r => Map(r, matrix.M))];

        internal static RectangleF Map(RectangleF r, SKMatrix m)
        {
            SKRect s = m.MapRect(new SKRect(r.Left, r.Top, r.Right, r.Bottom));
            return new RectangleF(s.Left, s.Top, s.Width, s.Height);
        }

        internal Region Transformed(SKMatrix m)
        {
            var result = new Region(this);
            for (int i = 0; i < result.Rects.Count; i++) result.Rects[i] = Map(result.Rects[i], m);
            return result;
        }

        public void Dispose() { }
    }
}
