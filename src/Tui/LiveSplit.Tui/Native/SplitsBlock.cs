using LiveSplit.Model;
using LiveSplit.Model.Comparisons;
using LiveSplit.TimeFormatters;
using LiveSplit.Tui.Rendering;
using LiveSplit.UI;
using LiveSplit.UI.Components;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Xml;
using Tessera;

namespace LiveSplit.Tui.Native;

/// <summary>
/// The list of splits, both with and without sections. The current one is a surface of its own that moves along, and the
/// line above shows the whole run at once.
/// </summary>
internal sealed partial class SplitsBlock : NativeBlock
{
    private sealed record Row(int Index, IComponent Source, ISegment Split, bool Header, bool Active, bool Highlight)
    {
        public int Target { get; set; }
    }

    /// <summary>What there's space for in a certain height.</summary>
    private readonly record struct Plan(bool Heading, bool Space, int Hero, int List);

    private const int Padding = 2, Marker = 2;
    private const float Slide = 0.22f;

    private readonly ITimeFormatter segmentFormat = new RegularTimeFormatter(TimeAccuracy.Tenths);
    private readonly DeltaTimeFormatter changeFormat = new();
    private readonly List<string> keys = [];
    private int[] widths = [];
    private object widthsFor;

    // A copy of the component, as the number of splits depends on the terminal here and not on the layout. This way, it's
    // still LiveSplit itself that decides which ones are shown.
    private IComponent copy;
    private XmlElement settings;
    private int count, hash;
    private long checkedAt;

    public override int Keep => 90;
    public override bool Stretches => true;
    public override void Update(Scene scene, int width) { }

    private bool IsSections => Component.Component.GetType().Assembly.GetName().Name == "LiveSplit.Subsplits";
    private object Settings => Peek.Raw(Component.Component, "Settings");

    // ---- Size ----

    /// <summary>The most rows there can be at any point of the run, so the surface never changes its size.</summary>
    private int MostRows(IRun run)
    {
        if (!IsSections)
        {
            return run.Count;
        }

        int sections = 0, largest = 0, current = 0;
        for (int i = 0; i < run.Count; i++)
        {
            if (run[i].Name.StartsWith('-') && i < run.Count - 1)
            {
                current++;
                continue;
            }

            sections++;
            largest = Math.Max(largest, current);
            current = 0;
        }

        int header = Peek.Get<bool>(Settings, "ShowHeader") && largest > 0 ? 1 : 0;
        return Peek.Get<bool>(Settings, "ShowSubsplits") ? run.Count + header
            : Peek.Get<bool>(Settings, "HideSubsplits") ? sections + header
            : Peek.Get<bool>(Settings, "CurrentSectionOnly") ? largest + 1 + header
            : sections + largest + header;
    }

    public override IEnumerable<(int rows, int rank)> Sizes(Scene scene, int width)
    {
        int most = MostRows(scene.State.Run), full = 2 + 1 + most + 3;
        int least = Math.Min(full, 10);
        for (int rows = least; rows <= full; rows++)
        {
            yield return (rows, 30);
        }

        // A heading, a free line, and finally some air between the splits.
        yield return (full + 1, 47);
        yield return (full + 2, 48);
        yield return (full + most, 80);
        // Two lines for each, with its icon and how long it takes.
        yield return ((most * 3) + 5, 82);
    }

    private static Plan PlanFor(int height, int most)
    {
        int inside = height - 2, hero = inside >= 11 || inside >= most + 4 ? 4 : inside >= 5 ? 2 : 1, spare = inside - 1 - most - (hero - 1);
        bool heading = spare >= 1, space = spare >= 2;
        return new Plan(heading, space, hero, inside - 1 - (heading ? 1 : 0) - (space ? 1 : 0));
    }

    // ---- The component ----

    private IComponent Prepare(Scene scene, int rows, int width)
    {
        LiveSplitState state = scene.State;
        if (copy == null || Environment.TickCount64 - checkedAt > 250)
        {
            // Settings can be changed at any time in the layout editor.
            checkedAt = Environment.TickCount64;
            int now = Component.Component.GetType().GetMethod("GetSettingsHashCode")?.Invoke(Component.Component, null) as int? ?? 0;
            if (copy == null || now != hash)
            {
                hash = now;
                copy?.Dispose();
                copy = ComponentManager.LoadLayoutComponent(Component.Path, state).Component;
                settings = (XmlElement)Component.Component.GetSettings(new XmlDocument());
                count = 0;
            }
        }

        if (rows != count && settings["VisualSplitCount"] is { } node)
        {
            node.InnerText = (count = rows).ToString();
            copy.SetSettings(settings);
        }

        LayoutView.Run(copy, state, width, 1);
        // The first pass measures and rebuilds the list if its length has changed, only then the rows get their texts.
        copy.Update(LayoutView.Ignore, state, width, 0, LayoutMode.Vertical);
        return copy;
    }

    private List<Row> RowsOf(LiveSplitState state, out bool gap)
    {
        var rows = new List<Row>();
        gap = false;
        bool separated = false;
        foreach (IComponent child in (IEnumerable)Peek.Raw(copy, "Components"))
        {
            if (child is SeparatorComponent separator && rows.Count > 0)
            {
                separated = separator.DisplayedSize > 1;
            }
            else if (child.GetType().Name == "SplitComponent" && Peek.Get<ISegment>(child, "Split") is { } split)
            {
                bool header = Peek.Get<bool>(child, "Header");
                rows.Add(new Row(state.Run.IndexOf(split), child, split, header, !header && Peek.Get<bool>(child, "IsActive"), Peek.Get<bool>(child, "IsHighlight")));
                gap = separated;
                separated = false;
            }
        }

        return rows;
    }

    // ---- Times ----

    /// <summary>How long a segment takes according to what the run is compared to.</summary>
    private static TimeSpan? Target(LiveSplitState state, int index)
    {
        TimeSpan? end = state.Run[index].Comparisons[state.CurrentComparison][state.CurrentTimingMethod];
        for (int i = index - 1; i >= 0; i--)
        {
            if (state.Run[i].Comparisons[state.CurrentComparison][state.CurrentTimingMethod] is { } start)
            {
                return end - start;
            }
        }

        return end;
    }

    private static bool IsBest(LiveSplitState state, int index)
        => state.LayoutSettings.ShowBestSegments && index < state.CurrentSplitIndex && LiveSplitStateHelper.CheckBestSegment(state, index, state.CurrentTimingMethod);

    private static Color OutcomeOf(Scene scene, int index, Color on)
    {
        LiveSplitState state = scene.State;
        return IsBest(state, index) ? scene.Gold(on)
            : scene.Side(LiveSplitStateHelper.GetPreviousSegmentDelta(state, index, state.CurrentComparison, state.CurrentTimingMethod), on);
    }

    // ---- Drawing ----

    public override void Draw(Scene scene, int width, int height)
    {
        Tessera.Ui ui = scene.Ui;
        LiveSplitState state = scene.State;
        ui.Card(0, 0, width, height, Surface(scene));
        int most = MostRows(state.Run);
        Plan plan = PlanFor(height, most);
        int extra = state.CurrentPhase is TimerPhase.Running or TimerPhase.Paused ? plan.Hero - 1 : 0, fits = Math.Max(2, plan.List - extra);
        if (most > fits)
        {
            // One line tells how many are left out before the last one.
            fits = Math.Max(2, fits - (fits > 4 ? 1 : 0));
        }

        Prepare(scene, IsSections ? fits : Math.Min(fits, state.Run.Count), width);
        List<Row> rows = RowsOf(state, out bool gap);
        MeasureColumns(state, rows);

        int y = 1;
        if (plan.Heading)
        {
            DrawHeading(scene, y++, width);
        }

        DrawRun(scene, Padding + 1, y++, width - ((Padding + 1) * 2), plan.Space);
        y += plan.Space ? 1 : 0;
        // The current one has air of its own, so there's a gap less.
        bool airy = (rows.Count * 2) - 1 + extra - (extra > 1 ? 1 : 0) <= plan.List, large = rows.Count * 3 <= plan.List;
        ui.PushView(0, y, width, plan.List);
        try
        {
            DrawList(scene, rows, width, plan, large ? 2 : 1, airy, gap && rows.Count > 2);
        }
        finally
        {
            ui.PopView();
        }

        if (!IsSections && state.Run.Count > rows.Count && rows.Count > 0)
        {
            ui.Scrollbar(width - 1, y, plan.List, rows[0].Index, rows.Count, state.Run.Count);
        }
    }

    private void DrawHeading(Scene scene, int y, int width)
    {
        Tessera.Ui ui = scene.Ui;
        LiveSplitState state = scene.State;
        int total = state.Run.Count, at = state.CurrentSplitIndex;
        string text = state.CurrentPhase switch
        {
            TimerPhase.NotRunning => total == 1 ? "1 split" : $"{total} splits",
            TimerPhase.Ended => $"All {total} splits done",
            _ => $"Split {at + 1} of {total}"
        };
        int used = ui.Text(Padding + 1, y, text, Color.Muted, w: width - (Padding * 2));

        // The names of the columns if the layout wants them, otherwise what they compare to.
        List<object> columns = ColumnsOf();
        int right = width - Padding - 1;
        if (Peek.Get<bool>(Settings, "ShowColumnLabels"))
        {
            for (int i = columns.Count - 1; i >= 0 && i < widths.Length; i--)
            {
                ui.Text(right - widths[i], y, Peek.Get<string>(columns[i], "Name"), Color.Faint, Style.Right, widths[i]);
                right -= widths[i] + 2;
            }

            return;
        }

        string against = state.CurrentComparison == NoneComparisonGenerator.ComparisonName ? "No comparison" : $"vs. {state.CurrentComparison}";
        if (used + ui.TextWidth(against) + 4 < width - (Padding * 2))
        {
            ui.Text(Padding, y, against, Color.Faint, Style.Right, right - Padding);
        }
    }

    /// <summary>
    /// The whole run in one line. Every segment is as long as it takes, and gets the color of how it went. What's done of
    /// the current one is bright.
    /// </summary>
    private static void DrawRun(Scene scene, int x, int y, int width, bool low)
    {
        Tessera.Ui ui = scene.Ui;
        LiveSplitState state = scene.State;
        int n = state.Run.Count;
        TimingMethod method = state.CurrentTimingMethod;
        double[] ends = new double[n];
        double last = 0;
        TimeSpan? final = state.Run[^1].Comparisons[state.CurrentComparison][method];
        for (int i = 0; i < n; i++)
        {
            double end = final > TimeSpan.Zero ? (state.Run[i].Comparisons[state.CurrentComparison][method] ?? TimeSpan.FromSeconds(last * final.Value.TotalSeconds)) / final.Value : (i + 1.0) / n;
            ends[i] = last = Math.Clamp(end, last, 1);
        }

        double within = 0;
        if (state.CurrentPhase is TimerPhase.Running or TimerPhase.Paused)
        {
            TimeSpan? target = Target(state, state.CurrentSplitIndex) ?? state.CurrentSplit.BestSegmentTime[method], live = LiveSplitStateHelper.GetLiveSegmentTime(state, state.CurrentSplitIndex, method);
            within = target > TimeSpan.Zero && live != null ? Math.Clamp(live.Value / target.Value, 0, 1) : 0;
        }

        // The end of a segment is half a cell shorter, or neighbours of the same color would melt together.
        bool gaps = width >= n * 3;
        for (int c = 0, i = 0; c < width; c++)
        {
            double at = (c + 0.5) / width;
            while (i < n - 1 && ends[i] <= at)
            {
                i++;
            }

            double start = i == 0 ? 0 : ends[i - 1];
            bool done = i < state.CurrentSplitIndex, current = i == state.CurrentSplitIndex;
            Color color = done ? OutcomeOf(scene, i, Color.Surface)
                : !current ? Color.SurfaceHighest
                : at <= start + ((ends[i] - start) * within) ? Color.Primary : ui.Mix(Color.Primary, Color.Surface, 0.62f);
            bool end = gaps && i < n - 1 && (c + 1.5) / width >= ends[i];
            ui.Text(x + c, y, low ? (end ? "▖" : "▄") : end ? "▘" : "▀", color);
        }
    }

    private string KeyOf(int index)
    {
        while (keys.Count <= index)
        {
            keys.Add("row" + keys.Count);
        }

        return keys[index];
    }

    private void DrawList(Scene scene, List<Row> rows, int width, Plan plan, int lines, bool airy, bool gap)
    {
        Tessera.Ui ui = scene.Ui;
        LiveSplitState state = scene.State;
        int hero = plan.Hero, y = 0, left = 0;
        for (int i = 0; i < rows.Count; i++)
        {
            if (gap && i == rows.Count - 1 && !airy)
            {
                left = rows[i].Index - rows[i - 1].Index - 1;
                if (y + 1 + (rows[i].Active ? hero : 1) <= plan.List && left > 0)
                {
                    ui.Text(Padding + Marker, y, IsSections ? "⋯" : $"{left} more", Color.Faint);
                    y++;
                }
            }

            // With padding of its own there's enough air around the current one already.
            rows[i].Target = y;
            y += (rows[i].Active ? hero : lines) + (airy && !(rows[i].Active && hero > 2) && !(i + 1 < rows.Count && rows[i + 1].Active && hero > 2) ? 1 : 0);
        }

        // The splits make space for the current one while it moves, so everything slides together.
        Row active = rows.Find(r => r.Active);
        ui.PushId(IsSections ? "sections" : "splits");
        if (active != null)
        {
            float top = ui.Anim("hero.y", active.Target, Slide), size = ui.AnimFrom("hero.h", 1, hero, Slide);
            DrawHero(scene, active, width, hero, top, size);
        }

        int finished = state.CurrentSplitIndex - 1;
        float flash = ui.Flash("done", state.CurrentSplitIndex, 0.9f);
        for (int i = rows.Count - 1; i >= 0; i--)
        {
            Row row = rows[i];
            int at = (int)MathF.Round(ui.AnimFrom(KeyOf((row.Index * 2) + (row.Header ? 1 : 0)), row.Target + 1, row.Target, Slide));
            if (row.Active)
            {
                continue;
            }

            if (row.Index == finished && !row.Header && flash > 0)
            {
                ui.Tint(0, at, width, lines, OutcomeOf(scene, finished, Color.Surface), flash * 0.5f);
            }

            int text = DrawRow(scene, row, at, width, Color.Surface, lines);
            if (lines > 1 && !row.Header)
            {
                DrawDetails(scene, row.Index, text, at + 1, width - Padding - 1 - text);
            }
        }

        ui.PopId();
    }

    /// <summary>The usual one of Windows is blue. Any other was chosen by someone.</summary>
    private Color HeroSurface(Scene scene)
    {
        System.Drawing.Color own = Peek.Get<System.Drawing.Color>(Settings, "CurrentSplitTopColor");
        return scene.Own(Settings, "CurrentSplitTopColor", 0x3373f4, Color.None) == null ? Color.PrimaryContainer : scene.Ui.Mix(Color.Surface, Color.Rgb(own.R, own.G, own.B), own.A / 255f);
    }

    /// <summary>The surface below the current split. While it moves, its edges are as far along as their tone is.</summary>
    private void DrawHero(Scene scene, Row row, int width, int hero, float top, float size)
    {
        Tessera.Ui ui = scene.Ui;
        LiveSplitState state = scene.State;
        Color surface = HeroSurface(scene);
        bool padded = hero > 2, still = top == row.Target && size == hero;
        if (still)
        {
            ui.Card(1, row.Target, width - 2, hero, surface, padded ? Shape.Soft : Shape.Sharp);
        }
        else
        {
            float from = top + (padded ? 0.5f : 0), to = Math.Max(from + 1, top + size - (padded ? 0.5f : 0));
            for (int y = (int)MathF.Floor(from); y < to; y++)
            {
                float covered = Math.Clamp(Math.Min(y + 1, to) - Math.Max(y, from), 0, 1);
                ui.Fill(1, y, width - 2, 1, ui.Mix(Color.Surface, surface, covered));
            }
        }

        int first = (int)MathF.Round(top) + (padded && size > hero - 1 ? 1 : 0);
        int lines = size > hero - 0.5f ? hero - (padded ? 2 : 0) : 1;
        for (int i = 0; i < lines; i++)
        {
            ui.Text(1, first + i, "▌", Color.Primary);
        }

        int text = DrawRow(scene, row, first, width, surface, lines);
        if (lines > 1)
        {
            DrawSegment(scene, text, first + 1, width - Padding - 1 - text, surface);
        }
    }

    /// <summary>
    /// The columns of the layout are about the whole run, so this is about the segment alone: how long it took and what
    /// that changed, or how long it should take.
    /// </summary>
    private void DrawDetails(Scene scene, int index, int x, int y, int width)
    {
        Tessera.Ui ui = scene.Ui;
        LiveSplitState state = scene.State;
        TimingMethod method = state.CurrentTimingMethod;
        int end = x + width;
        if (index < state.CurrentSplitIndex)
        {
            if (LiveSplitStateHelper.GetPreviousSegmentTime(state, index, method) is { } took)
            {
                x += ui.Text(x, y, segmentFormat.Format(took), Color.Faint, w: width) + 2;
                if (LiveSplitStateHelper.GetPreviousSegmentDelta(state, index, state.CurrentComparison, method) is { } change)
                {
                    ui.Text(x, y, Fitting(ui, changeFormat.Format(change), end - x), ui.Mix(OutcomeOf(scene, index, Color.Surface), Color.Surface, 0.3f));
                }
            }

            return;
        }

        TimeSpan? target = Target(state, index), best = state.Run[index].BestSegmentTime[method];
        if (target > TimeSpan.Zero)
        {
            x += ui.Text(x, y, segmentFormat.Format(target), Color.Faint, w: width) + 2;
        }

        if (best > TimeSpan.Zero && best != target)
        {
            ui.Text(x, y, Fitting(ui, $"★ {segmentFormat.Format(best)}", end - x), ui.Mix(scene.Gold(Color.Surface), Color.Surface, 0.45f));
        }
    }

    /// <summary>Half of a time would be a wrong one, so it's better to have none.</summary>
    private static string Fitting(Tessera.Ui ui, string text, int width) => ui.TextWidth(text) <= width ? text : "";

    /// <summary>How far the current segment is, compared to how long it should take. The best one is marked.</summary>
    private void DrawSegment(Scene scene, int x, int y, int width, Color surface)
    {
        Tessera.Ui ui = scene.Ui;
        LiveSplitState state = scene.State;
        TimingMethod method = state.CurrentTimingMethod;
        int index = state.CurrentSplitIndex;
        TimeSpan? live = LiveSplitStateHelper.GetLiveSegmentTime(state, index, method), best = state.CurrentSplit.BestSegmentTime[method], target = Target(state, index);
        Color quiet = ui.Mix(ui.Legible(Color.OnPrimaryContainer, surface), surface, 0.25f);
        if (!(target > TimeSpan.Zero))
        {
            target = best;
        }

        string now = segmentFormat.Format(live), goal = target > TimeSpan.Zero ? segmentFormat.Format(target) : "", fastest = best != null && best != target ? $"★ {segmentFormat.Format(best)}" : "";
        // Both sides keep their width, or the bar would jump with every digit.
        int nowWidth = Math.Max(ui.TextWidth(now), ui.TextWidth(goal)), right = x + width;
        ui.Text(x, y, now, quiet, Style.Bold);
        if (goal.Length == 0)
        {
            ui.Text(x + nowWidth + 2, y, "first time", quiet, w: Math.Max(1, width - nowWidth - 2));
            return;
        }

        if (width >= 46 && fastest.Length > 0)
        {
            right -= ui.TextWidth(fastest);
            ui.Text(right, y, fastest, scene.Gold(surface));
            right -= 2;
        }

        right -= ui.TextWidth(goal);
        ui.Text(right, y, goal, quiet);
        int from = x + nowWidth + 1, length = right - 1 - from;
        if (length < 6 || live == null)
        {
            return;
        }

        double scale = target.Value.TotalSeconds, done = live.Value.TotalSeconds / scale;
        bool late = done > 1;
        Color track = ui.Mix(surface, Color.Background, 0.5f), a = late ? ui.Legible(scene.Own("BehindLosingTimeColor") ?? Color.Bad, surface, 3) : Color.Primary, b = late ? a : Color.Tertiary;
        ui.Gauge(from, y, length, (float)Math.Min(1, done), a, b, track);
        if (best is { } b1 && b1 > TimeSpan.Zero && best < target)
        {
            int at = (int)(b1.TotalSeconds / scale * length);
            bool covered = done * length > at + 0.5;
            ui.Text(from + Math.Clamp(at, 0, length - 1), y, "▎", scene.Gold(track), bg: covered ? ui.Mix(a, b, (float)at / length) : track);
        }
    }

    private List<object> ColumnsOf() => [.. (Peek.Raw(copy, "ColumnsList") as IEnumerable ?? Array.Empty<object>()).Cast<object>()];

    private static IEnumerable<SimpleLabel> CellsOf(Row row)
        => row.Header
            ? [Peek.Get<SimpleLabel>(row.Source, "DeltaLabel"), Peek.Get<SimpleLabel>(row.Source, "TimeLabel")]
            : Peek.Get<IList<SimpleLabel>>(row.Source, "LabelsList") ?? [];

    /// <summary>Columns only ever grow. The live delta gets longer during a segment, and nothing should jump because of it.</summary>
    private void MeasureColumns(LiveSplitState state, List<Row> rows)
    {
        List<object> columns = ColumnsOf();
        object now = (state.Run, hash, columns.Count, state.CurrentTimingMethod);
        if (!now.Equals(widthsFor))
        {
            widthsFor = now;
            widths = [.. columns.Select(c => Peek.Get<bool>(Settings, "ShowColumnLabels") ? Math.Clamp(TextWidthOf(Peek.Get<string>(c, "Name")), 6, 14) : 6)];
        }

        foreach (Row row in rows.Where(r => !r.Header))
        {
            int i = 0;
            foreach (SimpleLabel label in CellsOf(row).Take(widths.Length))
            {
                widths[i] = Math.Max(widths[i], TextWidthOf(label.Text));
                i++;
            }
        }
    }

    private static int TextWidthOf(string text) => Terminal.TextWidth.Measure(text);

    /// <summary>One split. Returns where its name begins.</summary>
    private int DrawRow(Scene scene, Row row, int y, int width, Color surface, int lines)
    {
        Tessera.Ui ui = scene.Ui;
        LiveSplitState state = scene.State;
        bool past = row.Index < state.CurrentSplitIndex && !row.Header, last = row.Index == state.Run.Count - 1, best = past && IsBest(state, row.Index);
        int x = Padding + 1, right = width - Padding - 1;
        Color text = row.Active ? ui.Legible(Color.OnPrimaryContainer, surface) : row.Header ? Color.Secondary : past ? Color.Muted : Color.Text;
        Style style = row.Active || row.Header || row.Highlight ? Style.Bold : 0;

        // Times first, as they are what matters if there isn't enough space.
        SimpleLabel[] cells = [.. CellsOf(row)];
        for (int i = cells.Length - 1; i >= 0; i--)
        {
            string value = cells[i]?.Text ?? "";
            int reserved = row.Header ? (value.Length > 0 ? Math.Max(6, TextWidthOf(value)) : 0) : i < widths.Length ? widths[i] : 0;
            if (reserved == 0)
            {
                continue;
            }

            if (right - reserved < Math.Min(18, width / 2))
            {
                break;
            }

            Color quiet = row.Active ? ui.Legible(Color.OnPrimaryContainer, surface) : last && !row.Header ? Color.Text : Color.Muted, color = scene.Tone(cells[i].ForeColor, quiet, surface);
            bool delta = value.StartsWith('+') || value.StartsWith(TimeFormatConstants.MINUS);
            if (row.Active && delta)
            {
                // LiveSplit shows this one in white, as it isn't settled yet.
                color = value.StartsWith('+') ? scene.Behind(surface) : scene.Ahead(surface);
            }

            ui.Text(right - reserved, y, value, color, (delta || row.Active || last ? Style.Bold : 0) | Style.Right, reserved);
            right -= reserved + 2;
        }

        if (best)
        {
            ui.Text(x - 1, y, "★", scene.Gold(surface));
        }
        else if (row.Highlight)
        {
            ui.Text(x - 1, y, "›", Color.Primary, Style.Bold);
        }

        x += 1 + (Peek.Get<bool>(row.Source, "Indent") ? 2 : 0);
        // In a single line, icons would be four pixels.
        if (lines > 1 && Peek.Get<bool>(row.Source, "DisplayIcon"))
        {
            if (scene.HasPicture(row.Split.Icon))
            {
                scene.DrawPicture(row.Split.Icon, x, y, lines * 2, lines);
            }

            x += (lines * 2) + 1;
        }

        int space = right - x;
        if (space > 0 && Peek.Get<SimpleLabel>(row.Source, "NameLabel") is { } name)
        {
            ui.Text(x, y, LayoutView.TextOf(name, space), scene.Tone(name.ForeColor, text, surface), style, space);
        }

        return x;
    }
}
