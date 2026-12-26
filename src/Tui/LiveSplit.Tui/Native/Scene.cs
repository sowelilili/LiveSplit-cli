using LiveSplit.Model;
using LiveSplit.Tui.Rendering;
using LiveSplit.UI.Components;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.CompilerServices;
using Tessera;
using Color = Tessera.Color;

namespace LiveSplit.Tui.Native;

/// <summary>What the renderers of the components have in common: the state, and how its colors translate to the palette.</summary>
internal sealed partial class Scene(Tessera.Ui ui)
{
    private sealed record Picture(byte[] Rgba, int Width, int Height);

    /// <summary>More than enough for the few cells an icon gets.</summary>
    private const int MaxPicture = 48;
    private readonly ConditionalWeakTable<Image, Picture> pictures = [];
    private readonly Dictionary<string, (float value, double at)> followers = [];
    private Point origin;

    public Tessera.Ui Ui => ui;
    public LiveSplitState State { get; set; }
    public LayoutView Classic { get; private set; }
    public Session Session { get; set; }

    /// <summary>Something that isn't moved by Tessera is on its way.</summary>
    public bool Moving { get; private set; }

    /// <summary>There's nothing at the sides, so what's narrower than its space goes to the middle.</summary>
    public bool Centered { get; set; }

    public void Begin(LiveSplitState state, LayoutView classic, Point location)
    {
        (State, Classic, origin) = (state, classic, location);
        classic.Areas.Clear();
        targets.Clear();
        Moving = false;
    }

    /// <summary>Lets a component draw to a part of the screen, and remembers where it is for the layout editor.</summary>
    public void Place(ILayoutComponent component, int x, int y, int width, int height, Action draw)
    {
        Point before = origin;
        origin.Offset(x, y);
        ui.PushView(x, y, width, height);
        Guard(component, draw);
        if (component != null)
        {
            Classic.Areas.Add((component, new Rectangle(origin, new Size(width, height))));
            if (component == Classic.Highlighted)
            {
                ui.Tint(0, 0, width, height, Color.Primary, 0.12f);
                for (int i = 0; i < height; i++)
                {
                    ui.Text(0, i, "▌", Color.Primary);
                    ui.Text(width - 1, i, "▐", Color.Primary);
                }
            }
        }

        ui.PopView();
        origin = before;
    }

    /// <summary>A component that fails must not take the others with it.</summary>
    public void Guard(ILayoutComponent component, Action action)
    {
        try
        {
            action();
        }
        catch (Exception ex) when (component != null)
        {
            ui.Text(1, 0, $"{component.Component.ComponentName}: {ex.Message}", Color.Bad, w: Math.Max(1, ui.Width - 2));
        }
    }

    // ---- Colors ----

    /// <summary>The best segment's own color, dark or light enough to be read.</summary>
    public Color Gold(Color on)
    {
        System.Drawing.Color c = State?.LayoutSettings.BestSegmentColor ?? System.Drawing.Color.Gold;
        return ui.Legible(Color.Rgb(c.R, c.G, c.B), on, 3.2f);
    }

    /// <summary>
    /// The components have already decided whether something is good or bad. They say it with the colors of the layout,
    /// which are translated here.
    /// </summary>
    public Color Tone(System.Drawing.Color color, Color otherwise, Color on)
    {
        LiveSplit.Options.LayoutSettings s = State.LayoutSettings;
        int c = color.ToArgb();
        return c == s.AheadGainingTimeColor.ToArgb() ? Ahead(on)
            : c == s.BehindLosingTimeColor.ToArgb() ? Behind(on)
            // Ahead but losing time, or the other way around: still the same side, just not as sure.
            : c == s.AheadLosingTimeColor.ToArgb() ? ui.Legible(Own("AheadLosingTimeColor") ?? ui.Mix(Own("AheadGainingTimeColor") ?? Color.Good, Color.Muted, 0.45f), on)
            : c == s.BehindGainingTimeColor.ToArgb() ? ui.Legible(Own("BehindGainingTimeColor") ?? ui.Mix(Own("BehindLosingTimeColor") ?? Color.Bad, Color.Muted, 0.45f), on)
            : s.ShowBestSegments && c != s.TextColor.ToArgb() && (s.UseRainbowColor || c == s.BestSegmentColor.ToArgb()) ? Gold(on)
            // Nothing LiveSplit itself would use, so it comes from the settings of the component.
            : c != s.TextColor.ToArgb() && HasHue(color) ? ui.Legible(Color.Rgb(color.R, color.G, color.B), on)
            : otherwise;
    }

    public Color Side(TimeSpan? delta, Color on) => delta == null ? Color.Muted : delta <= TimeSpan.Zero ? Ahead(on) : Behind(on);

    /// <summary>
    /// Goes after something that never stands still, like a time. Tessera's own movements begin anew whenever the target
    /// changes, so with a new one in every frame they would never arrive.
    /// </summary>
    public float Follow(string key, float target, float seconds, float close = 0.002f)
    {
        double now = ui.Time;
        if (!followers.TryGetValue(key, out (float value, double at) last) || now - last.at > 1.5)
        {
            last = (target, now);
        }

        float value = target + ((last.value - target) * MathF.Exp(-4 * (float)(now - last.at) / seconds));
        value = MathF.Abs(value - target) < close ? target : value;
        Moving |= value != target;
        followers[key] = (value, now);
        return value;
    }

    /// <summary>Changes from one color to another as smoothly as everything else moves.</summary>
    public Color Fade(string key, Color to, float seconds = 0.35f)
    {
        int c = ui.Resolve(to), result = 0;
        for (int i = 0; i < 3; i++)
        {
            result = (result << 8) | (int)MathF.Round(Follow(key + i, (c >> (16 - (i * 8))) & 255, seconds, 0.6f));
        }

        return Color.Rgb(result);
    }

    /// <summary>Half as high as a normal one, which leaves some air to the text above. Exact to half a cell.</summary>
    public void ThinGauge(int x, int y, int width, float value, Color from, Color to, Color track)
    {
        int halves = (int)MathF.Round(Math.Clamp(value, 0, 1) * width * 2);
        ui.Text(x, y, new string('▄', Math.Max(1, width)), track, w: Math.Max(1, width));
        for (int i = 0; i * 2 < halves; i++)
        {
            Color color = ui.Mix(from, to, (float)i / Math.Max(1, width - 1));
            ui.Text(x + i, y, "▄", (i * 2) + 1 == halves ? ui.Mix(color, track, 0.5f) : color);
        }
    }

    /// <summary>Slow, for what's waiting. Unlike the one of Tessera it doesn't ask for more frames than there are anyway.</summary>
    public float Pulse(float seconds) => 0.5f - (0.5f * MathF.Cos((float)(ui.Time % seconds) / seconds * MathF.Tau));

    // ---- Pictures ----

    public bool HasPicture(Image image) => image is { IsDecodable: true };

    public void DrawPicture(Image image, int x, int y, int width, int height)
    {
        Picture p = pictures.GetValue(image, Shrink);
        ui.Image(x, y, width, height, p.Rgba, p.Width, p.Height);
    }

    /// <summary>Icons can be huge, and they are drawn in every frame.</summary>
    private static Picture Shrink(Image image)
    {
        byte[] source = image.Rgba;
        int w = image.Width, h = image.Height;
        if (Math.Max(w, h) <= MaxPicture * 2)
        {
            return new Picture(source, w, h);
        }

        double scale = (double)MaxPicture / Math.Max(w, h);
        int tw = Math.Max(1, (int)(w * scale)), th = Math.Max(1, (int)(h * scale));
        byte[] result = new byte[tw * th * 4];
        for (int y = 0; y < th; y++)
        {
            for (int x = 0; x < tw; x++)
            {
                int x0 = x * w / tw, x1 = Math.Max(x0 + 1, (x + 1) * w / tw), y0 = y * h / th, y1 = Math.Max(y0 + 1, (y + 1) * h / th);
                long r = 0, g = 0, b = 0, a = 0;
                for (int sy = y0; sy < y1; sy++)
                {
                    for (int sx = x0; sx < x1; sx++)
                    {
                        int p = ((sy * w) + sx) * 4, alpha = source[p + 3];
                        r += source[p] * alpha;
                        g += source[p + 1] * alpha;
                        b += source[p + 2] * alpha;
                        a += alpha;
                    }
                }

                if (a > 0)
                {
                    int t = ((y * tw) + x) * 4;
                    (result[t], result[t + 1], result[t + 2]) = ((byte)(r / a), (byte)(g / a), (byte)(b / a));
                    result[t + 3] = (byte)(a / ((x1 - x0) * (y1 - y0)));
                }
            }
        }

        return new Picture(result, tw, th);
    }
}
