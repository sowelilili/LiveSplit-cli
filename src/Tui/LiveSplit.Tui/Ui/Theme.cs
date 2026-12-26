using LiveSplit.Tui.Terminal;

namespace LiveSplit.Tui.Ui;

/// <summary>Colors of everything that isn't part of the layout. The layout brings its own.</summary>
public sealed record ThemeColors
{
    public Rgb Panel { get; init; } = new(24, 25, 33);
    public Rgb PanelAlt { get; init; } = new(32, 34, 44);
    public Rgb Input { get; init; } = new(40, 42, 54);
    public Rgb Border { get; init; } = new(72, 78, 100);
    public Rgb Text { get; init; } = new(222, 226, 238);
    /// <summary>For the entries of lists that aren't selected.</summary>
    public Rgb Soft { get; init; } = new(190, 196, 212);
    public Rgb MenuText { get; init; } = new(196, 201, 216);
    public Rgb Muted { get; init; } = new(132, 139, 160);
    public Rgb Faint { get; init; } = new(86, 92, 112);
    public Rgb Accent { get; init; } = new(74, 163, 255);
    public Rgb Selection { get; init; } = new(38, 66, 104);
    public Rgb Good { get; init; } = new(86, 211, 120);
    public Rgb Warning { get; init; } = new(240, 180, 70);
    public Rgb Bad { get; init; } = new(240, 98, 88);
    public Rgb Gold { get; init; } = new(228, 188, 60);
    public Rgb Loss { get; init; } = new(150, 82, 92);

    /// <summary>What's furthest away. The terminal's own background, unless a palette says otherwise.</summary>
    public Rgb? Backdrop { get; init; }

    /// <summary>Windows are surfaces of their own instead of having a line around them.</summary>
    public bool Frameless { get; init; }
}

/// <summary>The colors in use, which may change at any time.</summary>
public static class Theme
{
    public static readonly ThemeColors Classic = new();
    public static ThemeColors Current { get; set; } = Classic;

    public static Rgb Panel => Current.Panel;
    public static Rgb PanelAlt => Current.PanelAlt;
    public static Rgb Input => Current.Input;
    public static Rgb Border => Current.Border;
    public static Rgb Text => Current.Text;
    public static Rgb Soft => Current.Soft;
    public static Rgb MenuText => Current.MenuText;
    public static Rgb Muted => Current.Muted;
    public static Rgb Faint => Current.Faint;
    public static Rgb Accent => Current.Accent;
    public static Rgb Selection => Current.Selection;
    public static Rgb Good => Current.Good;
    public static Rgb Warning => Current.Warning;
    public static Rgb Bad => Current.Bad;
    public static Rgb Gold => Current.Gold;
    public static Rgb Loss => Current.Loss;
}
