using SkiaSharp;

namespace System.Drawing.Drawing2D
{
    public sealed class Matrix : IDisposable
    {
        internal SKMatrix M;
        public Matrix() => M = SKMatrix.Identity;
        internal Matrix(SKMatrix m) => M = m;
        public Matrix(float m11, float m12, float m21, float m22, float dx, float dy)
            => M = new SKMatrix(m11, m21, dx, m12, m22, dy, 0, 0, 1);

        public float[] Elements => [M.ScaleX, M.SkewY, M.SkewX, M.ScaleY, M.TransX, M.TransY];
        public float OffsetX => M.TransX;
        public float OffsetY => M.TransY;
        public bool IsIdentity => M.IsIdentity;
        public Matrix Clone() => new(M);
        public void Reset() => M = SKMatrix.Identity;
        public void Translate(float x, float y, MatrixOrder order = MatrixOrder.Prepend) => Apply(SKMatrix.CreateTranslation(x, y), order);
        public void Scale(float x, float y, MatrixOrder order = MatrixOrder.Prepend) => Apply(SKMatrix.CreateScale(x, y), order);
        public void Rotate(float angle, MatrixOrder order = MatrixOrder.Prepend) => Apply(SKMatrix.CreateRotationDegrees(angle), order);
        public void Multiply(Matrix m, MatrixOrder order = MatrixOrder.Prepend) => Apply(m.M, order);
        public void Invert() => M = M.Invert();
        internal void Apply(SKMatrix m, MatrixOrder order) => M = order == MatrixOrder.Prepend ? SKMatrix.Concat(M, m) : SKMatrix.Concat(m, M);

        public void TransformPoints(PointF[] pts)
        {
            for (int i = 0; i < pts.Length; i++)
            {
                SKPoint p = M.MapPoint(pts[i].X, pts[i].Y);
                pts[i] = new PointF(p.X, p.Y);
            }
        }

        public void Dispose() { }
    }
}
