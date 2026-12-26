using LiveSplit.Tui.Terminal;

namespace LiveSplit.Tui.Ui;

/// <summary>Colors of everything that isn't part of the layout. The layout brings its own.</summary>
public static class Theme
{
    public static readonly Rgb Panel = new(24, 25, 33);
    public static readonly Rgb PanelAlt = new(32, 34, 44);
    public static readonly Rgb Input = new(40, 42, 54);
    public static readonly Rgb Border = new(72, 78, 100);
    public static readonly Rgb Text = new(222, 226, 238);
    public static readonly Rgb Muted = new(132, 139, 160);
    public static readonly Rgb Faint = new(86, 92, 112);
    public static readonly Rgb Accent = new(74, 163, 255);
    public static readonly Rgb Selection = new(38, 66, 104);
    public static readonly Rgb Good = new(86, 211, 120);
    public static readonly Rgb Warning = new(240, 180, 70);
    public static readonly Rgb Bad = new(240, 98, 88);
    public static readonly Rgb Gold = new(228, 188, 60);
}
