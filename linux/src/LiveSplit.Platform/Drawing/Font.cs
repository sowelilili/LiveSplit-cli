using SkiaSharp;
using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;

namespace System.Drawing
{
    /// <summary>One concrete face (family + bold/italic), with the metrics GDI and GDI+ derive from the font tables.</summary>
    internal sealed class FontFace
    {
        public SKTypeface Typeface;
        public bool FakeBold, FakeItalic;
        public int EmHeight, Ascent, Descent, LineSpacing;
        private readonly SKFont unitFont;
        private readonly Dictionary<int, (FontFace face, ushort glyph)> map = [];
        private readonly Dictionary<ushort, float> advances = [];

        public FontFace(SKTypeface typeface, bool fakeBold, bool fakeItalic)
        {
            Typeface = typeface;
            FakeBold = fakeBold;
            FakeItalic = fakeItalic;
            EmHeight = typeface.UnitsPerEm > 0 ? typeface.UnitsPerEm : 1000;
            unitFont = CreateFont(EmHeight);
            isTrueType = typeface.GetTableSize(Tag("glyf")) > 0;

            int hheaAscent = 0, hheaDescent = 0, hheaGap = 0;
            if (typeface.TryGetTableData(Tag("hhea"), out byte[] hhea) && hhea.Length >= 10)
            {
                hheaAscent = I16(hhea, 4);
                hheaDescent = -I16(hhea, 6);
                hheaGap = I16(hhea, 8);
            }
            if (typeface.TryGetTableData(Tag("OS/2"), out byte[] os2) && os2.Length >= 78)
            {
                Ascent = BinaryPrimitives.ReadUInt16BigEndian(os2.AsSpan(74));
                Descent = BinaryPrimitives.ReadUInt16BigEndian(os2.AsSpan(76));
                // USE_TYPO_METRICS
                if ((I16(os2, 62) & 0x80) != 0 && I16(os2, 0) >= 4)
                {
                    Ascent = I16(os2, 68);
                    Descent = -I16(os2, 70);
                    hheaAscent = Ascent; hheaDescent = Descent; hheaGap = I16(os2, 72);
                }
            }
            if (Ascent + Descent == 0) (Ascent, Descent) = (hheaAscent, hheaDescent);
            if (Ascent + Descent == 0) (Ascent, Descent) = (EmHeight * 9 / 10, EmHeight / 4);
            // GDI's external leading rule.
            LineSpacing = Ascent + Descent + Math.Max(0, hheaGap - (Ascent + Descent - hheaAscent - hheaDescent));
        }

        private static uint Tag(string s) => ((uint)s[0] << 24) | ((uint)s[1] << 16) | ((uint)s[2] << 8) | s[3];
        private static short I16(byte[] b, int o) => BinaryPrimitives.ReadInt16BigEndian(b.AsSpan(o));

        /// <summary>
        /// The outline of a glyph at a whole pixel size as line segments (x0, y0, x1, y1, y pointing down), exactly like GDI for TrueType fonts.
        /// </summary>
        public float[] Outline(ushort glyph, int size)
        {
            lock (advances)
            {
                if (isTrueType && !FakeBold && !FakeItalic)
                {
                    outlines ??= FreeTypeOutlines.Create(Typeface);
                    if (outlines?.Get(glyph, size) is { } exact) return exact;
                    isTrueType = outlines != null;
                }
            }

            // Fonts with cubic outlines and synthesised styles.
            using SKPath path = GlyphPath(glyph);
            if (path == null) return [];
            var segments = new List<float>();
            float scale = size / (float)EmHeight;
            SKPoint start = default, current = default;
            void Line(SKPoint to) { segments.Add(current.X * scale); segments.Add(current.Y * scale); segments.Add(to.X * scale); segments.Add(to.Y * scale); current = to; }
            var p = new SKPoint[4];
            using SKPath.RawIterator verbs = path.CreateRawIterator();
            for (SKPathVerb verb; (verb = verbs.Next(p)) != SKPathVerb.Done;)
            {
                switch (verb)
                {
                    case SKPathVerb.Move: if (current != start) Line(start); start = current = p[0]; break;
                    case SKPathVerb.Line: Line(p[1]); break;
                    case SKPathVerb.Quad: for (int i = 1; i <= 16; i++) { float t = i / 16f, u = 1 - t; Line(new SKPoint((u * u * p[0].X) + (2 * u * t * p[1].X) + (t * t * p[2].X), (u * u * p[0].Y) + (2 * u * t * p[1].Y) + (t * t * p[2].Y))); } break;
                    case SKPathVerb.Cubic: for (int i = 1; i <= 24; i++) { float t = i / 24f, u = 1 - t, a = u * u * u, b = 3 * u * u * t, c = 3 * u * t * t, d = t * t * t; Line(new SKPoint((a * p[0].X) + (b * p[1].X) + (c * p[2].X) + (d * p[3].X), (a * p[0].Y) + (b * p[1].Y) + (c * p[2].Y) + (d * p[3].Y))); } break;
                    case SKPathVerb.Close: Line(start); break;
                }
            }
            if (current != start) Line(start);
            return [.. segments];
        }
        private FreeTypeOutlines outlines;
        private bool isTrueType;

        public SKFont CreateFont(float size) => new(Typeface, size, 1, FakeItalic ? -0.25f : 0)
        {
            Embolden = FakeBold,
            Hinting = SKFontHinting.None,
            Subpixel = true,
            LinearMetrics = true,
            Edging = SKFontEdging.Antialias
        };

        /// <summary>Glyph for a code point, looking through fallback fonts when this one lacks it.</summary>
        public (FontFace face, ushort glyph) Lookup(int codePoint)
        {
            lock (map)
            {
                if (map.TryGetValue(codePoint, out (FontFace, ushort) hit)) return hit;
                ushort glyph = unitFont.GetGlyph(codePoint);
                FontFace face = this;
                if (glyph == 0 && codePoint > 32)
                {
                    SKTypeface fallback = SKFontManager.Default.MatchCharacter(null, Typeface.FontStyle, null, codePoint);
                    if (fallback != null)
                    {
                        face = FontFamily.FaceFor(fallback);
                        glyph = face.unitFont.GetGlyph(codePoint);
                    }
                }
                return map[codePoint] = (face, glyph);
            }
        }

        /// <summary>Unhinted advance in font units.</summary>
        public float Advance(ushort glyph)
        {
            lock (advances)
            {
                if (!advances.TryGetValue(glyph, out float w)) advances[glyph] = w = unitFont.GetGlyphWidths([glyph])[0];
                return w;
            }
        }

        public SKPath GlyphPath(ushort glyph)
        {
            lock (advances) return unitFont.GetGlyphPath(glyph);
        }
    }

    public sealed class FontFamily : MarshalByRefObject, IDisposable
    {
        private static readonly ConcurrentDictionary<string, FontFamily> cache = new(StringComparer.OrdinalIgnoreCase);
        private static readonly ConcurrentDictionary<IntPtr, FontFace> fallbackFaces = new();
        private static readonly Lazy<Dictionary<string, List<SKTypeface>>> bundled = new(LoadBundled);
        private static readonly Lazy<HashSet<string>> installed = new(() => new HashSet<string>(SKFontManager.Default.FontFamilies, StringComparer.OrdinalIgnoreCase));

        // Fonts that ship with Windows but may not be redistributed, and the closest freely licensed designs.
        private static readonly Dictionary<string, string[]> substitutes = new(StringComparer.OrdinalIgnoreCase)
        {
            ["Segoe UI"] = ["Selawik"],
            ["Segoe UI Semibold"] = ["Selawik Semibold", "Selawik"],
            ["Segoe UI Light"] = ["Selawik Light", "Selawik"],
            ["Calibri"] = ["Carlito"],
            ["Century Gothic"] = ["TeX Gyre Adventor", "URW Gothic"],
            ["Arial"] = ["Liberation Sans", "Arimo", "Helvetica"],
            ["Microsoft Sans Serif"] = ["Liberation Sans", "Arimo", "DejaVu Sans"],
            ["MS Sans Serif"] = ["Liberation Sans", "Arimo", "DejaVu Sans"],
            ["Tahoma"] = ["Liberation Sans", "DejaVu Sans"],
            ["Verdana"] = ["DejaVu Sans"],
            ["Times New Roman"] = ["Liberation Serif", "Tinos"],
            ["Courier New"] = ["Liberation Mono", "Cousine"],
            ["Consolas"] = ["Inconsolata", "DejaVu Sans Mono"],
        };

        private readonly FontFace[] faces = new FontFace[4];
        private readonly string resolved;
        public string Name { get; }
        /// <summary>False when the family is not installed and another one is standing in for it.</summary>
        internal bool IsExact { get; }

        internal static FontFamily Get(string name) => cache.GetOrAdd(name ?? "", n => new FontFamily(n));

        public FontFamily(string name)
        {
            Name = name;
            if (bundled.Value.ContainsKey(name) || installed.Value.Contains(name)) { resolved = name; IsExact = true; }
            else if (substitutes.TryGetValue(name, out string[] options)) resolved = options.FirstOrDefault(o => bundled.Value.ContainsKey(o) || installed.Value.Contains(o));
            resolved ??= installed.Value.Contains("Liberation Sans") ? "Liberation Sans" : "sans-serif";
        }

        public static FontFamily GenericSansSerif => Get("Microsoft Sans Serif");
        public static FontFamily GenericMonospace => Get("Courier New");
        public static FontFamily GenericSerif => Get("Times New Roman");
        public static FontFamily[] Families
            => [.. installed.Value.Concat(bundled.Value.Keys).Distinct(StringComparer.OrdinalIgnoreCase).Where(n => !n.StartsWith('.')).OrderBy(n => n, StringComparer.OrdinalIgnoreCase).Select(Get)];

        private static Dictionary<string, List<SKTypeface>> LoadBundled()
        {
            var result = new Dictionary<string, List<SKTypeface>>(StringComparer.OrdinalIgnoreCase);
            string dir = Path.Combine(AppContext.BaseDirectory, "fonts");
            if (!Directory.Exists(dir)) return result;
            foreach (string file in Directory.EnumerateFiles(dir).Where(f => f.EndsWith(".ttf") || f.EndsWith(".otf")).Order())
            {
                SKTypeface face = SKTypeface.FromFile(file);
                if (face == null) continue;
                if (!result.TryGetValue(face.FamilyName, out List<SKTypeface> list)) result[face.FamilyName] = list = [];
                list.Add(face);
            }
            return result;
        }

        internal static FontFace FaceFor(SKTypeface t) => fallbackFaces.GetOrAdd(t.Handle, _ => new FontFace(t, false, false));

        internal FontFace Face(FontStyle style)
        {
            int i = (int)style & 3;
            return faces[i] ??= CreateFace((i & 1) != 0, (i & 2) != 0);
        }

        private FontFace CreateFace(bool bold, bool italic)
        {
            SKTypeface face = null;
            // Bundled fonts win over installed ones of the same name: they are the hinted versions Windows users have.
            if (bundled.Value.TryGetValue(resolved, out List<SKTypeface> list))
                face = list.OrderBy(t => (Math.Abs(t.FontWeight - (bold ? 700 : 400)) / 100) + (t.IsItalic != italic ? 20 : 0)).First();
            face ??= SKFontManager.Default.MatchFamily(resolved, new SKFontStyle(bold ? 700 : 400, 5, italic ? SKFontStyleSlant.Italic : SKFontStyleSlant.Upright))
                ?? SKTypeface.Default;

            // Windows exposes the named instances of a variable font; pick the same weight, everything else at its default.
            SKFontVariationAxis[] axes = face.VariationDesignParameters;
            int weight = Array.FindIndex(axes, a => a.Tag.ToString() == "wght");
            if (weight >= 0)
            {
                var position = axes.Select(a => new SKFontVariationPositionCoordinate { Axis = a.Tag, Value = a.Default }).ToArray();
                position[weight].Value = Math.Clamp(bold ? 700 : 400, axes[weight].Min, axes[weight].Max);
                int slant = Array.FindIndex(axes, a => a.Tag.ToString() == "slnt");
                if (slant >= 0 && italic) position[slant].Value = axes[slant].Min;
                face = face.Clone(position) ?? face;
                return new FontFace(face, false, italic && slant < 0 && !face.IsItalic);
            }
            return new FontFace(face, bold && face.FontWeight < 600, italic && !face.IsItalic);
        }

        public bool IsStyleAvailable(FontStyle style) => true;
        public int GetEmHeight(FontStyle style) => Face(style).EmHeight;
        public int GetCellAscent(FontStyle style) => Face(style).Ascent;
        public int GetCellDescent(FontStyle style) => Face(style).Descent;
        public int GetLineSpacing(FontStyle style) => Face(style).LineSpacing;
        public string GetName(int language) => Name;
        public override string ToString() => $"[FontFamily: Name={Name}]";
        public override bool Equals(object obj) => obj is FontFamily f && string.Equals(f.Name, Name, StringComparison.OrdinalIgnoreCase);
        public override int GetHashCode() => StringComparer.OrdinalIgnoreCase.GetHashCode(Name);
        public void Dispose() { }
    }

    public sealed class Font : MarshalByRefObject, ICloneable, IDisposable
    {
        public string Name => FontFamily.Name;
        public string OriginalFontName => Name;
        public FontFamily FontFamily { get; }
        public float Size { get; }
        public FontStyle Style { get; }
        public GraphicsUnit Unit { get; }
        public byte GdiCharSet => 1;
        public bool Bold => (Style & FontStyle.Bold) != 0;
        public bool Italic => (Style & FontStyle.Italic) != 0;
        public bool Underline => (Style & FontStyle.Underline) != 0;
        public bool Strikeout => (Style & FontStyle.Strikeout) != 0;
        internal FontFace Face => FontFamily.Face(Style);

        public Font(string family, float size, FontStyle style = FontStyle.Regular, GraphicsUnit unit = GraphicsUnit.Point)
            : this(FontFamily.Get(family), size, style, unit) { }
        public Font(string family, float size, GraphicsUnit unit) : this(family, size, FontStyle.Regular, unit) { }
        public Font(string family, float size, FontStyle style, GraphicsUnit unit, byte charSet) : this(family, size, style, unit) { }
        public Font(FontFamily family, float size, FontStyle style = FontStyle.Regular, GraphicsUnit unit = GraphicsUnit.Point)
        {
            if (!(size > 0)) throw new ArgumentException("Font size must be positive.", nameof(size));
            FontFamily = family; Size = size; Style = style; Unit = unit;
        }
        public Font(FontFamily family, float size, GraphicsUnit unit) : this(family, size, FontStyle.Regular, unit) { }
        public Font(Font prototype, FontStyle style) : this(prototype.FontFamily, prototype.Size, style, prototype.Unit) { }

        internal float PixelSize => ToPixels(96f);
        internal float ToPixels(float dpi) => Unit switch
        {
            GraphicsUnit.Point => Size * dpi / 72f,
            GraphicsUnit.Inch => Size * dpi,
            GraphicsUnit.Millimeter => Size * dpi / 25.4f,
            GraphicsUnit.Document => Size * dpi / 300f,
            _ => Size
        };
        public float SizeInPoints => PixelSize * 72f / 96f;
        /// <summary>Whole-pixel em height GDI selects for this font.</summary>
        internal int GdiPixelSize => Math.Max(1, (int)Math.Ceiling(Math.Round(PixelSize, 3)));
        public int Height => (int)Math.Ceiling(GetHeight());
        public float GetHeight() => PixelSize * Face.LineSpacing / Face.EmHeight;
        public float GetHeight(Graphics g) => GetHeight();
        public object Clone() => new Font(FontFamily, Size, Style, Unit);
        public void Dispose() { }
        public override bool Equals(object obj) => obj is Font f && f.FontFamily.Equals(FontFamily) && f.Size == Size && f.Style == Style && f.Unit == Unit;
        public override int GetHashCode() => HashCode.Combine(FontFamily, Size, Style, Unit);
        public override string ToString() => $"[Font: Name={Name}, Size={Size}, Units={(int)Unit}, GdiCharSet=1, GdiVerticalFont=False]";
    }

    public static class SystemFonts
    {
        private static readonly Font ui = new("Microsoft Sans Serif", 8.25f);
        public static Font DefaultFont => ui;
        public static Font MessageBoxFont => ui;
        public static Font DialogFont => ui;
        public static Font MenuFont { get; } = new("Segoe UI", 9f);
    }

    public sealed class StringFormat : MarshalByRefObject, ICloneable, IDisposable
    {
        public StringAlignment Alignment { get; set; }
        public StringAlignment LineAlignment { get; set; }
        public StringFormatFlags FormatFlags { get; set; }
        public StringTrimming Trimming { get; set; } = StringTrimming.Character;
        internal bool Typographic;
        public StringFormat() { }
        public StringFormat(StringFormatFlags flags) => FormatFlags = flags;
        public StringFormat(StringFormat other)
        {
            Alignment = other.Alignment; LineAlignment = other.LineAlignment; FormatFlags = other.FormatFlags; Trimming = other.Trimming; Typographic = other.Typographic;
        }
        public static StringFormat GenericDefault => new();
        public static StringFormat GenericTypographic => new() { Typographic = true, Trimming = StringTrimming.None, FormatFlags = StringFormatFlags.FitBlackBox | StringFormatFlags.LineLimit | StringFormatFlags.NoClip };
        public object Clone() => new StringFormat(this);
        public void Dispose() { }
    }
}

namespace System.Drawing.Text
{
    public abstract class FontCollection : IDisposable
    {
        public abstract FontFamily[] Families { get; }
        public void Dispose() { }
    }
    public sealed class InstalledFontCollection : FontCollection
    {
        public override FontFamily[] Families => FontFamily.Families;
    }
}
