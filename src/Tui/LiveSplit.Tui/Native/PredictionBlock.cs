using LiveSplit.Model;
using LiveSplit.Model.Comparisons;
using LiveSplit.TimeFormatters;
using LiveSplit.Tui.Rendering;
using LiveSplit.UI;
using System;
using System.Collections.Generic;
using System.Linq;
using Tessera;

namespace LiveSplit.Tui.Native;

/// <summary>
/// Where the run is going. A best possible time alone says little, so this adds how much of the room between it and the
/// personal best is left, and what the last split has done to it.
/// </summary>
internal sealed class PredictionBlock : NativeBlock
{
    private readonly DeltaTimeFormatter deltaFormat = new() { Accuracy = TimeAccuracy.Hundredths };
    private readonly ITimeFormatter format = new RegularTimeFormatter(TimeAccuracy.Tenths);
    private IRun run;
    private int split = -1;
    private TimeSpan? before, now, change;

    public override int Keep => 45;

    public override IEnumerable<(int rows, int rank)> Sizes(Scene scene, int width)
    {
        yield return (1, 0);
        yield return (scene.State.Run[^1].PersonalBestSplitTime[scene.State.CurrentTimingMethod] == null ? 4 : 5, 40);
    }

    private string Comparison(LiveSplitState state)
    {
        string name = Peek.Get<string>(Peek.Raw(Component.Component, "Settings"), "Comparison");
        return name != null && name != "Current Comparison" && state.Run.Comparisons.Contains(name) ? name : state.CurrentComparison;
    }

    public override void Update(Scene scene, int width)
    {
        base.Update(scene, width);
        LiveSplitState state = scene.State;
        TimeSpan? value = Peek.Raw(Peek.Raw(Component.Component, "InternalComponent"), "TimeValue") as TimeSpan?;
        if (state.CurrentSplitIndex != split || state.Run != run)
        {
            // Compares two moments in which a segment had just begun, as in between the time only ever gets worse.
            bool next = state.Run == run && split >= 0 && state.CurrentSplitIndex == split + 1;
            change = next ? value - before : null;
            before = value;
            (run, split) = (state.Run, state.CurrentSplitIndex);
        }

        now = value;
    }

    public override void Draw(Scene scene, int width, int height)
    {
        Tessera.Ui ui = scene.Ui;
        LiveSplitState state = scene.State;
        TimingMethod method = state.CurrentTimingMethod;
        (SimpleLabel name, SimpleLabel value) = TileBlock.LabelsOf(Component.Component);
        bool best = Comparison(state) == BestSegmentsComparisonGenerator.ComparisonName, tall = height >= 4;
        ui.Card(0, 0, width, height, Surface(scene), tall ? Shape.Soft : Shape.Sharp);
        string label = TileBlock.Sentence(name.Text), time = value.Text ?? "";
        TimeSpan? pb = state.Run[^1].PersonalBestSplitTime[method], room = pb - now;
        bool finished = state.CurrentPhase == TimerPhase.Ended;
        string verdict = room == null ? "" : room > TimeSpan.Zero ? $"{format.Format(room)} under PB" : room == TimeSpan.Zero ? "same as PB" : $"{format.Format(-room)} over PB";
        Color side = room == null || room == TimeSpan.Zero ? Color.Muted : scene.Side(-room, Color.Surface);
        int x = 3, inner = width - (x * 2);

        Color own = scene.Chosen(Peek.Raw(Component.Component, "Settings"), "OverrideTimeColor", "TimeColor", Color.Surface) ?? scene.Text, quiet = scene.Chosen(Peek.Raw(Component.Component, "Settings"), "OverrideTextColor", "TextColor", Color.Surface) ?? Color.Muted;

        if (!tall)
        {
            int used = ui.TextWidth(time);
            ui.Text(width - x - used, 0, time, own, Style.Bold);
            int space = inner - used - 2, wanted = ui.TextWidth(verdict);
            string shown = LayoutView.TextOf(name, Math.Max(1, space));
            shown = shown == name.Text ? label : shown;
            ui.Text(x, 0, shown, quiet, w: Math.Max(1, space));
            if (verdict.Length > 0 && ui.TextWidth(shown) + wanted + 2 <= space)
            {
                ui.Text(width - x - used - 2 - wanted, 0, verdict, side);
            }

            return;
        }

        // The heading and what it means for the personal best.
        ui.Text(x, 1, label, quiet, w: inner);
        if (ui.TextWidth(label) + ui.TextWidth(verdict) + 2 <= inner)
        {
            ui.Text(x, 1, verdict, side, Style.Right, inner);
        }

        // The value and what the last split did to it.
        int end = x + ui.Text(x, 2, time, own, Style.Bold, inner);
        if (change is { } by && !finished)
        {
            // Rounding decides, or a segment as fast as the best one could look like a loss of nothing.
            double seconds = Math.Round(by.TotalSeconds, 2);
            Color color = seconds > 0 ? scene.Behind(Color.Surface) : seconds < 0 ? scene.Gold(Color.Surface) : Color.Muted;
            float flash = ui.Flash("prediction", split, 1.2f);
            string text = seconds == 0 ? "nothing lost in the last split" : $"{deltaFormat.Format(by)} by the last split";
            if (ui.TextWidth(text) + 3 <= inner - (end - x))
            {
                ui.Text(x, 2, text, ui.Mix(ui.Mix(color, Color.Surface, 0.15f), Color.Text, flash), Style.Right, inner);
            }
        }

        TimeSpan? total = pb - state.Run[^1].Comparisons[BestSegmentsComparisonGenerator.ComparisonName][method];
        if (finished)
        {
            if (pb - total is { } perfect && now is { } final)
            {
                string lost = final > perfect ? $"{format.Format(final - perfect)} slower than the best segments" : "as fast as the best segments";
                ui.Text(x, 3, lost, Color.Faint, w: inner);
            }

            return;
        }

        if (best && total > TimeSpan.Zero && room != null)
        {
            // What can still be lost before the personal best is out of reach.
            float left = (float)Math.Clamp(room.Value / total.Value, 0, 1);
            left = scene.Follow("prediction.room", left, 0.3f);
            string text = left > 0 ? $"{left * 100:0} % room left" : "out of reach";
            const int wide = 15;
            bool low = left < 0.2f;
            Color track = left > 0 ? Color.SurfaceHighest : ui.Mix(Color.Bad, Color.Surface, 0.7f);
            scene.ThinGauge(x, 3, inner - wide - 2, left, low ? Color.Warning : Color.Primary, low ? Color.Warning : Color.Tertiary, track);
            ui.Text(x + inner - wide, 3, text, Color.Faint, Style.Right, wide);
        }
        else if (now != null && pb != null)
        {
            // How far along the predicted run is.
            float done = now > TimeSpan.Zero && state.CurrentTime[method] is { } current ? (float)Math.Clamp(current / now.Value, 0, 1) : 0;
            string text = $"{done * 100:0} % done";
            scene.ThinGauge(x, 3, inner - 12, done, Color.Primary, Color.Tertiary, Color.SurfaceHighest);
            ui.Text(x + inner - 10, 3, text, Color.Faint, Style.Right, 10);
        }
    }
}
