using LiveSplit.Model;
using LiveSplit.Model.Comparisons;
using LiveSplit.TimeFormatters;
using LiveSplit.Tui.Rendering;
using LiveSplit.Tui.Terminal;
using LiveSplit.UI;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Tessera;
using Style = Tessera.Style;

namespace LiveSplit.Tui.Native;

/// <summary>What the run is compared to, and which ones the arrow keys lead to. They can be clicked as well.</summary>
internal sealed class CurrentComparisonTile : TileBlock
{
    private readonly RegularTimeFormatter format = new();

    public override bool HasPicture(Scene scene, int width) => scene.State.Run.Comparisons.Count() > 1;

    protected override Face Describe(Scene scene, int width)
    {
        LiveSplitState state = scene.State;
        List<string> all = [.. state.Run.Comparisons];
        int at = all.IndexOf(state.CurrentComparison);
        TimeSpan? final = state.Run[^1].Comparisons[state.CurrentComparison][state.CurrentTimingMethod];
        return Plain(scene) with
        {
            Aside = new Remark(Color.Faint, $"{at + 1} of {all.Count}"),
            Note = final != null ? new Remark(Color.Muted, format.Format(final)) : default,
            Picture = (x, y, w) =>
            {
                Tessera.Ui ui = scene.Ui;
                int half = (w - 1) / 2;
                void Side(int step, Action change)
                {
                    int left = step < 0 ? x : x + w - half;
                    string name = CompositeComparisons.GetShortComparisonName(all[(at + step + all.Count) % all.Count]);
                    name = TextWidth.Fit(name, half - 2);
                    int text = step < 0 ? left + 2 : left + half - 2 - ui.TextWidth(name);
                    ui.Text(step < 0 ? left : left + half - 1, y, step < 0 ? "←" : "→", Color.Primary);
                    ui.Text(text, y, name, Color.Faint);
                    scene.OnClick(left, y, half, 1, change);
                }

                Side(-1, scene.Session.Model.SwitchComparisonPrevious);
                Side(1, scene.Session.Model.SwitchComparisonNext);
            }
        };
    }
}

/// <summary>Also how much of it was today, and on which days the game was played.</summary>
internal sealed class PlaytimeTile : TileBlock
{
    /// <summary>A longer break than this begins a new session.</summary>
    private static readonly TimeSpan pause = TimeSpan.FromHours(3);
    private object historyFor;
    private TimeSpan session;
    private DateTime? last;
    private double[] days = [];

    private void Read(LiveSplitState state, int count)
    {
        object now = (state.Run, state.Run.AttemptHistory.Count, count, DateTime.Today);
        if (now.Equals(historyFor))
        {
            return;
        }

        historyFor = now;
        List<(DateTime start, DateTime end)> attempts = [.. state.Run.AttemptHistory.Where(a => a.Started != null && a.Ended != null)
            .Select(a => (a.Started.Value.Time.ToLocalTime(), a.Ended.Value.Time.ToLocalTime())).Where(a => a.Item2 >= a.Item1).OrderBy(a => a.Item1)];
        last = attempts.Count > 0 ? attempts[^1].end : null;
        session = TimeSpan.Zero;
        DateTime next = DateTime.Now;
        foreach ((DateTime start, DateTime end) in attempts.AsEnumerable().Reverse().TakeWhile(a => { bool same = next - a.end < pause; next = a.start; return same; }))
        {
            session += end - start;
        }

        // The last day is on the right, even if it's long ago. An empty line would say nothing.
        days = new double[count];
        foreach ((DateTime start, DateTime end) in attempts)
        {
            int ago = (last.Value.Date - start.Date).Days;
            if (ago < count)
            {
                days[count - 1 - ago] += (end - start).TotalSeconds;
            }
        }
    }

    public override bool HasPicture(Scene scene, int width) => scene.State.Run.AttemptHistory.Any(a => a.Started != null && a.Ended != null);

    private static string Spoken(TimeSpan time) => time.TotalHours >= 1 ? $"{(int)time.TotalHours} h {time.Minutes} min" : time.TotalMinutes >= 1 ? $"{(int)time.TotalMinutes} min" : $"{(int)time.TotalSeconds} s";

    protected override Face Describe(Scene scene, int width)
    {
        LiveSplitState state = scene.State;
        Read(state, Math.Max(7, Math.Min(width, 60)));
        TimeSpan now = session + (state.CurrentPhase == TimerPhase.NotRunning ? TimeSpan.Zero : state.CurrentAttemptDuration);
        int ago = last is { } l ? (DateTime.Today - l.Date).Days : 0;
        string text = Spoken(now), before = ago switch { 0 => "last played today", 1 => "last played yesterday", _ => $"last played {ago} days ago" };
        Face face = Plain(scene);
        return face with
        {
            Name = new UI.SimpleLabel { Text = face.Name.Text, AlternateText = ["Playtime"] },
            Note = now.TotalSeconds >= 1 ? new Remark(Color.Muted, $"{text} in this session", $"{text} now", text)
                : last != null ? new Remark(Color.Faint, before, before["last played ".Length..]) : default,
            Picture = days.Max() > 0 ? (x, y, w) => scene.Skyline(x + w - days.Length, y, days.Length, days, i => i == days.Length - 1 ? Color.Primary : scene.Ui.Mix(Color.Muted, Color.Surface, 0.4f)) : null
        };
    }
}

/// <summary>The one number that isn't a time, so it gets to be large. It lights up when it changes.</summary>
internal sealed class CounterTile : TileBlock
{
    private const int Digits = 3;
    private object attempt;
    private int before;

    private int Count => Peek.Get<int>(Peek.Raw(Component.Component, "Counter"), "Count");

    public override bool HasPicture(Scene scene, int width) => true;

    protected override Face Describe(Scene scene, int width)
    {
        LiveSplitState state = scene.State;
        int count = Count, start = (int)(Peek.Raw(Settings, "InitialValue") ?? 0);
        object now = (state.Run, state.Run.AttemptCount);
        if (!now.Equals(attempt))
        {
            (attempt, before) = (now, count);
        }

        (UI.SimpleLabel name, _) = LabelsOf(Component.Component);
        int change = count - before;
        Color color = scene.Chosen(Settings, "OverrideTextColor", "CounterValueColor", Color.Surface) ?? Color.Text;
        return new Face(name, count.ToString(), scene.Ui.Mix(color, Color.Primary, scene.Ui.Flash(Id, count, 0.8f)))
        {
            Verbatim = true,
            NameColor = scene.Chosen(Settings, "OverrideTextColor", "CounterTextColor", Color.Surface) ?? Color.Muted,
            // Nothing new if it began at the same number.
            Note = change != 0 && state.CurrentPhase != TimerPhase.NotRunning && before != start
                ? new Remark(Color.Faint, $"{(change > 0 ? "+" : TimeFormatConstants.MINUS)}{Math.Abs(change)} in this run", $"{(change > 0 ? "+" : TimeFormatConstants.MINUS)}{Math.Abs(change)}") : default
        };
    }

    public override void Draw(Scene scene, int width, int height)
    {
        Tessera.Ui ui = scene.Ui;
        int inner = width - (Padding * 2);
        string text = Count.ToString();
        int digits = ui.BigWidth(Digits, text);
        if (height < Digits + 2 || inner - digits - 1 < ui.TextWidth(LabelsOf(Component.Component).name.Text))
        {
            base.Draw(scene, width, height);
            return;
        }

        ui.Card(0, 0, width, height, Surface(scene));
        Face face = Describe(scene, inner);
        float flash = ui.Flash(Id, Count, 0.8f);
        if (flash > 0)
        {
            ui.Tint(0, 1, width, height - 2, Color.Primary, flash * 0.15f);
        }

        int space = inner - digits - 1;
        ui.Text(Padding, 1, LayoutView.TextOf(face.Name, space), face.NameColor, w: space);
        ui.Text(Padding, 2, face.Note.Fitting(ui, space), face.Note.Color, w: space);
        ui.Big(Padding + inner - digits, 1, Digits, text, face.ValueColor, ui.Mix(face.ValueColor, Color.Surface, 0.25f));
    }
}

/// <summary>One or two texts of the user. What doesn't fit goes on in the next line.</summary>
internal sealed class TextTile : TileBlock
{
    private int changes;
    private string shown;

    private (string text, string name) Texts()
    {
        (UI.SimpleLabel name, UI.SimpleLabel value) = LabelsOf(Component.Component);
        string a = name.Text ?? "", b = value.Text ?? "";
        return a.Length > 0 && b.Length > 0 ? (b, a) : (a + b, "");
    }

    public override bool HasPicture(Scene scene, int width)
    {
        (string text, string name) = Texts();
        int lines = TextWidth.Wrap(text, Math.Max(4, width)).Count;
        return lines + (name.Length > 0 ? 1 : 0) > 2;
    }

    protected override Face Describe(Scene scene, int width) => Plain(scene) with { Verbatim = true };

    public override void Draw(Scene scene, int width, int height)
    {
        Tessera.Ui ui = scene.Ui;
        (string text, string name) = Texts();
        Face face = Describe(scene, width - (Padding * 2));
        if (shown != text)
        {
            (shown, changes) = (text, changes + 1);
        }

        // A variable of the auto splitter can change at any time.
        float flash = ui.Flash(Id, changes, 0.8f);
        if (name.Length > 0 && height < 4)
        {
            base.Draw(scene, width, height);
            return;
        }

        bool tall = height >= 4, first = (LabelsOf(Component.Component).name.Text ?? "").Length > 0;
        ui.Card(0, 0, width, height, Surface(scene), tall ? Shape.Soft : Shape.Sharp);
        int inner = Math.Max(1, width - (Padding * 2)), y = tall ? 1 : 0, end = tall ? height - 1 : height;
        Color color = name.Length == 0 && first ? scene.Chosen(Settings, "OverrideTextColor", "TextColor", Color.Surface) ?? Color.Text : face.ValueColor;
        if (name.Length > 0)
        {
            ui.Text(Padding, y++, name, face.NameColor, w: inner);
        }

        List<string> lines = TextWidth.Wrap(text, inner);
        for (int i = 0; i < lines.Count && y < end; i++, y++)
        {
            bool last = y == end - 1;
            ui.Text(Padding, y, last ? string.Join(' ', lines.Skip(i)) : lines[i], ui.Mix(color, Color.Primary, changes > 1 ? flash : 0), name.Length > 0 ? Style.Bold : 0, inner);
        }
    }
}

/// <summary>The world record, who holds it, and how far away it is. All of it comes from what the component has loaded anyway.</summary>
internal sealed class WorldRecordTile : TileBlock
{
    private readonly ShortTimeFormatter format = new();
    private object holdersFor;
    private string holders = "";

    private object Record => Peek.Raw(Component.Component, "WorldRecord");

    public override bool HasPicture(Scene scene, int width) => Record != null && scene.State.Run[^1].PersonalBestSplitTime[scene.State.CurrentTimingMethod] != null;

    private TimeSpan? Time() => Scene.Ask(Component.Component, "GetWorldRecordTime", Scene.Ask(Component.Component, "GetTimingMethodOverride")) as TimeSpan?;

    private static string Holders(object ties)
        => string.Join(", ", ((IEnumerable)ties)?.Cast<object>().Select(r => string.Join(" & ", (Peek.Raw(r, "Players") as IEnumerable ?? Array.Empty<object>()).Cast<object>().Select(p => Peek.Raw(p, "Name")))) ?? []);

    protected override Face Describe(Scene scene, int width)
    {
        LiveSplitState state = scene.State;
        object record = Record;
        var name = new UI.SimpleLabel { Text = Component.Component.ComponentName, AlternateText = ["WR"] };
        Face plain = Plain(scene);
        bool loading = Peek.Get<bool>(Component.Component, "IsLoading");
        if (record == null)
        {
            return new Face(name, loading ? "Loading…" : TimeFormatConstants.DASH, Color.Muted) { NameColor = plain.NameColor, Note = loading ? default : new Remark(Color.Faint, "not found") };
        }

        object ties = Peek.Raw(Component.Component, "AllTies");
        if (holdersFor != record)
        {
            // The component has asked for the names already, so they are there.
            (holdersFor, holders) = (record, Holders(ties));
        }

        TimeSpan? time = Time();
        TimingMethod method = Peek.Get<string>(Settings, "TimingMethod") switch
        {
            "Real Time" => TimingMethod.RealTime,
            "Game Time" or "Real Time Without Loads" => TimingMethod.GameTime,
            // It was loaded before the record was.
            _ => state.Run.Metadata.Game?.Ruleset.DefaultTimingMethod == SpeedrunComSharp.TimingMethod.RealTime ? TimingMethod.RealTime : state.Run.Metadata.Game != null ? TimingMethod.GameTime : state.CurrentTimingMethod
        };
        var pb = Scene.Ask(Component.Component, "GetPBTime", method) as TimeSpan?;
        bool mine = Scene.Ask(Component.Component, "IsPBTimeLower", pb, time) is true;
        int count = (ties as ICollection)?.Count ?? 1;
        TimeSpan? shown = mine ? pb : time, gap = pb - time;
        string value = (Peek.Raw(Component.Component, mine ? "PBTimeFormatter" : "WRTimeFormatter") as ITimeFormatter)?.Format(shown) ?? "";
        string slower = gap > TimeSpan.Zero ? format.Format(TimeSpan.FromSeconds(Math.Round(gap.Value.TotalSeconds, 1)))[..^1] : "";
        return new Face(name, value, mine ? scene.Gold(Color.Surface) : plain.ValueColor)
        {
            NameColor = plain.NameColor,
            Note = mine ? new Remark(scene.Gold(Color.Surface), "★ yours") : count > 1 ? new Remark(Color.Muted, $"by {holders}", $"{count}-way tie") : new Remark(Color.Muted, $"by {holders}", holders),
            Aside = slower.Length > 0 ? new Remark(Color.Faint, $"PB is {slower} slower", $"PB +{slower}") : default,
            Picture = pb == null || time == null ? null : (x, y, w) =>
            {
                float near = mine ? 1 : (float)Math.Clamp(time.Value / pb.Value, 0, 1);
                scene.ThinGauge(x, y, w - 6, scene.Follow(Id, near, 0.4f), Color.Primary, mine ? scene.Gold(Color.Surface) : Color.Tertiary, Color.SurfaceHighest);
                scene.Ui.Text(x, y, $"{Math.Floor(near * 100):0} %", Color.Faint, Style.Right, w);
            }
        };
    }
}

/// <summary>It has nothing to show on Windows, but whether runs arrive at therun.gg is good to know before one begins.</summary>
internal sealed class TheRunTile : TileBlock
{
    private long checkedAt = -10000;
    private bool hasKey;

    public override int Keep => 25;
    public override void Update(Scene scene, int width) => HiddenBlock.Work(Component, scene, width);

    protected override Face Describe(Scene scene, int width)
    {
        if (Environment.TickCount64 - checkedAt > 5000)
        {
            // It is read from a file every time.
            checkedAt = Environment.TickCount64;
            hasKey = Peek.Get<string>(Settings, "UploadKey")?.Length == 36;
        }

        IRun run = scene.State.Run;
        bool live = Peek.Get<bool>(Settings, "IsLiveTrackingEnabled"), upload = Peek.Get<bool>(Settings, "IsStatsUploadingEnabled"), named = run.GameName.Length > 0 && run.CategoryName.Length > 0;
        // The time of the last upload is part of the name.
        string synced = Component.Component.ComponentName, note = synced.Contains('(') ? synced[(synced.IndexOf('(') + 1)..].TrimEnd(')') : "";
        (string text, Color color) = !hasKey ? (width < 24 ? "No key" : "No upload key", Color.Warning) : !named ? ("Needs a game and category", Color.Warning)
            : live && upload ? ("Live, with uploads", Color.Text) : live ? ("Live only", Color.Text) : upload ? ("Uploads only", Color.Text) : ("Off", Color.Muted);
        return new Face(new UI.SimpleLabel { Text = "therun.gg" }, text, scene.Ui.Legible(color, Color.Surface)) { Verbatim = true, Note = new Remark(Color.Faint, note) };
    }
}

/// <summary>A red or green line says little if you don't know what it means. A click does the same as the key.</summary>
internal sealed class HotkeyTile : TileBlock
{
    public override int Keep => 35;

    protected override Face Describe(Scene scene, int width)
    {
        bool on = scene.Session.Profile.GlobalHotkeysEnabled, blocked = on && scene.Session.HotkeyProblem != null;
        System.Drawing.Color own = Peek.Get<System.Drawing.Color>(Settings, on ? "HotkeysOnColor" : "HotkeysOffColor");
        bool usual = own.ToArgb() == (on ? System.Drawing.Color.FromArgb(41, 204, 84) : System.Drawing.Color.FromArgb(204, 55, 41)).ToArgb();
        Color color = blocked ? scene.Ui.Legible(Color.Warning, Color.Surface) : usual ? (on ? scene.Ui.Legible(Color.Good, Color.Surface) : Color.Muted) : scene.Ui.Legible(Color.Rgb(own.R, own.G, own.B), Color.Surface);
        return new Face(new UI.SimpleLabel { Text = "Global hotkeys", AlternateText = ["Hotkeys"] }, blocked ? "● Blocked" : on ? "● On" : "○ Off", color) { Note = new Remark(Color.Faint, on ? "G turns them off" : "G turns them on", "G") };
    }

    public override void Draw(Scene scene, int width, int height)
    {
        base.Draw(scene, width, height);
        scene.OnClick(0, 0, width, height, scene.Session.ToggleGlobalHotkeys);
    }
}
