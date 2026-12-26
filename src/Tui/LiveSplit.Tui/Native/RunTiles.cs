using LiveSplit.Model;
using LiveSplit.TimeFormatters;
using LiveSplit.Tui.Rendering;
using LiveSplit.UI;
using LiveSplit.UI.Components;
using System;
using System.Collections.Generic;
using System.Linq;
using Tessera;

namespace LiveSplit.Tui.Native;

/// <summary>What the last segment did to the run, on a line whose golden mark is the best that was possible.</summary>
internal sealed class PreviousSegmentTile : TileBlock
{
    public override bool HasPicture(Scene scene, int width) => true;

    protected override Face Describe(Scene scene, int width)
    {
        LiveSplitState state = scene.State;
        string comparison = Comparison(state);
        TimingMethod method = state.CurrentTimingMethod;
        Face face = Plain(scene);
        TimeSpan? live = state.CurrentPhase == TimerPhase.NotRunning ? null : LiveSplitStateHelper.CheckLiveDelta(state, false, comparison, method);
        int index = live != null ? state.CurrentSplitIndex : state.CurrentSplitIndex - 1;
        // The component puts both into one text. Here they have places of their own.
        string[] parts = face.Value.Split(" / ");
        if (index < 0)
        {
            return face with { Value = parts[0], Picture = (x, y, w) => scene.Balance(x, y, w, 0, 1, Color.Muted) };
        }

        TimeSpan? delta = live ?? LiveSplitStateHelper.GetPreviousSegmentDelta(state, index, comparison, method);
        var possible = Scene.Ask(Component.Component, "GetPossibleTimeSave", state, index, comparison) as TimeSpan?;
        return face with
        {
            Value = parts[0],
            Aside = new Remark(Color.Faint, state.Run[index].Name.TrimStart('-')),
            Note = parts.Length > 1 ? new Remark(Color.Muted, $"{parts[1]} was possible", $"{parts[1]} possible", $"of {parts[1]}") : default,
            Picture = (x, y, w) =>
            {
                double value = delta?.TotalSeconds ?? 0, save = possible?.TotalSeconds ?? 0, scale = Math.Max(Math.Max(Math.Abs(value), save), 1) * 1.1;
                scene.Balance(x, y, w, scene.Follow(Id, (float)(value / scale), 0.3f) * scale, scale, face.ValueColor, mark: save > 0 ? -save : null);
            }
        };
    }
}

/// <summary>Where time can still be saved: one bar for each segment, the highest where there is the most to gain.</summary>
internal sealed class PossibleSaveTile : TileBlock
{
    private readonly PossibleTimeSaveFormatter format = new();
    private double[] saves = [];
    private object savesFor;

    public override bool HasPicture(Scene scene, int width) => scene.State.Run.Count > 1;

    /// <summary>For all segments. Only the current one changes while it's running.</summary>
    private void Measure(LiveSplitState state, string comparison)
    {
        TimeSpan? Of(int i) => Scene.Ask(Component.Component, "GetPossibleTimeSave", state, state.Run[i], comparison, i == state.CurrentSplitIndex) as TimeSpan?;
        object now = (state.Run, state.Run.Count, comparison, state.CurrentTimingMethod, state.CurrentSplitIndex, state.CurrentPhase, Environment.TickCount64 / 1000);
        if (!now.Equals(savesFor))
        {
            savesFor = now;
            saves = [.. Enumerable.Range(0, state.Run.Count).Select(i => Of(i)?.TotalSeconds ?? 0)];
        }
        else if (state.CurrentPhase == TimerPhase.Running)
        {
            saves[state.CurrentSplitIndex] = Of(state.CurrentSplitIndex)?.TotalSeconds ?? 0;
        }
    }

    protected override Face Describe(Scene scene, int width)
    {
        LiveSplitState state = scene.State;
        Measure(state, Comparison(state));
        format.Accuracy = Peek.Get(Settings, "Accuracy", TimeAccuracy.Hundredths);
        format.DropDecimals = Peek.Get<bool>(Settings, "DropDecimals");
        string Text(double seconds) => format.Format(TimeSpan.FromSeconds(seconds));

        bool all = Peek.Get<bool>(Settings, "TotalTimeSave"), active = state.CurrentPhase is TimerPhase.Running or TimerPhase.Paused;
        int current = state.CurrentSplitIndex, first = active ? current : state.CurrentPhase == TimerPhase.Ended ? saves.Length : 0;
        double left = saves.Skip(first).Sum();
        string rest = Text(left);
        return Plain(scene) with
        {
            Note = state.CurrentPhase == TimerPhase.Ended || left <= 0 ? default
                : all ? (active ? new Remark(Color.Faint, $"{Text(saves[current])} in this segment", $"{Text(saves[current])} here") : default)
                : active ? new Remark(Color.Faint, $"of {rest} until the end", $"of {rest} left", $"of {rest}") : new Remark(Color.Faint, $"{rest} in the whole run", $"{rest} in total", rest),
            Picture = (x, y, w) => scene.Skyline(x, y, w, saves, i => i < first ? scene.Ui.Mix(Color.Faint, Color.Surface, 0.55f) : i == current ? Color.Primary : scene.Ui.Mix(Color.Muted, Color.Surface, 0.25f))
        };
    }
}

/// <summary>
/// How close the personal best is to it. The line goes from the sum of best to what a finished run usually takes, as the
/// difference alone would hardly be visible compared to the whole run.
/// </summary>
internal sealed class SumOfBestTile : TileBlock
{
    private readonly ShortTimeFormatter format = new();
    private readonly RegularTimeFormatter whole = new();
    private TimeSpan? before;
    private object attempt, usualFor;
    private TimeSpan? usual;

    public override bool HasPicture(Scene scene, int width) => Usual(scene.State) != null;

    /// <summary>The median, as single runs that went terribly wrong don't say much.</summary>
    private TimeSpan? Usual(LiveSplitState state)
    {
        object now = (state.Run, state.Run.AttemptHistory.Count, state.CurrentTimingMethod);
        if (!now.Equals(usualFor))
        {
            usualFor = now;
            List<TimeSpan> finished = [.. state.Run.AttemptHistory.Select(a => a.Time[state.CurrentTimingMethod]).OfType<TimeSpan>().Order()];
            usual = finished.Count > 1 ? finished[finished.Count / 2] : null;
        }

        return usual;
    }

    protected override Face Describe(Scene scene, int width)
    {
        LiveSplitState state = scene.State;
        TimingMethod method = state.CurrentTimingMethod;
        TimeSpan? sum = Peek.Raw(Component.Component, "SumOfBestValue") as TimeSpan?, pb = state.Run[^1].PersonalBestSplitTime[method], gap = pb - sum, median = Usual(state);
        object now = (state.Run, state.Run.AttemptCount, method);
        if (!now.Equals(attempt))
        {
            (attempt, before) = (now, sum);
        }

        TimeSpan? better = state.CurrentPhase == TimerPhase.NotRunning ? null : before - sum;
        string distance = gap > TimeSpan.Zero ? Tenths(gap.Value) : "";
        return Plain(scene) with
        {
            Aside = better > TimeSpan.Zero ? new Remark(scene.Gold(Color.Surface), $"{TimeFormatConstants.MINUS}{Tenths(better.Value)} in this run", $"{TimeFormatConstants.MINUS}{Tenths(better.Value)}") : default,
            Note = gap > TimeSpan.Zero ? new Remark(Color.Muted, $"PB is {distance} slower", $"PB +{distance}") : gap == TimeSpan.Zero ? new Remark(Color.Muted, "the PB is perfect", "perfect") : default,
            Picture = median == null || sum == null || !(median > sum) ? null : (x, y, w) =>
            {
                string end = $"usually {whole.Format(median)}";
                end = scene.Ui.TextWidth(end) * 2 <= w ? end : whole.Format(median);
                int right = scene.Ui.TextWidth(end) + 2;
                float at = gap is { } g ? (float)Math.Clamp(g / (median.Value - sum.Value), 0, 1) : 0;
                scene.ThinGauge(x, y, w - right, scene.Follow(Id, at, 0.4f), Color.Primary, Color.Tertiary, Color.SurfaceHighest);
                scene.Ui.Text(x, y, end, Color.Faint, Style.Right, w);
            }
        };
    }

    private string Tenths(TimeSpan time) => format.Format(TimeSpan.FromSeconds(Math.Round(time.TotalSeconds, 1)))[..^1];
}

/// <summary>Ahead or behind, and between which extremes it has been in this run.</summary>
internal sealed class DeltaTile : TileBlock
{
    private readonly DeltaTimeFormatter format = new();

    public override bool HasPicture(Scene scene, int width) => true;

    protected override Face Describe(Scene scene, int width)
    {
        LiveSplitState state = scene.State;
        string comparison = Comparison(state);
        TimingMethod method = state.CurrentTimingMethod;
        double value = (Peek.Raw(Peek.Raw(Component.Component, "InternalComponent"), "TimeValue") as TimeSpan?)?.TotalSeconds ?? 0;
        List<double> splits = [.. state.Run.Take(Math.Max(0, state.CurrentSplitIndex)).Select(s => (s.SplitTime[method] - s.Comparisons[comparison][method])?.TotalSeconds).OfType<double>()];
        double low = Math.Min(splits.DefaultIfEmpty().Min(), Math.Min(value, 0)), high = Math.Max(splits.DefaultIfEmpty().Max(), Math.Max(value, 0)), scale = Math.Max(1, Math.Max(-low, high)) * 1.1;
        Face face = Plain(scene);
        bool own = Peek.Get<bool>(Settings, "OverrideText");
        string Of(double seconds) => format.Format(TimeSpan.FromSeconds(seconds));
        return face with
        {
            Verbatim = true,
            // The name of a comparison alone doesn't say that this is a difference to it.
            Name = own ? face.Name : new SimpleLabel { Text = $"vs. {face.Name.Text}", AlternateText = [.. face.Name.AlternateText.Select(t => $"vs. {t}")] },
            Note = splits.Count > 0 && high - low >= 0.1 ? new Remark(Color.Faint, $"between {Of(low)} and {Of(high)}", $"{Of(low)} to {Of(high)}") : default,
            Picture = (x, y, w) => scene.Balance(x, y, w, scene.Follow(Id, (float)(value / scale), 0.3f) * scale, scale, face.ValueColor, (low, high))
        };
    }
}

/// <summary>A time to reach, and how far away it is.</summary>
internal sealed class ComparisonTimeTile : TileBlock
{
    private readonly RegularTimeFormatter format = new(TimeAccuracy.Tenths);

    public override bool HasPicture(Scene scene, int width) => true;

    protected override Face Describe(Scene scene, int width)
    {
        LiveSplitState state = scene.State;
        TimingMethod method = Peek.Get<string>(Settings, "TimingMethod") switch { "Real Time" => TimingMethod.RealTime, "Game Time" => TimingMethod.GameTime, _ => state.CurrentTimingMethod };
        string type = Peek.Raw(Settings, "Type")?.ToString();
        var target = Peek.Raw(Peek.Raw(Component.Component, "InternalComponent"), "TimeValue") as TimeSpan?;
        bool ended = state.CurrentPhase == TimerPhase.Ended, segment = type == "SegmentTime";
        TimeSpan? now = state.CurrentPhase == TimerPhase.NotRunning ? null
            : !segment ? state.CurrentTime[method]
            : ended ? LiveSplitStateHelper.GetPreviousSegmentTime(state, state.Run.Count - 1, method) : LiveSplitStateHelper.GetLiveSegmentTime(state, state.CurrentSplitIndex, method);
        TimeSpan? left = target - now;
        bool late = left < TimeSpan.Zero;
        string distance = left is { } l ? format.Format(l.Duration()) : "";
        Face face = Plain(scene);
        return face with
        {
            Aside = new Remark(Color.Faint, segment ? "this segment" : type == "SplitTime" ? "this split" : "final time"),
            Note = left == null ? default
                : ended ? new Remark(scene.Side(-left, Color.Surface), $"{distance} {(late ? "slower" : "faster")}", (late ? "+" : TimeFormatConstants.MINUS) + distance)
                : late ? new Remark(scene.Side(-left, Color.Surface), $"{distance} over", "+" + distance) : new Remark(Color.Muted, $"{distance} left", distance),
            Picture = (x, y, w) =>
            {
                float done = target > TimeSpan.Zero && now is { } n ? (float)Math.Clamp(n / target.Value, 0, 1) : 0;
                Color bad = late ? scene.Side(-left, Color.Surface) : Color.Primary;
                scene.ThinGauge(x, y, w, scene.Follow(Id, done, 0.3f), bad, late ? bad : Color.Tertiary, Color.SurfaceHighest);
            }
        };
    }
}
