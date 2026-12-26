using LiveSplit.Model;
using LiveSplit.Model.Comparisons;
using LiveSplit.UI;
using System;
using System.Collections.Generic;
using System.Linq;

namespace LiveSplit.Tui;

/// <summary>
/// The operations of the splits editor. They follow RunEditorDialog.cs, where they are part of the window: changing a
/// segment has consequences for the times, best segments and history of its neighbors.
/// </summary>
public sealed class RunEditing(LiveSplitState state)
{
    public IRun Run => state.Run;
    public TimingMethod Method { get; set; } = state.CurrentTimingMethod;
    public event Action Edited;

    public void MarkEdited(bool timesChanged = false)
    {
        Run.HasChanged = true;
        if (timesChanged)
        {
            Run.Metadata.RunID = null;
        }

        Edited?.Invoke();
    }

    // ---- Times ----

    public TimeSpan? SplitTime(int index) => Run[index].PersonalBestSplitTime[Method];
    public TimeSpan? BestSegment(int index) => Run[index].BestSegmentTime[Method];

    public TimeSpan? SegmentTime(int index)
    {
        TimeSpan previous = TimeSpan.Zero;
        for (int i = index - 1; i >= 0; i--)
        {
            if (SplitTime(i) is { } time)
            {
                previous = time;
                break;
            }
        }

        return SplitTime(index) - previous;
    }

    private static Time With(Time time, TimingMethod method, TimeSpan? value)
    {
        time[method] = value;
        return time;
    }

    public void SetSplitTime(int index, TimeSpan? value)
    {
        Run[index].PersonalBestSplitTime = With(Run[index].PersonalBestSplitTime, Method, value);
        Fixed();
    }

    /// <summary>Changes how long a segment took. Everything after it moves along.</summary>
    public void SetSegmentTime(int index, TimeSpan? value)
    {
        TimeSpan?[] segments = [.. Enumerable.Range(0, Run.Count).Select(SegmentTime)];
        segments[index] = value;
        TimeSpan previous = TimeSpan.Zero;
        for (int i = 0; i < Run.Count; i++)
        {
            Run[i].PersonalBestSplitTime = With(Run[i].PersonalBestSplitTime, Method, previous + segments[i]);
            previous += segments[i] ?? TimeSpan.Zero;
        }

        Fixed();
    }

    public void SetBestSegment(int index, TimeSpan? value)
    {
        Run[index].BestSegmentTime = With(Run[index].BestSegmentTime, Method, value);
        Fixed();
    }

    public void SetComparison(int index, string comparison, TimeSpan? value)
    {
        Run[index].Comparisons[comparison] = With(Run[index].Comparisons[comparison], Method, value);
        Fixed();
    }

    private void Fixed()
    {
        Run.FixSplits();
        MarkEdited(true);
    }

    // ---- Segments ----

    /// <param name="index">Where the new segment will be.</param>
    public void Insert(int index, string name = "")
    {
        var segment = new Segment(name);
        if (index < Run.Count)
        {
            Run.ImportBestSegment(index);
        }

        int last = Run.AttemptHistory.Select(x => x.Index).DefaultIfEmpty(0).Max();
        for (int i = Run.GetMinSegmentHistoryIndex(); i <= last; i++)
        {
            segment.SegmentHistory.Add(i, default);
        }

        Run.Insert(index, segment);
        Fixed();
    }

    public void Remove(int index)
    {
        if (Run.Count <= 1)
        {
            return;
        }

        MergeIntoNext(index, TimingMethod.RealTime);
        MergeIntoNext(index, TimingMethod.GameTime);
        Run.RemoveAt(index);
        Fixed();
    }

    private void MergeIntoNext(int index, TimingMethod method)
    {
        int next = index + 1;
        if (next >= Run.Count)
        {
            return;
        }

        int last = Run.AttemptHistory.Select(x => x.Index).DefaultIfEmpty(0).Max();
        for (int attempt = Run.GetMinSegmentHistoryIndex(); attempt <= last; attempt++)
        {
            // If the removed segment has no entry for an attempt, the time of the next one isn't a complete segment either.
            if (!Run[index].SegmentHistory.TryGetValue(attempt, out Time removed))
            {
                Run[next].SegmentHistory.Remove(attempt);
                continue;
            }

            if (removed[method] == null)
            {
                continue;
            }

            for (int i = next; i < Run.Count; i++)
            {
                if (Run[i].SegmentHistory.TryGetValue(attempt, out Time time) && time[method] != null)
                {
                    Run[i].SegmentHistory[attempt] = With(time, method, removed[method] + time[method]);
                    break;
                }
            }
        }

        TimeSpan? best = Run[index].BestSegmentTime[method] + Run[next].BestSegmentTime[method];
        foreach (Time time in Run[next].SegmentHistory.Values)
        {
            if (time[method] < best)
            {
                best = time[method];
            }
        }

        Run[next].BestSegmentTime = With(Run[next].BestSegmentTime, method, best);
    }

    /// <summary>Swaps a segment with the one after it.</summary>
    public void SwapWithNext(int index)
    {
        if (index < 0 || index + 1 >= Run.Count)
        {
            return;
        }

        ISegment first = Run[index], second = Run[index + 1];
        int last = Run.AttemptHistory.Select(x => x.Index).DefaultIfEmpty(0).Max();
        for (int attempt = Run.GetMinSegmentHistoryIndex(); attempt <= last; attempt++)
        {
            // Skipped splits put the time of two segments into one of them, which can't be told apart anymore.
            if (first.SegmentHistory.TryGetValue(attempt, out Time a) && second.SegmentHistory.TryGetValue(attempt, out Time b)
                && (a.RealTime.HasValue != b.RealTime.HasValue || a.GameTime.HasValue != b.GameTime.HasValue))
            {
                first.SegmentHistory.Remove(attempt);
                second.SegmentHistory.Remove(attempt);
            }
        }

        foreach (string comparison in first.Comparisons.Keys.ToList())
        {
            Time previous = index > 0 ? Run[index - 1].Comparisons[comparison] : new Time(TimeSpan.Zero, TimeSpan.Zero);
            Time firstTime = first.Comparisons[comparison] - previous;
            Time secondTime = second.Comparisons[comparison] - first.Comparisons[comparison];
            second.Comparisons[comparison] = previous + secondTime;
            first.Comparisons[comparison] = second.Comparisons[comparison] + firstTime;
        }

        Run.RemoveAt(index + 1);
        Run.Insert(index, second);
        Fixed();
    }

    // ---- Comparisons ----

    /// <summary>Returns what's wrong with a name for a comparison, or null if it can be used.</summary>
    public string CheckComparisonName(string name)
        => string.IsNullOrWhiteSpace(name) ? "A Comparison needs a name."
            : name.StartsWith("[Race]") ? "A Comparison name cannot start with [Race]."
            : Run.Comparisons.Contains(name) ? "A Comparison with this name already exists." : null;

    public void AddComparison(string name)
    {
        Run.CustomComparisons.Add(name);
        Run.FixSplits();
        MarkEdited();
    }

    public void RenameComparison(string from, string to)
    {
        if (state.CurrentComparison == from)
        {
            state.CurrentComparison = to;
        }

        Run.CustomComparisons[Run.CustomComparisons.IndexOf(from)] = to;
        foreach (ISegment segment in Run)
        {
            segment.Comparisons[to] = segment.Comparisons[from];
            segment.Comparisons.Remove(from);
        }

        state.CallComparisonRenamed(new RenameEventArgs { OldName = from, NewName = to });
        MarkEdited();
    }

    public void RemoveComparison(string name)
    {
        Run.CustomComparisons.Remove(name);
        if (state.CurrentComparison == name)
        {
            state.CurrentComparison = Model.Run.PersonalBestComparisonName;
        }

        state.CallComparisonRenamed(new RenameEventArgs { OldName = name, NewName = "Current Comparison" });
        foreach (ISegment segment in Run)
        {
            segment.Comparisons.Remove(name);
        }

        MarkEdited();
    }

    /// <summary>Adds the personal best of another run as a comparison, matching segments by name.</summary>
    public void ImportComparison(IRun other, string name)
    {
        Run.CustomComparisons.Add(name);
        int matched = -1;
        for (int i = 0; i < other.Count - 1; i++)
        {
            int index = Enumerable.Range(matched + 1, Run.Count - matched - 1)
                .FirstOrDefault(x => Run[x].Name.Trim().Equals(other[i].Name.Trim(), StringComparison.OrdinalIgnoreCase), -1);
            if (index >= 0)
            {
                Run[index].Comparisons[name] = other[i].PersonalBestSplitTime;
                matched = index;
            }
        }

        Run[^1].Comparisons[name] = other[^1].PersonalBestSplitTime;
        Run.FixSplits();
        MarkEdited();
    }

    // ---- History ----

    public void SetHistorySegment(int attempt, int index, TimeSpan? value)
    {
        SegmentHistory history = Run[index].SegmentHistory;
        if (value == null && !history.ContainsKey(attempt))
        {
            return;
        }

        history[attempt] = With(history.GetValueOrDefault(attempt), Method, value);
        MarkEdited();
    }

    public void SetHistorySplit(int attempt, int index, TimeSpan? value)
    {
        if (value != null)
        {
            TimeSpan previous = (index > 0 ? HistoryTimeCalculator.GetSplitTimesForAttempt(Run, attempt, Method)[index - 1] : null) ?? TimeSpan.Zero;
            value = value > previous ? value - previous : TimeSpan.Zero;
        }

        SetHistorySegment(attempt, index, value);
    }

    public void DeleteAttempt(int attempt)
    {
        AttemptDeletionHelper.DeleteAttempt(Run, attempt);
        Run.FixSplits();
        MarkEdited();
    }
}
