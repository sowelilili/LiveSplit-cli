using LiveSplit.Tui.Rendering;
using System;
using System.Collections.Generic;
using System.Linq;
using Tessera;

namespace LiveSplit.Tui.Native;

/// <summary>
/// The palette decides about colors, unless someone has chosen one. That's the case if it's neither what a new layout
/// has nor what the default one has. Black, white and gray don't count where they would only be another dark theme.
/// </summary>
internal sealed partial class Scene
{
    private static readonly Dictionary<string, int[]> usual = new()
    {
        ["TextColor"] = [0xffffff],
        ["PersonalBestColor"] = [0x16a6ff],
        ["AheadGainingTimeColor"] = [0x29cc54, 0x00cc36],
        ["AheadLosingTimeColor"] = [0x70cc89, 0x52cc73],
        ["BehindGainingTimeColor"] = [0xcc7870, 0xcc5c52],
        ["BehindLosingTimeColor"] = [0xcc3729, 0xcc1200],
        ["NotRunningColor"] = [0x7a7a7a, 0xacacac],
        ["PausedColor"] = [0x7a7a7a]
    };

    private static int ValueOf(System.Drawing.Color c) => c.ToArgb() & 0xffffff;

    private static bool HasHue(System.Drawing.Color c)
    {
        int max = Math.Max(c.R, Math.Max(c.G, c.B)), min = Math.Min(c.R, Math.Min(c.G, c.B));
        return c.A > 0 && max > 40 && max - min > max * 0.15;
    }

    /// <summary>One of the colors all components share.</summary>
    public Color? Own(string name)
    {
        System.Drawing.Color c = Peek.Get<System.Drawing.Color>(State.LayoutSettings, name);
        return c.A > 0 && !usual[name].Contains(ValueOf(c)) && (name != "TextColor" || HasHue(c)) ? Color.Rgb(c.R, c.G, c.B) : null;
    }

    /// <summary>What a text is written in if nothing else matters.</summary>
    public Color Text => Own("TextColor") is { } own ? ui.Legible(own, Color.Surface) : Color.Text;

    /// <summary>Of a setting that has no switch next to it.</summary>
    public Color? Own(object settings, string name, int ordinary, Color on)
    {
        System.Drawing.Color c = Peek.Get<System.Drawing.Color>(settings, name);
        return HasHue(c) && ValueOf(c) != ordinary ? ui.Legible(Color.Rgb(c.R, c.G, c.B), on) : null;
    }

    public Color Ahead(Color on) => ui.Legible(Own("AheadGainingTimeColor") ?? Color.Good, on);
    public Color Behind(Color on) => ui.Legible(Own("BehindLosingTimeColor") ?? Color.Bad, on);

    /// <summary>
    /// A background is only a hint of the color that was chosen. Everything on top was picked for the usual surface and
    /// has to stay readable.
    /// </summary>
    public Color Surface(object settings)
    {
        System.Drawing.Color c = Peek.Get<System.Drawing.Color>(settings, "BackgroundColor");
        return HasHue(c) ? ui.Mix(Color.Surface, Color.Rgb(c.R, c.G, c.B), 0.35f * c.A / 255) : Color.Surface;
    }
}
