using LiveSplit.Model;
using LiveSplit.TimeFormatters;
using LiveSplit.Tui.Screens;
using System;
using System.Collections.Generic;
using System.Linq;
using Tessera;

namespace LiveSplit.Tui.Native;

/// <summary>
/// Not a component, but what the space is used for that none of them needs: how the current segment went in earlier
/// attempts, or before and after a run, how the finished ones did. Like in the graph, up is faster.
/// </summary>
internal sealed class HistoryBlock(LiveSplitState state) : NativeBlock
{
    private const int Padding = 3, Least = 8, Shown = 60;
    private readonly InsightsView insights = new(state);
    private readonly RegularTimeFormatter tenths = new(TimeAccuracy.Tenths), seconds = new();

    public override int Keep => 5;
    public override bool Stretches => true;
    public override void Update(Scene scene, int width) { }

    private bool Active => state.CurrentPhase is TimerPhase.Running or TimerPhase.Paused;

    public override IEnumerable<(int rows, int rank)> Sizes(Scene scene, int width)
    {
        yield return (0, 0);
        InsightsView.Statistics data = insights.Read();
        if (width < 44 || (Active ? data.Segment.Count : Math.Max(data.Finished.Count, data.Segment.Count)) < 2)
        {
            yield break;
        }

        yield return (Least, 81);
        for (int rows = Least + 1; rows <= 30; rows++)
        {
            yield return (rows, 92);
        }
    }

    public override void Draw(Scene scene, int width, int height)
    {
        InsightsView.Statistics data = insights.Read();
        // Where runs end takes a list, which needs some more space.
        bool two = width >= 88 && data.Survivors.Length > 1 && data.Survivors[0] > 0;
        int left = two ? (width - 1) * 3 / 5 : width;
        scene.Place(null, 0, 0, left, height, () => DrawTimes(scene, data, left, height));
        if (two)
        {
            scene.Place(null, left + 1, 0, width - left - 1, height, () => DrawEnds(scene, data, width - left - 1, height));
        }
    }

    private void DrawTimes(Scene scene, InsightsView.Statistics data, int width, int height)
    {
        Tessera.Ui ui = scene.Ui;
        ui.Card(0, 0, width, height, Color.Surface);
        bool runs = !Active && data.Finished.Count > 1;
        List<double> times = [.. (runs ? data.Finished : [.. data.Segment.Select(s => s.seconds)]).TakeLast(Shown)];
        int x = Padding, inner = width - (Padding * 2), rows = height - (height > 9 ? 6 : 5);
        string name = runs ? "Finished runs" : $"{data.SegmentName.TrimStart('-')} in earlier runs", count = times.Count == 1 ? "" : $"last {times.Count}";
        ui.Text(x, 1, name, Color.Muted, w: inner - ui.TextWidth(count) - 2);
        ui.Text(x, 1, count, Color.Faint, Style.Right, inner);

        // A few disastrous attempts shouldn't flatten everything else.
        double[] sorted = [.. times.Order()];
        double fast = sorted[0], slow = Math.Max(sorted[(int)((sorted.Length - 1) * 0.95)], fast + 0.1);
        TimeSpan? target = runs ? null : insights.TargetOf(Math.Max(0, state.CurrentSplitIndex));
        double middle = target?.TotalSeconds ?? slow;
        float[] points = new float[inner * 2];
        for (int i = 0; i < points.Length; i++)
        {
            double at = (double)i / (points.Length - 1) * (times.Count - 1);
            int a = (int)at, b = Math.Min(a + 1, times.Count - 1);
            points[i] = -(float)Math.Clamp(times[a] + ((times[b] - times[a]) * (at - a)), fast, slow);
        }

        double zero = Math.Clamp((middle - fast) / (slow - fast), 0, 1);
        if (target != null)
        {
            ui.Text(x, 2 + (int)Math.Round((rows - 1) * zero), new string('─', inner), Color.Line);
        }

        ui.Plot(x, 2, inner, rows, points, -(float)slow, -(float)fast, -(float)middle, target != null ? scene.Ahead(Color.Surface) : Color.Primary, scene.Behind(Color.Surface));

        // The numbers in columns of the same width.
        TimeSpan median = TimeSpan.FromSeconds(sorted[sorted.Length / 2]), average = TimeSpan.FromSeconds(times.Average());
        ITimeFormatter format = runs ? seconds : tenths;
        var facts = new List<(string name, string value, Color color)>
        {
            ("Best", format.Format(runs ? data.Pb ?? TimeSpan.FromSeconds(fast) : data.SegmentBest), scene.Gold(Color.Surface)),
            ("Median", format.Format(median), scene.Text),
            ("Average", format.Format(average), scene.Text)
        };
        if (runs)
        {
            facts.Add(("Finished", $"{data.FinishedCount} of {data.Attempts}", scene.Text));
        }
        else if (data.SegmentChance is { } chance)
        {
            facts.Add(("On PB pace", $"{chance * 100:0} %", scene.Text));
        }

        int each = inner / facts.Count;
        for (int i = 0; i < facts.Count; i++)
        {
            ui.Text(x + (i * each), height - 3, facts[i].name, Color.Faint, w: each - 1);
            ui.Text(x + (i * each), height - 2, facts[i].value, facts[i].color, Style.Bold, each - 1);
        }
    }

    /// <summary>The splits that lose the most runs, in the order they are played.</summary>
    private void DrawEnds(Scene scene, InsightsView.Statistics data, int width, int height)
    {
        Tessera.Ui ui = scene.Ui;
        ui.Card(0, 0, width, height, Color.Surface);
        int x = Padding, inner = width - (Padding * 2), y = 2;
        ui.Text(x, 1, "Where runs end", Color.Muted, w: inner);
        var losses = InsightsView.Losses(state.Run, data).OrderByDescending(l => l.lost).Take(height - 3).Where(l => l.lost > 0).OrderBy(l => l.index).ToList();
        int max = losses.Count == 0 ? 1 : losses.Max(l => l.lost), names = Math.Min(20, inner / 2), bar = inner - names - 6;
        y += losses.Count + 4 <= height ? 1 : 0;
        foreach ((int index, int lost) in losses)
        {
            bool current = index == state.CurrentSplitIndex;
            ui.Text(x, y, state.Run[index].Name.TrimStart('-'), current ? scene.Text : Color.Faint, w: names);
            scene.ThinGauge(x + names + 1, y, bar, (float)lost / max, current ? Color.Primary : ui.Mix(Color.Muted, Color.Surface, 0.35f), current ? Color.Tertiary : ui.Mix(Color.Muted, Color.Surface, 0.35f), Color.Surface);
            ui.Text(x, y, lost.ToString(), Color.Muted, Style.Right, inner);
            y++;
        }
    }
}
