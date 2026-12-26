using LiveSplit.Model;
using LiveSplit.TimeFormatters;
using LiveSplit.Tui.Rendering;
using LiveSplit.UI.Components;
using System;
using System.Collections.Generic;
using System.Linq;
using Tessera;

namespace LiveSplit.Tui.Native;

/// <summary>How the lead has changed over the run. Being ahead is up, unless the graph is flipped.</summary>
internal sealed class GraphBlock : NativeBlock
{
    private readonly DeltaTimeFormatter format = new();

    public override int Keep => 20;
    public override bool Stretches => true;

    public override IEnumerable<(int rows, int rank)> Sizes(Scene scene, int width)
    {
        // Nice to have, but nothing that other things should become smaller for.
        yield return (0, 0);
        yield return (5, 44);
        yield return (7, 55);
        for (int rows = 8; rows <= 40; rows++)
        {
            yield return (rows, rows <= 16 ? 75 : rows <= 28 ? 90 : 95);
        }
    }

    public override void Draw(Scene scene, int width, int height)
    {
        Tessera.Ui ui = scene.Ui;
        LiveSplitState state = scene.State;
        ui.Card(0, 0, width, height, Surface(scene));
        object settings = Peek.Raw(Component.Component, "Settings");
        object graph = (Peek.Raw(Peek.Raw(Component.Component, "InternalComponent"), "VisibleComponents") as IEnumerable<IComponent>)?.FirstOrDefault(x => x.GetType().Name == "GraphComponent");
        List<TimeSpan?> deltas = Peek.Get<List<TimeSpan?>>(graph, "Deltas") ?? [];
        bool live = Peek.Get<bool>(graph, "IsLiveDeltaActive"), flip = Peek.Get<bool>(settings, "FlipGraph");
        string comparison = Peek.Get<string>(settings, "Comparison");
        comparison = comparison != null && state.Run.Comparisons.Contains(comparison) ? comparison : state.CurrentComparison;
        TimingMethod method = state.CurrentTimingMethod;

        // The splits are as far apart as they are in time.
        var points = new List<(double at, double lead)> { (0, 0) };
        for (int i = 0; i < Math.Min(deltas.Count, state.Run.Count); i++)
        {
            if (deltas[i] is { } delta && state.Run[i].SplitTime[method] is { } time)
            {
                points.Add((time.TotalSeconds, -delta.TotalSeconds));
            }
        }

        if (live && deltas[^1] is { } current && state.CurrentTime[method] is { } now)
        {
            points.Add((now.TotalSeconds, -current.TotalSeconds));
        }

        int x = 3, inner = width - 6, rows = height - 3;
        ui.Text(x, 1, "Lead over the run", Color.Muted, w: inner);
        double end = Math.Max(points[^1].at, state.Run[^1].Comparisons[comparison][method]?.TotalSeconds ?? 0);
        double high = Math.Max(0.5, points.Max(p => p.lead)), low = Math.Min(-0.5, points.Min(p => p.lead));
        if (points.Count > 1)
        {
            TimeSpan last = TimeSpan.FromSeconds(-points[^1].lead);
            ui.Text(x, 1, format.Format(last), scene.Side(last, Color.Surface), Style.Bold | Style.Right, inner);
        }

        // Where neither is ahead. The plot goes on top of it.
        (double min, double max) = flip ? (-high, -low) : (low, high);
        int zero = 2 + (int)Math.Round((rows - 1) * Math.Clamp(max / (max - min), 0, 1));
        ui.Text(x, zero, new string('─', Math.Max(1, inner)), Color.Line);
        if (points.Count < 2 || end <= 0)
        {
            return;
        }

        int wide = Math.Clamp((int)Math.Ceiling(inner * points[^1].at / end), 1, inner);
        float[] values = new float[wide * 2];
        for (int i = 0, p = 0; i < values.Length; i++)
        {
            double at = points[^1].at * i / Math.Max(1, values.Length - 1);
            while (p < points.Count - 2 && points[p + 1].at < at)
            {
                p++;
            }

            double length = points[p + 1].at - points[p].at, t = length > 0 ? Math.Clamp((at - points[p].at) / length, 0, 1) : 1;
            double lead = points[p].lead + ((points[p + 1].lead - points[p].lead) * t);
            values[i] = (float)(flip ? -lead : lead);
        }

        Color ahead = scene.Own(settings, "AheadGraphColor", 0x287334, Color.Surface) ?? scene.Ahead(Color.Surface), behind = scene.Own(settings, "BehindGraphColor", 0x732828, Color.Surface) ?? scene.Behind(Color.Surface);
        ui.Plot(x, 2, wide, rows, values, (float)min, (float)max, 0, flip ? behind : ahead, flip ? ahead : behind);
    }
}
