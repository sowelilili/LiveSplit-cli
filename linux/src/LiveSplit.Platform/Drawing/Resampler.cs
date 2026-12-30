using SkiaSharp;
using System.Threading.Tasks;

namespace System.Drawing
{
    /// <summary>Prefiltered bicubic resampling, equivalent to GDI+'s HighQualityBicubic.</summary>
    internal static class Resampler
    {
        private static float Kernel(float x)
        {
            const float a = -0.5f;
            x = MathF.Abs(x);
            if (x < 1) return (((a + 2) * x) - (a + 3)) * x * x + 1;
            return x < 2 ? (((((a * x) - (5 * a)) * x) + (8 * a)) * x) - (4 * a) : 0;
        }

        private static (int[] start, float[][] weights) Weights(float srcStart, float srcLength, int srcSize, int dst)
        {
            float ratio = srcLength / dst, support = Math.Max(1, ratio);
            var start = new int[dst];
            var weights = new float[dst][];
            for (int i = 0; i < dst; i++)
            {
                float centre = srcStart + ((i + 0.5f) * ratio) - 0.5f;
                int lo = (int)MathF.Ceiling(centre - (2 * support)), hi = (int)MathF.Floor(centre + (2 * support));
                var w = new float[hi - lo + 1];
                float sum = 0;
                for (int j = lo; j <= hi; j++) sum += w[j - lo] = Kernel((j - centre) / support);
                for (int j = 0; j < w.Length; j++) w[j] /= sum;
                start[i] = lo;
                weights[i] = w;
            }
            return (start, weights);
        }

        public static unsafe SKBitmap Resize(Image image, RectangleF src, int w, int h)
        {
            SKBitmap s = image.Pixels;
            int sw = s.Width, sh = s.Height;
            (int[] xs, float[][] xw) = Weights(src.X, src.Width, sw, w);
            (int[] ys, float[][] yw) = Weights(src.Y, src.Height, sh, h);
            var temp = new float[w * sh * 4];
            byte* sp = (byte*)s.GetPixels();
            int stride = s.RowBytes;
            Parallel.For(0, sh, y =>
            {
                byte* row = sp + (y * stride);
                for (int x = 0; x < w; x++)
                {
                    float b = 0, g = 0, r = 0, a = 0;
                    float[] k = xw[x];
                    for (int i = 0; i < k.Length; i++)
                    {
                        byte* p = row + (Math.Clamp(xs[x] + i, 0, sw - 1) * 4);
                        float f = k[i] * p[3];
                        b += f * p[0]; g += f * p[1]; r += f * p[2]; a += f;
                    }
                    int o = ((y * w) + x) * 4;
                    temp[o] = b; temp[o + 1] = g; temp[o + 2] = r; temp[o + 3] = a;
                }
            });
            var result = new SKBitmap(new SKImageInfo(w, h, SKColorType.Bgra8888, SKAlphaType.Unpremul));
            byte* dp = (byte*)result.GetPixels();
            int dstride = result.RowBytes;
            Parallel.For(0, h, y =>
            {
                float[] k = yw[y];
                for (int x = 0; x < w; x++)
                {
                    float b = 0, g = 0, r = 0, a = 0;
                    for (int i = 0; i < k.Length; i++)
                    {
                        int o = ((Math.Clamp(ys[y] + i, 0, sh - 1) * w) + x) * 4;
                        b += k[i] * temp[o]; g += k[i] * temp[o + 1]; r += k[i] * temp[o + 2]; a += k[i] * temp[o + 3];
                    }
                    byte* d = dp + (y * dstride) + (x * 4);
                    if (a <= 0.5f) { *(uint*)d = 0; continue; }
                    d[0] = B(b / a); d[1] = B(g / a); d[2] = B(r / a); d[3] = B(a);
                }
            });
            return result;
        }

        private static byte B(float v) => (byte)Math.Clamp((int)(v + 0.5f), 0, 255);
    }
}
