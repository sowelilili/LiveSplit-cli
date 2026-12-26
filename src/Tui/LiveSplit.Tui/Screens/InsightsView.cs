using LiveSplit.Model;
using LiveSplit.TimeFormatters;
using LiveSplit.Tui.Rendering;
using LiveSplit.Tui.Terminal;
using LiveSplit.Tui.Ui;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;

namespace LiveSplit.Tui.Screens;

/// <summary>What the history of the splits says about the run. Terminals tend to have the space for it.</summary>
public sealed class InsightsView(LiveSplitState state)
{
    public const int MinWidth = 38;
    private readonly ITimeFormatter time = new RegularTimeFormatter(TimeAccuracy.Seconds);
    private readonly ITimeFormatter shortTime = new ShortTimeFormatter();
    private readonly DeltaTimeFormatter delta = new();

    private object key;
    private Statistics data;

    internal sealed class Statistics
    {
        public List<double> Finished = [];
        public int Attempts, FinishedCount;
        public TimeSpan Playtime;
        public TimeSpan? Pb, SumOfBest;
        public int[] Survivors;
        public List<(double seconds, bool best)> Segment = [];
        public TimeSpan? SegmentBest, SegmentAverage, SegmentMedian;
        public double? SegmentChance;
        public string SegmentName = "";
    }

    private static Statistics Compute(LiveSplitState state, int segment)
    {
        IRun run = state.Run;
        TimingMethod method = state.CurrentTimingMethod;
        var s = new Statistics { Attempts = run.AttemptCount, Pb = run[^1].PersonalBestSplitTime[method] };
        s.Finished = [.. run.AttemptHistory.Where(x => x.Time[method] != null).Select(x => x.Time[method].Value.TotalSeconds)];
        s.FinishedCount = s.Finished.Count;
        foreach (Attempt attempt in run.AttemptHistory)
        {
            s.Playtime += attempt.Duration ?? TimeSpan.Zero;
        }

        s.SumOfBest = SumOfBest.CalculateSumOfBest(run, state.Settings.SimpleSumOfBest, false, method);

        // How many of the recorded attempts got past each split.
        s.Survivors = new int[run.Count];
        foreach (Attempt attempt in run.AttemptHistory)
        {
            int last = -1;
            for (int i = 0; i < run.Count; i++)
            {
                if (run[i].SegmentHistory.ContainsKey(attempt.Index))
                {
                    last = i;
                }
            }

            for (int i = 0; i <= last; i++)
            {
                s.Survivors[i]++;
            }
        }

        ISegment current = run[segment];
        s.SegmentName = current.Name;
        s.SegmentBest = current.BestSegmentTime[method];
        List<TimeSpan> times = [.. current.SegmentHistory.Where(x => x.Key > 0 && x.Value[method] != null).OrderBy(x => x.Key).Select(x => x.Value[method].Value)];
        TimeSpan best = TimeSpan.MaxValue;
        foreach (TimeSpan t in times)
        {
            s.Segment.Add((t.TotalSeconds, t < best));
            best = t < best ? t : best;
        }

        if (times.Count > 0)
        {
            s.SegmentAverage = TimeSpan.FromTicks((long)times.Average(x => x.Ticks));
            s.SegmentMedian = times.Order().ElementAt(times.Count / 2);
            TimeSpan? target = Target(run, segment, method);
            s.SegmentChance = target == null ? null : times.Count(x => x <= target) / (double)times.Count;
        }

        return s;
    }

    private static TimeSpan? Target(IRun run, int segment, TimingMethod method)
        => run[segment].PersonalBestSplitTime[method] - (segment == 0 ? TimeSpan.Zero : run[segment - 1].PersonalBestSplitTime[method]);

    /// <summary>What there is to know at the moment. Only worked out again if something has changed.</summary>
    internal Statistics Read()
    {
        IRun run = state.Run;
        int segment = Math.Clamp(state.CurrentSplitIndex, 0, run.Count - 1);
        object now = (run, run.AttemptHistory.Count, segment, state.CurrentTimingMethod, run.Count, run[segment].Name);
        if (!now.Equals(key))
        {
            key = now;
            data = Compute(state, segment);
        }

        return data;
    }

    /// <summary>How many of the recorded attempts ended in each split.</summary>
    internal static List<(int index, int lost)> Losses(IRun run, Statistics data)
        => [.. data.Survivors.Select((alive, i) => (i, (i == 0 ? run.AttemptHistory.Count : data.Survivors[i - 1]) - alive))];

    internal TimeSpan? TargetOf(int segment) => Target(state.Run, Math.Min(segment, state.Run.Count - 1), state.CurrentTimingMethod);

    public void Draw(Canvas c)
    {
        IRun run = state.Run;
        Read();
        int x = 2, width = c.Width - 3, y = 0;
        for (int j = 0; j < c.Height && !Theme.Current.Frameless; j++)
        {
            c.Set(0, j, "│", Theme.Border);
        }

        void Heading(string text)
        {
            c.Text(x, y, Theme.Current.Frameless ? text : text.ToUpperInvariant(), Theme.Accent, null, Style.Bold);
            y++;
        }

        void Pair(string name, string value, Rgb? color = null)
        {
            c.Text(x, y, name, Theme.Muted);
            c.Text(x, y, width, value, Align.Right, color ?? Theme.Text);
            y++;
        }

        Heading("Run");
        Pair("Personal best", time.Format(data.Pb));
        Pair("Sum of best", time.Format(data.SumOfBest), Theme.Gold);
        if (data.Pb - data.SumOfBest is { } save && save > TimeSpan.Zero)
        {
            Pair("Possible time save", shortTime.Format(save));
        }

        Pair("Attempts", data.Attempts == 0 ? "0" : $"{data.FinishedCount} of {data.Attempts} finished ({100.0 * data.FinishedCount / data.Attempts:0.#}%)");
        Pair("Playtime", data.Playtime.TotalHours >= 1 ? $"{(int)data.Playtime.TotalHours} h {data.Playtime.Minutes} min" : $"{data.Playtime.Minutes} min");
        y++;

        int remaining = c.Height - y;
        if (data.Finished.Count > 1 && remaining > 14)
        {
            Heading("Finished runs");
            Chart(c.View(x, y, width, 4), data.Finished, null);
            y += 4;
            c.Text(x, y, time.Format(TimeSpan.FromSeconds(data.Finished.Min())), Theme.Good);
            c.Text(x, y, width, time.Format(TimeSpan.FromSeconds(data.Finished.Max())), Align.Right, Theme.Bad);
            y += 2;
        }

        if (c.Height - y > 6)
        {
            string name = data.SegmentName.TrimStart('-');
            Heading(name.Length > 0 ? TextWidth.Fit(name, width) : "Segment");
            if (data.Segment.Count > 1)
            {
                Chart(c.View(x, y, width, 4), [.. data.Segment.Select(p => p.seconds)], data.Segment);
                y += 4;
            }

            Pair("Best", shortTime.Format(data.SegmentBest), Theme.Gold);
            Pair("Median", shortTime.Format(data.SegmentMedian));
            Pair("Average", shortTime.Format(data.SegmentAverage));
            if (data.SegmentChance is { } chance)
            {
                Pair("Chance to keep PB pace", $"{chance * 100:0}%", chance > 0.5 ? Theme.Good : chance > 0.2 ? Theme.Warning : Theme.Bad);
            }

            y++;
        }

        int left = c.Height - y - 1;
        if (data.Survivors.Length > 1 && data.Survivors[0] > 0 && left >= 3)
        {
            Heading("Where runs end");
            // The splits that lose the most runs, in the order they are played.
            int total = data.Survivors[0];
            var worst = Losses(run, data).OrderByDescending(p => p.lost).Take(left).Where(p => p.lost > 0).OrderBy(p => p.index).ToList();
            int max = worst.Count == 0 ? 1 : worst.Max(p => p.lost), nameWidth = Math.Min(18, width / 2), barWidth = width - nameWidth - 6;
            foreach ((int index, int lost) in worst)
            {
                c.Text(x, y, TextWidth.Fit(run[index].Name.TrimStart('-'), nameWidth), index == state.CurrentSplitIndex ? Theme.Text : Theme.Muted);
                double length = (double)lost / max * barWidth;
                string[] parts = ["", "▏", "▎", "▍", "▌", "▋", "▊", "▉"];
                c.Text(x + nameWidth + 1, y, new string('█', (int)length) + parts[(int)(length * 8) % 8], index == state.CurrentSplitIndex ? Theme.Accent : Theme.Loss);
                c.Text(x, y, width, lost.ToString(), Align.Right, Theme.Muted);
                y++;
            }
        }
    }

    /// <summary>Lower is better, so the fastest is at the bottom. New records are golden.</summary>
    private static void Chart(Canvas c, List<double> values, List<(double, bool best)> marks)
    {
        const int limit = 60;
        int skip = Math.Max(0, values.Count - limit);
        double[] v = [.. values.Skip(skip)];
        // A few disastrous attempts shouldn't flatten everything else.
        double[] sorted = [.. v.Order()];
        double low = sorted[0], high = Math.Max(sorted[(int)((sorted.Length - 1) * 0.95)], low + 0.001);
        var sink = new RasterSink(c.Width, c.Height, 100, 100);
        PointF At(int i) => new(v.Length < 2 ? 50 : 2 + (96f * i / (v.Length - 1)), 92 - (float)(84 * Math.Clamp((v[i] - low) / (high - low), 0, 1)));
        PointF[] line = [.. Enumerable.Range(0, v.Length).Select(At)];
        sink.FillPolygon(new SolidBrush(Color.FromArgb(46, Theme.Accent.ToColor())), [new PointF(2, 100), .. line, new PointF(line[^1].X, 100)]);
        for (int i = 1; i < line.Length; i++)
        {
            sink.DrawLine(new Pen(Theme.Accent.ToColor()), line[i - 1], line[i]);
        }

        double best = double.MaxValue;
        for (int i = 0; i < line.Length; i++)
        {
            bool record = marks != null ? marks[i + skip].best : v[i] < best;
            best = Math.Min(best, v[i]);
            if (record)
            {
                sink.FillEllipse(new SolidBrush(Theme.Gold.ToColor()), new RectangleF(line[i].X - 1, line[i].Y - 4, 2, 8));
            }
        }

        sink.DrawTo(c, false);
    }
}
