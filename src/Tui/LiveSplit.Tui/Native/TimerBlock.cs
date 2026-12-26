using LiveSplit.Model;
using LiveSplit.Model.Comparisons;
using LiveSplit.TimeFormatters;
using LiveSplit.Tui.Rendering;
using LiveSplit.UI;
using LiveSplit.UI.Components;
using System;
using System.Collections.Generic;
using System.Linq;
using Tessera;

namespace LiveSplit.Tui.Native;

/// <summary>The one thing on the screen that is really big.</summary>
internal sealed class TimerBlock : NativeBlock
{
    private const int Padding = 3;
    private readonly DeltaTimeFormatter deltaFormat = new() { Accuracy = TimeAccuracy.Hundredths };
    private readonly ITimeFormatter timeFormat = new RegularTimeFormatter(TimeAccuracy.Hundredths);

    public override int Keep => 100;

    private bool Detailed => Component.Component.GetType().Name == "DetailedTimer";
    private IComponent Main => Detailed ? Peek.Get<IComponent>(Component.Component, "InternalComponent") : Component.Component;
    private static string Big(IComponent timer) => Peek.Get<SimpleLabel>(timer, "BigTextLabel")?.Text ?? "";
    private static string Small(IComponent timer) => Peek.Get<SimpleLabel>(timer, "SmallTextLabel")?.Text ?? "";

    private TimingMethod Method(LiveSplitState state) => Peek.Get<string>(Peek.Raw(Component.Component, "Settings"), "TimingMethod") switch
    {
        "Real Time" => TimingMethod.RealTime,
        "Game Time" => TimingMethod.GameTime,
        _ => state.CurrentTimingMethod
    };

    // ---- Size ----

    /// <summary>
    /// How the time will look at the end of the run. Reserving the space for it keeps the digits from shrinking in the
    /// middle of a run.
    /// </summary>
    private string Longest(LiveSplitState state)
    {
        TimeSpan final = state.Run[^1].Comparisons[state.CurrentComparison][Method(state)] ?? state.Run[^1].PersonalBestSplitTime[Method(state)] ?? TimeSpan.Zero;
        string expected = final.TotalHours >= 10 ? "00:00:00" : final.TotalHours >= 1 ? "0:00:00" : final.TotalMinutes >= 10 ? "00:00" : "0:00", now = Big(Main);
        return now.Length > expected.Length ? new string([.. now.Select(x => char.IsDigit(x) ? '0' : x)]) : expected;
    }

    private static int SmallRows(int rows) => Math.Max(3, (int)MathF.Round(rows * 0.6f));

    private int WidthOf(Scene scene, int rows, string big, string small)
        => scene.Ui.BigWidth(rows, big) + (small.Length > 0 ? scene.Ui.BigWidth(SmallRows(rows), small) : 0);

    /// <summary>0 if only normal text fits.</summary>
    private int LargestRows(Scene scene, int width, int limit)
    {
        string big = Longest(scene.State), small = new([.. Small(Main).Select(x => char.IsDigit(x) ? '0' : x)]);
        for (int rows = Math.Min(limit, 14); rows >= 3; rows--)
        {
            if (WidthOf(scene, rows, big, small) <= width)
            {
                return rows;
            }
        }

        return 0;
    }

    /// <summary>What's below the digits: a free line, how it's going, and what the detailed timer knows.</summary>
    private int LinesBelow => Detailed ? 3 : 2;

    public override IEnumerable<(int rows, int rank)> Sizes(Scene scene, int width)
    {
        int largest = LargestRows(scene, width - (Padding * 2), 14);
        if (largest == 0)
        {
            yield return (1, 0);
            yield return (3, 10);
            yield break;
        }

        yield return (3, 0);
        yield return (5, 10);
        for (int rows = 3; rows <= largest; rows++)
        {
            yield return (rows + 2 + LinesBelow, rows <= 6 ? 50 : 85);
        }

        yield return (largest + 3 + LinesBelow, 86);
    }

    /// <summary>How wide it is if the digits should be as high as this height allows, but no wider than that.</summary>
    public int WidthFor(Scene scene, int height, int limit)
    {
        int above = height >= 3 + 2 + LinesBelow ? height - 2 - LinesBelow : Math.Max(3, height - 2);
        string small = new([.. Small(Main).Select(x => char.IsDigit(x) ? '0' : x)]);
        int rows = LargestRows(scene, limit - (Padding * 2), above);
        return rows == 0 ? Math.Min(limit, 20) : WidthOf(scene, rows, Longest(scene.State), small) + (Padding * 2);
    }

    /// <summary>What's lost right now, or otherwise what it was at the last split. And which split it belongs to.</summary>
    private (TimeSpan? delta, int split) Difference(LiveSplitState state)
    {
        int split = state.CurrentSplitIndex;
        TimingMethod method = Method(state);
        return LiveSplitStateHelper.CheckLiveDelta(state, true, state.CurrentComparison, method) is { } live
            ? (live, split)
            : (LiveSplitStateHelper.GetLastDelta(state, split - 1, state.CurrentComparison, method), split - 1);
    }

    // ---- Drawing ----

    /// <summary>What the digits look like from top to bottom.</summary>
    private (Color top, Color bottom) Colors(Scene scene)
    {
        LiveSplitState state = scene.State;
        Tessera.Ui ui = scene.Ui;
        object settings = Peek.Raw(Main, "Settings");
        (Color, Color) Shades(Color c) => (ui.Mix(c, Color.Text, ui.Dark ? 0.55f : 0.2f), c);
        if (Peek.Get<bool>(settings, "OverrideSplitColors"))
        {
            System.Drawing.Color own = Peek.Get<System.Drawing.Color>(settings, "TimerColor");
            return Shades(ui.Legible(Color.Rgb(own.R, own.G, own.B), Color.Surface));
        }

        System.Drawing.Color color = Peek.Get<System.Drawing.Color>(Main, "TimerColor");
        switch (state.CurrentPhase)
        {
            case TimerPhase.NotRunning when scene.Own("NotRunningColor") is { } own:
                return Shades(ui.Legible(own, Color.Surface));
            case TimerPhase.Paused when scene.Own("PausedColor") is { } own:
                return Shades(ui.Legible(own, Color.Surface));
            case TimerPhase.NotRunning:
                return (Color.Text, ui.Mix(Color.Muted, Color.Faint, 0.5f));
            case TimerPhase.Paused:
                return (ui.Mix(Color.Warning, Color.Surface, 0.15f), ui.Mix(Color.Warning, Color.Surface, 0.55f));
            case TimerPhase.Ended:
                return color.ToArgb() == state.LayoutSettings.PersonalBestColor.ToArgb() ? scene.Own("PersonalBestColor") is { } record ? Shades(ui.Legible(record, Color.Surface)) : (scene.Gold(Color.Surface), Color.Tertiary) : Shades(scene.Tone(color, Color.Bad, Color.Surface));
            default:
                bool compares = state.CurrentSplit?.Comparisons[state.CurrentComparison][Method(state)] != null;
                if (!compares)
                {
                    return (Color.Primary, Color.Tertiary);
                }

                // The original is green until the split is late, even if the ones before were. Here, the digits agree with
                // the difference that is shown next to them.
                (TimeSpan? delta, int at) = Difference(state);
                System.Drawing.Color? side = LiveSplitStateHelper.GetSplitColor(state, delta, at, true, false, state.CurrentComparison, Method(state));
                return Shades(scene.Tone(side ?? color, Color.Primary, Color.Surface));
        }
    }

    public override void Draw(Scene scene, int width, int height)
    {
        Tessera.Ui ui = scene.Ui;
        LiveSplitState state = scene.State;
        ui.Card(0, 0, width, height, Surface(scene), height >= 5 ? Shape.Soft : Shape.Sharp);
        int split = state.CurrentSplitIndex;
        (Color top, Color bottom) = Colors(scene);
        top = scene.Fade("timer.top", top);
        bottom = scene.Fade("timer.bottom", bottom);

        // The whole surface lights up for a moment with every split.
        float flash = ui.Flash("timer.split", split, 0.7f);
        if (flash > 0 && split >= 0)
        {
            ui.Tint(0, 1, width, height - 2, bottom, flash * 0.22f);
        }

        int inner = width - (Padding * 2), top0 = height >= 5 ? 1 : 0;
        bool stacked = height >= 3 + 2 + LinesBelow;
        int available = stacked ? height - 2 - LinesBelow : height - (top0 * 2);
        int rows = LargestRows(scene, inner, available);
        string big = Big(Main), small = Small(Main);
        if (rows == 0)
        {
            int y = (height - 1) / 2, used = ui.TextWidth(big + small);
            ui.Text(width - Padding - used, y, big, bottom, Style.Bold);
            ui.Text(width - Padding - ui.TextWidth(small), y, small, ui.Mix(bottom, Color.Surface, 0.3f));
            Summary(scene, Padding, y, inner - used - 2, 1);
            return;
        }

        int digits = WidthOf(scene, rows, big, small), smallRows = SmallRows(rows);
        // Tall cards may have more space than the width allows to use.
        int first = top0 + ((available - rows + 1) / 2);
        bool center = stacked && (scene.Centered || Peek.Get<bool>(Peek.Raw(Main, "Settings"), "CenterTimer"));
        int x = center ? (width - digits) / 2 : stacked ? Padding - 1 : width - Padding - digits;
        int after = x + ui.Big(x, first, rows, big, top, bottom);
        if (small.Length > 0)
        {
            Color quiet = ui.Mix(bottom, Color.Surface, 0.3f);
            ui.Big(after, first + rows - smallRows, smallRows, small, ui.Mix(top, Color.Surface, 0.3f), quiet);
        }

        if (stacked)
        {
            int below = scene.Centered ? x + 1 : Padding;
            Summary(scene, below, first + rows + 1, width - Padding - below, 1);
            if (Detailed)
            {
                Segment(scene, below, first + rows + 2, width - Padding - below);
            }

            return;
        }

        int side = x - Padding - 2;
        if (side >= 10)
        {
            Summary(scene, Padding, top0, side, height - (top0 * 2));
        }
    }

    /// <summary>In words: whether it's running, how far ahead or behind, and of what.</summary>
    private void Summary(Scene scene, int x, int y, int width, int lines)
    {
        Tessera.Ui ui = scene.Ui;
        LiveSplitState state = scene.State;
        TimingMethod method = Method(state);
        string comparison = state.CurrentComparison, against = CompositeComparisons.GetShortComparisonName(comparison);
        bool active = state.CurrentPhase is TimerPhase.Running or TimerPhase.Paused;
        TimeSpan? delta = active ? Difference(state).delta : state.CurrentPhase == TimerPhase.Ended ? LiveSplitStateHelper.GetLastDelta(state, state.Run.Count - 1, comparison, method) : null;
        TimeSpan? pb = state.Run[^1].PersonalBestSplitTime[method];
        bool record = state.CurrentPhase == TimerPhase.Ended && state.Run[^1].SplitTime[method] is { } final && (pb == null || final < pb);

        var parts = new List<(string text, Color color, Style style)>();
        switch (state.CurrentPhase)
        {
            case TimerPhase.NotRunning or TimerPhase.Running when pb != null && delta == null:
                parts.Add(("Personal best", Color.Muted, 0));
                parts.Add((timeFormat.Format(pb), Color.Text, Style.Bold));
                break;
            case TimerPhase.NotRunning:
                parts.Add(("Ready", Color.Muted, 0));
                break;
            case TimerPhase.Paused:
                parts.Add(("Paused", ui.Mix(Color.Warning, Color.Surface, 0.55f * scene.Pulse(2.4f)), Style.Bold));
                break;
            case TimerPhase.Ended:
                parts.Add(record ? (width >= 19 ? "★ New personal best" : "★ New PB", scene.Gold(Color.Surface), Style.Bold) : ("Finished", Color.Text, Style.Bold));
                break;
        }

        if (delta != null)
        {
            parts.Add((deltaFormat.Format(delta), scene.Side(delta, Color.Surface), Style.Bold));
        }

        if (delta != null && comparison != NoneComparisonGenerator.ComparisonName)
        {
            parts.Add(($"vs. {against}", Color.Muted, 0));
        }

        if (lines == 1)
        {
            foreach ((string text, Color color, Style style) in parts)
            {
                int needed = ui.TextWidth(text);
                if (needed <= width)
                {
                    ui.Text(x, y, text, color, style);
                    x += needed + 2;
                    width -= needed + 2;
                }
            }

            return;
        }

        int start = y + Math.Max(0, (lines - parts.Count) / 2);
        for (int i = 0; i < Math.Min(parts.Count, lines); i++)
        {
            ui.Text(x, start + i, parts[i].text, parts[i].color, parts[i].style, width);
        }
    }

    private void Segment(Scene scene, int x, int y, int width)
    {
        if (scene.State.CurrentSplitIndex < 0)
        {
            return;
        }

        Tessera.Ui ui = scene.Ui;
        IComponent segment = Peek.Get<IComponent>(Component.Component, "SegmentTimer");
        int right = x + width;
        object settings = Peek.Raw(Component.Component, "Settings");
        string split = Peek.Get<bool>(settings, "ShowSplitName") ? Peek.Get<SimpleLabel>(Component.Component, "SplitName")?.Text ?? "" : "";
        x += ui.Text(x, y, split.Length > 0 ? split : "Segment", (split.Length > 0 ? scene.Own(settings, "SplitNameColor", 0xffffff, Color.Surface) : null) ?? Color.Muted, w: Math.Max(8, width / 3)) + 2;
        x += ui.Text(x, y, Big(segment) + Small(segment), scene.Own(settings, "SegmentTimerColor", 0xaaaaaa, Color.Surface) ?? scene.Text, Style.Bold) + 2;
        foreach ((string label, string time, string hide) in new[] { ("LabelBest", "BestSegmentTime", "HideComparison2"), ("LabelSegment", "SegmentTime", "HideComparison1") })
        {
            string name = Peek.Get<SimpleLabel>(Component.Component, label)?.Text?.TrimEnd(':') ?? "", value = Peek.Get<SimpleLabel>(Component.Component, time)?.Text ?? "";
            int needed = ui.TextWidth(name) + 1 + ui.TextWidth(value);
            if (!Peek.Get<bool>(Component.Component, hide) && right - needed > x)
            {
                ui.Text(right - ui.TextWidth(value), y, value, scene.Own(settings, "SegmentTimesColor", 0xffffff, Color.Surface) ?? scene.Text);
                ui.Text(right - needed, y, name, scene.Own(settings, "SegmentLabelsColor", 0xffffff, Color.Surface) ?? Color.Faint);
                right -= needed + 2;
            }
        }
    }
}
