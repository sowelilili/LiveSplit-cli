// Enumerations of System.Drawing.Common. Values match GDI+ because some are persisted in layout files.
namespace System.Drawing
{
    [Flags] public enum FontStyle { Regular = 0, Bold = 1, Italic = 2, Underline = 4, Strikeout = 8 }
    public enum GraphicsUnit { World, Display, Pixel, Point, Inch, Document, Millimeter }
    public enum StringAlignment { Near, Center, Far }
    public enum StringTrimming { None, Character, Word, EllipsisCharacter, EllipsisWord, EllipsisPath }
    [Flags]
    public enum StringFormatFlags
    {
        DirectionRightToLeft = 1, DirectionVertical = 2, FitBlackBox = 4, DisplayFormatControl = 32, NoFontFallback = 1024,
        MeasureTrailingSpaces = 2048, NoWrap = 4096, LineLimit = 8192, NoClip = 16384
    }
    public enum ContentAlignment
    {
        TopLeft = 1, TopCenter = 2, TopRight = 4, MiddleLeft = 16, MiddleCenter = 32, MiddleRight = 64,
        BottomLeft = 256, BottomCenter = 512, BottomRight = 1024
    }
    public enum RotateFlipType { RotateNoneFlipNone, Rotate90FlipNone, Rotate180FlipNone, Rotate270FlipNone, RotateNoneFlipX, Rotate90FlipX, RotateNoneFlipY, Rotate90FlipY }
}
namespace System.Drawing.Text
{
    public enum TextRenderingHint { SystemDefault, SingleBitPerPixelGridFit, SingleBitPerPixel, AntiAliasGridFit, AntiAlias, ClearTypeGridFit }
}
namespace System.Drawing.Drawing2D
{
    public enum SmoothingMode { Invalid = -1, Default, HighSpeed, HighQuality, None, AntiAlias }
    public enum CompositingMode { SourceOver, SourceCopy }
    public enum CompositingQuality { Invalid = -1, Default, HighSpeed, HighQuality, GammaCorrected, AssumeLinear }
    public enum InterpolationMode { Invalid = -1, Default, Low, High, Bilinear, Bicubic, NearestNeighbor, HighQualityBilinear, HighQualityBicubic }
    public enum PixelOffsetMode { Invalid = -1, Default, HighSpeed, HighQuality, None, Half }
    public enum MatrixOrder { Prepend, Append }
    public enum LineJoin { Miter, Bevel, Round, MiterClipped }
    public enum LineCap { Flat, Square, Round, Triangle }
    public enum DashStyle { Solid, Dash, Dot, DashDot, DashDotDot, Custom }
    public enum WrapMode { Tile, TileFlipX, TileFlipY, TileFlipXY, Clamp }
    public enum FillMode { Alternate, Winding }
    public enum LinearGradientMode { Horizontal, Vertical, ForwardDiagonal, BackwardDiagonal }
    public enum HatchStyle { Horizontal, Vertical, LargeCheckerBoard = 50 }
}
namespace System.Drawing.Imaging
{
    public enum PixelFormat
    {
        DontCare = 0, Undefined = 0, Format24bppRgb = 137224, Format32bppRgb = 139273, Format32bppArgb = 2498570, Format32bppPArgb = 925707,
        Format8bppIndexed = 198659, Format4bppIndexed = 197634, Format1bppIndexed = 196865
    }
    public enum ImageLockMode { ReadOnly = 1, WriteOnly = 2, ReadWrite = 3, UserInputBuffer = 4 }
    public enum ColorMatrixFlag { Default, SkipGrays, AltGrays }
    public enum ColorAdjustType { Default, Bitmap, Brush, Pen, Text, Count, Any }
}
