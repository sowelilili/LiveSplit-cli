using LiveSplit.Model;
using LiveSplit.TimeFormatters;
using LiveSplit.Tui.Rendering;
using LiveSplit.Tui.Terminal;
using LiveSplit.Tui.Ui;
using LiveSplit.UI.Components;
using LiveSplit.Web.Share;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace LiveSplit.Tui.Screens;

public sealed class RunEditor : Window
{
    private static readonly string[] Tabs = ["Segments", "History", "Run", "Auto Splitter"];
    private readonly Session session;
    private readonly RunEditing edit;
    private readonly ITimeFormatter format = new ShortTimeFormatterMilliseconds();
    private readonly bool canRestructure;
    private readonly FormWindow runForm, splitterForm;
    private int tab, row, column = 1, attemptCursor;
    private ListScroll rows, attempts;
    private LineEditor editor;
    private bool completedOnly, attemptsFocused = true;
    public bool Accepted { get; private set; }

    private IRun Run => session.State.Run;

    public RunEditor(App app, Session session)
    {
        App = app;
        this.session = session;
        Title = "Splits Editor";
        Placement = Placement.Full;
        Dims = false;
        edit = new RunEditing(session.State);
        edit.Edited += () =>
        {
            session.RegenerateComparisons();
            session.State.CallRunManuallyModified();
        };
        canRestructure = session.State.CurrentPhase == TimerPhase.NotRunning;
        runForm = new FormWindow("", RunFields) { App = app };
        splitterForm = new FormWindow("", SplitterFields) { App = app };
    }

    /// <summary>Everything is edited in place, so cancelling means going back to a copy.</summary>
    public static void Open(App app, Session session)
    {
        LiveSplitState state = session.State;
        var backup = (IRun)state.Run.Clone();
        AutoSplitter splitter = state.Run.AutoSplitter;
        string comparison = state.CurrentComparison;
        List<string> active = [.. state.Settings.ActiveAutoSplitters];
        bool changed = state.Run.HasChanged;

        RunEditor editor = app.ShowModal(new RunEditor(app, session));
        if (!editor.Accepted)
        {
            state.Settings.ActiveAutoSplitters = active;
            bool wasActive = splitter?.IsActivated == true;
            backup.AutoSplitter = splitter;
            session.SetRun(backup);
            state.Run.HasChanged = changed;
            session.SwitchComparison(comparison);
            if (wasActive && splitter?.IsActivated == false)
            {
                splitter.ActivateFromLocal(state);
            }

            state.CallRunManuallyModified();
        }
        else if (state.Run.HasChanged)
        {
            session.LeaveTimerOnlyMode();
        }

        session.ActivateAutoSplitter();
    }

    public override Size Measure(Size available) => available;

    public override string Hint => editor != null ? "Enter accepts · Esc cancels" : tab switch
    {
        0 => "F10 all commands · Ctrl+N add · Ctrl+D remove · Alt+↑↓ move · Ctrl+T timing · Ctrl+S OK · Esc cancel",
        1 => "Ctrl+D delete attempt · Ctrl+F completed only · ←→ switch list · Ctrl+S OK · Esc cancel",
        _ => "Tab page · Ctrl+S OK · Esc cancel"
    };

    // ---- Drawing ----

    public override void Draw(Canvas c)
    {
        int x = 1;
        for (int i = 0; i < Tabs.Length; i++)
        {
            x += c.Text(x, 0, $" {Tabs[i]} ", i == tab ? Theme.Panel : Theme.Muted, i == tab ? Theme.Accent : Theme.Panel, i == tab ? Style.Bold : 0) + 1;
        }

        c.Text(0, 0, c.Width - 1, TextWidth.Fit(Run.GetExtendedName(), Math.Max(0, c.Width - x - 14)) + (edit.Method == TimingMethod.RealTime ? "  Real Time" : "  Game Time"), Align.Right, Theme.Muted);
        Canvas body = c.View(0, 2, c.Width, c.Height - 2);
        switch (tab)
        {
            case 0:
                DrawSegments(body);
                break;
            case 1:
                DrawHistory(body);
                break;
            default:
                FormWindow form = tab == 2 ? runForm : splitterForm;
                form.Bounds = body.Bounds;
                form.Draw(body);
                break;
        }
    }

    private List<(string name, Func<int, TimeSpan?> get, Action<int, TimeSpan?> set)> TimeColumns()
    {
        var columns = new List<(string, Func<int, TimeSpan?>, Action<int, TimeSpan?>)>
        {
            ("Split Time", edit.SplitTime, edit.SetSplitTime),
            ("Segment Time", edit.SegmentTime, edit.SetSegmentTime),
            ("Best Segment", edit.BestSegment, edit.SetBestSegment)
        };
        foreach (string comparison in Run.CustomComparisons.Where(x => x != Model.Run.PersonalBestComparisonName))
        {
            columns.Add((comparison, i => Run[i].Comparisons[comparison][edit.Method], (i, v) => edit.SetComparison(i, comparison, v)));
        }

        return columns;
    }

    // Column 0 is the icon, 1 the name, and the times follow.
    private void DrawSegments(Canvas c)
    {
        var times = TimeColumns();
        const int iconWidth = 5, timeWidth = 14;
        int fitting = Math.Max(1, Math.Min(times.Count, (c.Width - iconWidth - 24) / timeWidth));
        int first = Math.Clamp(column - 2 - fitting + 1, 0, Math.Max(0, times.Count - fitting));
        int nameWidth = Math.Min(60, c.Width - iconWidth - (fitting * timeWidth) - 6);
        int TimeX(int i) => 5 + iconWidth + nameWidth + ((i - first) * timeWidth);

        c.Text(1, 0, "#", Theme.Faint);
        c.Text(5, 0, "Icon", Theme.Muted);
        c.Text(5 + iconWidth, 0, "Segment Name", Theme.Muted);
        for (int i = first; i < first + fitting; i++)
        {
            c.Text(TimeX(i), 0, timeWidth - 1, times[i].name, Align.Right, Theme.Muted);
        }

        c.HLine(0, 1, c.Width - 1, Theme.Border);
        int visible = c.Height - 3;
        row = Math.Clamp(row, 0, Run.Count - 1);
        column = Math.Clamp(column, 0, times.Count + 1);
        rows.Follow(row, visible, Run.Count);
        for (int j = 0; j < visible && j + rows.Offset < Run.Count; j++)
        {
            int index = j + rows.Offset, y = j + 2;
            ISegment segment = Run[index];
            bool on = index == row;
            if (on)
            {
                c.Fill(0, y, c.Width - 1, 1, Theme.PanelAlt);
            }

            c.Text(1, y, (index + 1).ToString(), Theme.Faint);
            void Cell(int cell, int x, int width, string text, Align align, Rgb color)
            {
                bool selected = on && cell == column;
                if (selected)
                {
                    c.Fill(x - 1, y, width + 1, 1, Theme.Selection);
                }

                if (selected && editor != null)
                {
                    editor.Draw(c, x, y, width);
                }
                else
                {
                    c.Text(x, y, width, text, align, selected ? Theme.Text : color, null, selected ? Style.Bold : 0);
                }
            }

            Cell(0, 5, iconWidth - 1, segment.Icon == null ? "—" : "", Align.Left, Theme.Faint);
            if (segment.Icon != null)
            {
                ImageView.Draw(c, segment.Icon, 5, y, 2, 1);
            }

            Cell(1, 5 + iconWidth, nameWidth - 1, segment.Name.Length > 0 ? segment.Name : "(unnamed)", Align.Left, segment.Name.Length > 0 ? Theme.Text : Theme.Faint);
            for (int i = first; i < first + fitting; i++)
            {
                Cell(i + 2, TimeX(i), timeWidth - 1, times[i].get(index) is { } t ? format.Format(t) : "", Align.Right, times[i].name == "Best Segment" ? Theme.Gold : new Rgb(190, 196, 212));
            }
        }

        ListScroll.DrawBar(c, c.Width - 1, 2, visible, rows.Offset, visible, Run.Count);
        if (!canRestructure)
        {
            c.Text(1, c.Height - 1, "Segments can't be added, removed or moved while the timer is running.", Theme.Warning);
        }
        else if (times.Count > fitting)
        {
            c.Text(1, c.Height - 1, $"Columns {first + 1}–{first + fitting} of {times.Count}", Theme.Faint);
        }
    }

    private List<Attempt> Attempts() => [.. RunHistoryService.GetFilteredAttempts(Run, new RunHistoryFilter(completedOnly, Method: edit.Method))];

    private void DrawHistory(Canvas c)
    {
        List<Attempt> list = Attempts();
        if (list.Count == 0)
        {
            c.Text(2, 1, completedOnly ? "No attempt was finished yet." : "There is no history yet.", Theme.Muted);
            return;
        }

        int left = Math.Min(44, c.Width / 2), visible = c.Height - 3;
        attemptCursor = Math.Clamp(attemptCursor, 0, list.Count - 1);
        attempts.Follow(attemptCursor, visible, list.Count);
        c.Text(2, 0, completedOnly ? $"Finished ({list.Count})" : $"Attempts ({list.Count})", attemptsFocused ? Theme.Accent : Theme.Muted, null, Style.Bold);
        c.HLine(0, 1, left - 1, Theme.Border);
        for (int j = 0; j < visible && j + attempts.Offset < list.Count; j++)
        {
            Attempt a = list[j + attempts.Offset];
            bool on = j + attempts.Offset == attemptCursor;
            if (on)
            {
                c.Fill(0, j + 2, left - 2, 1, attemptsFocused ? Theme.Selection : Theme.PanelAlt);
            }

            c.Text(2, j + 2, $"#{a.Index}", on ? Theme.Text : Theme.Muted);
            c.Text(10, j + 2, a.Started?.Time.ToLocalTime().ToString("yyyy-MM-dd HH:mm") ?? "", Theme.Muted);
            c.Text(0, j + 2, left - 3, a.Time[edit.Method] is { } t ? format.Format(t) : "reset", Align.Right, a.Time[edit.Method] != null ? Theme.Good : Theme.Faint);
        }

        ListScroll.DrawBar(c, left - 1, 2, visible, attempts.Offset, visible, list.Count);

        int attempt = list[attemptCursor].Index, x = left + 1, width = c.Width - left - 2;
        IList<TimeSpan?> splits = HistoryTimeCalculator.GetSplitTimesForAttempt(Run, attempt, edit.Method);
        IList<TimeSpan?> segments = HistoryTimeCalculator.GetSegmentTimesForAttempt(Run, attempt, edit.Method);
        IList<TimeSpan?> diffs = HistoryTimeCalculator.GetSegmentBestDiffsForAttempt(Run, attempt, edit.Method);
        string[] names = ["Split Time", "Segment Time", "± Best"];
        const int cell = 13;
        int nameWidth = width - (cell * 3);
        c.Text(x, 0, $"Attempt #{attempt}", !attemptsFocused ? Theme.Accent : Theme.Muted, null, Style.Bold);
        for (int i = 0; i < 3; i++)
        {
            c.Text(x + nameWidth + (i * cell), 0, cell - 1, names[i], Align.Right, Theme.Muted);
        }

        c.HLine(x, 1, width, Theme.Border);
        row = Math.Clamp(row, 0, Run.Count - 1);
        rows.Follow(row, visible, Run.Count);
        for (int j = 0; j < visible && j + rows.Offset < Run.Count; j++)
        {
            int index = j + rows.Offset, y = j + 2;
            bool on = index == row && !attemptsFocused;
            c.Text(x, y, TextWidth.Fit(Run[index].Name, nameWidth - 1), on ? Theme.Text : new Rgb(190, 196, 212), null, on ? Style.Bold : 0);
            for (int i = 0; i < 3; i++)
            {
                TimeSpan? value = (i == 0 ? splits : i == 1 ? segments : diffs)[index];
                bool selected = on && historyColumn == i;
                int cx = x + nameWidth + (i * cell);
                if (selected)
                {
                    c.Fill(cx, y, cell, 1, Theme.Selection);
                }

                if (selected && editor != null)
                {
                    editor.Draw(c, cx + 1, y, cell - 1);
                }
                else
                {
                    Rgb color = i < 2 ? Theme.Text : value <= TimeSpan.Zero ? Theme.Gold : Theme.Muted;
                    c.Text(cx, y, cell - 1, value == null ? "—" : i == 2 ? new DeltaTimeFormatter().Format(value) : format.Format(value), Align.Right, value == null ? Theme.Faint : color);
                }
            }
        }
    }

    private int historyColumn;

    // ---- Input ----

    private void Finish(bool accept)
    {
        Accepted = accept;
        Close();
    }

    private void Cancel()
    {
        if (!edited || App.Confirm("Do you want to discard your changes to the splits?", "Splits Editor"))
        {
            Finish(false);
        }
    }

    private bool edited;

    public override void OnPaste(string text)
    {
        if (tab >= 2)
        {
            (tab == 2 ? runForm : splitterForm).OnPaste(text);
            return;
        }

        // A list of names becomes a list of segments.
        string[] lines = [.. text.Split('\n').Select(x => x.Trim()).Where(x => x.Length > 0)];
        if (tab == 0 && editor == null && lines.Length > 1 && canRestructure)
        {
            bool replace = Run.Count == 1 && Run[0].Name.Length == 0;
            foreach (string line in lines)
            {
                edit.Insert(++row, line);
            }

            if (replace)
            {
                edit.Remove(0);
                row--;
            }

            edited = true;
            return;
        }

        if (editor == null && tab == 0)
        {
            Begin();
        }

        editor?.Insert(text.Trim());
    }

    private void Begin()
    {
        if (tab == 0 && column == 0)
        {
            ChooseIcon();
        }
        else if (tab == 0)
        {
            editor = new LineEditor(column == 1 ? Run[row].Name : TimeColumns()[column - 2].get(row) is { } t ? format.Format(t) : "");
        }
        else if (historyColumn < 2)
        {
            int attempt = Attempts()[attemptCursor].Index;
            TimeSpan? value = (historyColumn == 0 ? HistoryTimeCalculator.GetSplitTimesForAttempt(Run, attempt, edit.Method) : HistoryTimeCalculator.GetSegmentTimesForAttempt(Run, attempt, edit.Method))[row];
            editor = new LineEditor(value == null ? "" : format.Format(value));
        }
    }

    private void Commit(string text)
    {
        text = text.Trim();
        if (tab == 0 && column == 1)
        {
            if (Run[row].Name != text)
            {
                Run[row].Name = text;
                edit.MarkEdited();
                edited = true;
            }

            return;
        }

        TimeSpan? value = null;
        if (text.Length > 0)
        {
            try
            {
                value = TimeSpanParser.Parse(text);
            }
            catch (Exception ex) when (ex is FormatException or OverflowException or ArgumentException)
            {
                App.Toast($"“{text}” is not a time. Use something like 1:23.45.", Theme.Bad);
                return;
            }
        }

        edited = true;
        if (tab == 0)
        {
            TimeColumns()[column - 2].set(row, value);
        }
        else
        {
            int attempt = Attempts()[attemptCursor].Index;
            if (historyColumn == 0)
            {
                edit.SetHistorySplit(attempt, row, value);
            }
            else
            {
                edit.SetHistorySegment(attempt, row, value);
            }
        }
    }

    private void Restructure(Action action)
    {
        if (canRestructure)
        {
            edited = true;
            action();
        }
        else
        {
            App.Toast("Reset the timer first.", Theme.Warning);
        }
    }

    public override void OnKey(KeyInput key)
    {
        if (editor != null)
        {
            switch (key.Code)
            {
                case Keys.Enter or Keys.Tab or Keys.Up or Keys.Down:
                    string text = editor.Text;
                    editor = null;
                    Commit(text);
                    if (key.Code == Keys.Tab)
                    {
                        Sideways(key.Shift ? -1 : 1);
                    }
                    else
                    {
                        row = Math.Clamp(row + (key.Code == Keys.Up ? -1 : 1), 0, Run.Count - 1);
                    }

                    break;
                case Keys.Escape:
                    editor = null;
                    break;
                default:
                    editor.OnKey(key);
                    break;
            }

            return;
        }

        if (key.Key == (Keys.S | Keys.Control))
        {
            Finish(true);
            return;
        }

        FormWindow form = tab == 2 ? runForm : tab == 3 ? splitterForm : null;
        if (form != null && (form.Hint.StartsWith("Enter") || key.Code is not (Keys.Tab or Keys.Escape)))
        {
            form.OnKey(key);
            return;
        }

        switch (key.Key)
        {
            case Keys.Escape: Cancel(); return;
            case Keys.Tab: SwitchTab(1); return;
            case Keys.Tab | Keys.Shift: SwitchTab(-1); return;
            case Keys.T | Keys.Control: edit.Method = edit.Method == TimingMethod.RealTime ? TimingMethod.GameTime : TimingMethod.RealTime; return;
        }

        if (tab == 0)
        {
            SegmentKey(key);
        }
        else
        {
            HistoryKey(key);
        }
    }

    private void SwitchTab(int by)
    {
        tab = (tab + by + Tabs.Length) % Tabs.Length;
        (tab == 2 ? runForm : splitterForm).Rebuild();
    }

    private void Sideways(int by)
    {
        if (tab == 0)
        {
            column = Math.Clamp(column + by, 0, TimeColumns().Count + 1);
        }
        else
        {
            historyColumn += by;
            attemptsFocused = historyColumn < 0;
            historyColumn = Math.Clamp(historyColumn, 0, 2);
        }
    }

    private void SegmentKey(KeyInput key)
    {
        int page = Math.Max(1, Bounds.Height - 6);
        switch (key.Key)
        {
            case Keys.Up: row--; break;
            case Keys.Down: row++; break;
            case Keys.PageUp: row -= page; break;
            case Keys.PageDown: row += page; break;
            case Keys.Home: row = 0; break;
            case Keys.End: row = Run.Count - 1; break;
            case Keys.Left: Sideways(-1); break;
            case Keys.Right: Sideways(1); break;
            case Keys.Enter or Keys.F2: Begin(); break;
            case Keys.Delete or Keys.Back when column == 0: SetIcon(null); break;
            case Keys.Delete or Keys.Back when column > 1: Commit(""); break;
            case Keys.N | Keys.Control: Restructure(() => { edit.Insert(row + 1); row++; column = 1; }); break;
            case Keys.Insert: Restructure(() => { edit.Insert(row); column = 1; }); break;
            case Keys.D | Keys.Control: Restructure(() => edit.Remove(row)); break;
            case Keys.Up | Keys.Alt when row > 0: Restructure(() => edit.SwapWithNext(--row)); break;
            case Keys.Down | Keys.Alt when row < Run.Count - 1: Restructure(() => edit.SwapWithNext(row++)); break;
            case Keys.F10 or Keys.Apps: OpenMenu(new Point(8, 4)); break;
            default:
                if (key.IsText && column > 0)
                {
                    Begin();
                    editor.OnKey(key);
                }

                break;
        }

        row = Math.Clamp(row, 0, Run.Count - 1);
    }

    private void HistoryKey(KeyInput key)
    {
        List<Attempt> list = Attempts();
        int page = Math.Max(1, Bounds.Height - 6);
        int by = key.Key switch { Keys.Up => -1, Keys.Down => 1, Keys.PageUp => -page, Keys.PageDown => page, Keys.Home => -100000, Keys.End => 100000, _ => 0 };
        if (by != 0)
        {
            if (attemptsFocused)
            {
                attemptCursor = Math.Clamp(attemptCursor + by, 0, Math.Max(0, list.Count - 1));
            }
            else
            {
                row = Math.Clamp(row + by, 0, Run.Count - 1);
            }

            return;
        }

        switch (key.Key)
        {
            case Keys.Right when attemptsFocused && list.Count > 0:
                attemptsFocused = false;
                historyColumn = 0;
                break;
            case Keys.Left or Keys.Right when !attemptsFocused: Sideways(key.Code == Keys.Left ? -1 : 1); break;
            case Keys.F | Keys.Control: completedOnly = !completedOnly; break;
            case Keys.D | Keys.Control when list.Count > 0: DeleteAttempt(list[attemptCursor].Index); break;
            case Keys.Delete or Keys.Back when !attemptsFocused && historyColumn < 2: Commit(""); break;
            case Keys.Enter or Keys.F2 when !attemptsFocused && list.Count > 0: Begin(); break;
            default:
                if (key.IsText && !attemptsFocused && historyColumn < 2 && list.Count > 0)
                {
                    Begin();
                    editor.OnKey(key);
                }

                break;
        }
    }

    private void DeleteAttempt(int attempt)
    {
        if (App.Confirm($"Are you sure you want to delete attempt #{attempt}?", "Confirm Deletion"))
        {
            edit.DeleteAttempt(attempt);
            edited = true;
        }
    }

    public override void OnMouse(MouseInput m)
    {
        if (editor != null)
        {
            return;
        }

        if (m.Action == MouseAction.Down && m.Y == 0)
        {
            int x = 1;
            for (int i = 0; i < Tabs.Length; i++)
            {
                if (m.X >= x && m.X < x + Tabs[i].Length + 2)
                {
                    SwitchTab(i - tab);
                    return;
                }

                x += Tabs[i].Length + 3;
            }
        }
        else if (tab >= 2)
        {
            (tab == 2 ? runForm : splitterForm).OnMouse(m with { Y = m.Y - 2 });
        }
        else if (m.Action is MouseAction.WheelUp or MouseAction.WheelDown)
        {
            OnKey(new KeyInput(m.Action == MouseAction.WheelUp ? Keys.Up : Keys.Down));
        }
        else if (m.Action == MouseAction.Down && m.Y >= 4)
        {
            if (tab == 0)
            {
                int clicked = m.Y - 4 + rows.Offset;
                if (clicked < Run.Count)
                {
                    bool again = clicked == row && m.Button == MouseButtons.Left;
                    row = clicked;
                    if (m.Button == MouseButtons.Right)
                    {
                        OpenMenu(new Point(m.X, m.Y));
                    }
                    else if (again)
                    {
                        Begin();
                    }
                }
            }
            else if (m.X < Math.Min(44, Bounds.Width / 2))
            {
                attemptsFocused = true;
                attemptCursor = Math.Min(m.Y - 4 + attempts.Offset, Math.Max(0, Attempts().Count - 1));
            }
            else
            {
                attemptsFocused = false;
                row = Math.Min(m.Y - 4 + rows.Offset, Run.Count - 1);
            }
        }
    }

    // ---- Commands ----

    private void OpenMenu(Point at)
    {
        string comparison = column >= 5 ? TimeColumns()[column - 2].name : null;
        MenuWindow.Show(App, "Segments", [
            new("Add Below", () => SegmentKey(new KeyInput(Keys.N | Keys.Control)), Shortcut: "Ctrl+N", Enabled: canRestructure),
            new("Insert Above", () => SegmentKey(new KeyInput(Keys.Insert)), Shortcut: "Ins", Enabled: canRestructure),
            new("Remove", () => SegmentKey(new KeyInput(Keys.D | Keys.Control)), Shortcut: "Ctrl+D", Enabled: canRestructure && Run.Count > 1),
            new("Move Up", () => SegmentKey(new KeyInput(Keys.Up | Keys.Alt)), Shortcut: "Alt+↑", Enabled: canRestructure && row > 0),
            new("Move Down", () => SegmentKey(new KeyInput(Keys.Down | Keys.Alt)), Shortcut: "Alt+↓", Enabled: canRestructure && row < Run.Count - 1),
            MenuItem.Separator,
            new("Set Icon…", ChooseIcon),
            new("Remove Icon", () => SetIcon(null), Enabled: Run[row].Icon != null),
            MenuItem.Separator,
            new("Add Comparison…", AddComparison),
            new("Import Comparison from File…", () => ImportComparison(false)),
            new("Import Comparison from URL…", () => ImportComparison(true)),
            new(comparison == null ? "Rename Comparison…" : $"Rename “{comparison}”…", () => RenameComparison(comparison), Enabled: comparison != null),
            new(comparison == null ? "Remove Comparison" : $"Remove “{comparison}”", () => { edit.RemoveComparison(comparison); edited = true; }, Enabled: comparison != null),
            MenuItem.Separator,
            new("Clear Only History", () => Clear("Do you want to remove all attempts and segment history? The times of your personal best stay.", Run.ClearHistory)),
            new("Clear All Times", () => Clear("Do you want to remove all times, including your personal best?", Run.ClearTimes)),
            new("Clean Sum of Best", CleanSumOfBest),
            new(edit.Method == TimingMethod.RealTime ? "Show Game Time" : "Show Real Time", () => OnKey(new KeyInput(Keys.T | Keys.Control)), Shortcut: "Ctrl+T")
        ], at);
    }

    private void Clear(string question, Action action)
    {
        if (App.Confirm(question, "Splits Editor"))
        {
            action();
            Run.FixSplits();
            edit.MarkEdited(true);
            edited = true;
        }
    }

    private static Image LoadImage(App app, string title)
    {
        using var dialog = new OpenFileDialog { Title = title, Filter = "Image Files|*.png;*.jpg;*.jpeg;*.gif;*.bmp;*.ico" };
        if (dialog.ShowDialog() != DialogResult.OK)
        {
            return null;
        }

        var image = Image.FromFile(dialog.FileName);
        if (!image.IsDecodable)
        {
            app.Error("The selected image could not be loaded.");
            return null;
        }

        return image;
    }

    private void ChooseIcon()
    {
        if (LoadImage(App, $"Icon for {Run[row].Name}") is { } image)
        {
            SetIcon(image);
        }
    }

    private void SetIcon(Image image)
    {
        Run[row].Icon = image;
        edit.MarkEdited();
        edited = true;
    }

    private string AskComparisonName(string title, string initial)
    {
        string name = initial;
        while ((name = App.Prompt(title, "Comparison Name:", name)) != null)
        {
            string problem = edit.CheckComparisonName(name);
            if (problem == null)
            {
                break;
            }

            App.Error(problem);
        }

        return name;
    }

    private void AddComparison()
    {
        if (AskComparisonName("New Comparison", "") is { } name)
        {
            edit.AddComparison(name);
            edited = true;
        }
    }

    private void RenameComparison(string from)
    {
        if (AskComparisonName("Rename Comparison", from) is { } name)
        {
            edit.RenameComparison(from, name);
            edited = true;
        }
    }

    private void ImportComparison(bool fromUrl)
    {
        IRun other = null;
        string suggested = "";
        if (fromUrl)
        {
            if (App.Prompt("Import Comparison from URL", "URL:") is { Length: > 0 } url)
            {
                other = session.Try(() => App.Wait("Downloading…", () =>
                {
                    using var client = new System.Net.Http.HttpClient();
                    return session.ReadRun(new MemoryStream(client.GetByteArrayAsync(url).GetAwaiter().GetResult()), "");
                }), "The splits file couldn't be downloaded.");
            }
        }
        else
        {
            using var dialog = new OpenFileDialog { Title = "Import Comparison", Filter = "LiveSplit Splits (*.lss)|*.lss|All files (*.*)|*.*" };
            if (dialog.ShowDialog() == DialogResult.OK)
            {
                suggested = Path.GetFileNameWithoutExtension(dialog.FileName);
                other = session.Try(() =>
                {
                    using FileStream stream = File.OpenRead(dialog.FileName);
                    return session.ReadRun(stream, dialog.FileName);
                }, "The selected file was not recognized as a splits file.");
            }
        }

        if (other != null && AskComparisonName("Import Comparison", suggested) is { } name)
        {
            edit.ImportComparison(other, name);
            edited = true;
        }
    }

    private void CleanSumOfBest()
    {
        var answers = new Dictionary<string, bool>();
        bool asked = false, stop = false;
        var formatter = new ShortTimeFormatter();
        SumOfBest.Clean(Run, p =>
        {
            asked = true;
            if (stop)
            {
                return false;
            }

            string text = $"{formatter.Format(p.timeBetween)} between {p.startingSegment?.Name ?? "the start of the run"} and {p.endingSegment.Name}"
                + (p.combinedSumOfBest != null ? $", which is faster than the Combined Best Segments of {formatter.Format(p.combinedSumOfBest)}" : "")
                + (p.attempt.Ended is { } ended ? $" in a run on {ended.Time.ToLocalTime():d}" : "");
            if (!answers.TryGetValue(text, out bool remove))
            {
                DialogResult result = App.Ask($"You had a {(p.method == TimingMethod.RealTime ? "Real" : "Game")} Time segment time of {text}. Do you think that this segment time is inaccurate and should be removed?",
                    "Remove Time From Segment History?", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
                stop = result == DialogResult.Cancel;
                remove = result == DialogResult.Yes;
                answers[text] = remove;
                edited |= remove;
            }

            return remove;
        });
        edit.MarkEdited();
        if (!asked)
        {
            App.Ask("There are no potentially invalid segment history elements in the Sum of Best.", "No Times to Clean");
        }
    }

    // ---- The run itself ----

    private Field Text(string label, Func<string> get, Action<string> set, string help = null, string placeholder = "—") => new TextField
    {
        Label = label,
        Help = help,
        Get = get,
        Placeholder = placeholder,
        Set = v => { set(v); edited = true; edit.MarkEdited(); }
    };

    private List<Field> RunFields()
    {
        RunMetadata metadata = Run.Metadata;
        var fields = new List<Field>
        {
            new Section { Label = "Run" },
            Text("Game", () => Run.GameName, v => { Run.GameName = v; metadata.RunID = null; }, "Selects the auto splitter, and what's looked up on speedrun.com."),
            Text("Category", () => Run.CategoryName, v => { Run.CategoryName = v; metadata.RunID = null; }),
            Text("Start timer at", () => format.Format(Run.Offset), v =>
            {
                try
                {
                    Run.Offset = TimeSpanParser.Parse(v);
                }
                catch (Exception ex) when (ex is FormatException or OverflowException)
                {
                    App.Toast("That's not a time.", Theme.Bad);
                }
            }, "Negative times count down first."),
            Text("Attempts", () => Run.AttemptCount.ToString(), v => Run.AttemptCount = int.TryParse(v, out int n) ? Math.Max(0, n) : Run.AttemptCount),
            new Choice
            {
                Label = "Layout",
                Help = "Opens together with these splits.",
                Options = () => ["Keep the current one", "Default", .. session.Settings.RecentLayouts.Where(x => !string.IsNullOrEmpty(x)).Append(Run.LayoutPath is null or "?default" ? null : Run.LayoutPath).Where(x => x != null).Distinct()],
                Get = () => Run.LayoutPath switch { null or "" => 0, "?default" => 1, var path => 2 + session.Settings.RecentLayouts.Where(x => !string.IsNullOrEmpty(x)).Append(path).Distinct().ToList().IndexOf(path) },
                Set = i =>
                {
                    Run.LayoutPath = i switch { 0 => null, 1 => "?default", _ => session.Settings.RecentLayouts.Where(x => !string.IsNullOrEmpty(x)).Append(Run.LayoutPath).Distinct().ElementAt(i - 2) };
                    edited = true;
                    edit.MarkEdited();
                }
            },
            new Section { Label = "Icon" },
            new ActionField { Label = "Set Icon…", Value = () => Run.GameIcon == null ? "none" : $"{Run.GameIcon.Width}×{Run.GameIcon.Height}", Run = _ => SetGameIcon(LoadImage(App, "Game Icon")) },
            new ActionField { Label = "Download Icon", Enabled = Run.GameName.Length > 0, Run = _ => DownloadIcon(false) },
            new ActionField { Label = "Download Boxart", Enabled = Run.GameName.Length > 0, Run = _ => DownloadIcon(true) },
            new ActionField { Label = "Remove Icon", Enabled = Run.GameIcon != null, Run = _ => { Run.GameIcon = null; edited = true; edit.MarkEdited(); } },
            new Section { Label = "Speedrun.com" }
        };

        if (!metadata.GameAvailable)
        {
            fields.Add(Text("Platform", () => metadata.PlatformName, v => metadata.PlatformName = v));
            fields.Add(Text("Region", () => metadata.RegionName, v => metadata.RegionName = v));
            fields.Add(new ActionField { Label = "Look Up Game…", Enabled = Run.GameName.Length > 0, Help = "Offers the platforms, regions and variables of the leaderboard.", Run = _ => LookUp() });
        }
        else
        {
            AddLeaderboardFields(fields, metadata);
        }

        fields.Add(new ActionField
        {
            Label = string.IsNullOrEmpty(metadata.RunID) ? "Associate with a Run…" : "Show on Speedrun.com",
            Run = _ => Associate(metadata)
        });
        fields.Add(new ActionField { Label = "Submit Run…", Enabled = string.IsNullOrEmpty(metadata.RunID), Run = _ => ShareScreen.SubmitToSpeedrunCom(App, session) });

        if (metadata.CustomVariables.Count > 0)
        {
            fields.Add(new Section { Label = "Custom variables" });
            foreach ((string name, CustomVariable variable) in metadata.CustomVariables)
            {
                fields.Add(Text(name, () => variable.Value, v => variable.Value = v));
            }
        }

        fields.Add(new ActionField
        {
            Label = "Add Custom Variable…",
            Help = "Shown with the Text component, or in a column of the splits.",
            Run = _ =>
            {
                if (App.Prompt("Custom Variable", "Name:") is { Length: > 0 } name)
                {
                    metadata.GetOrAddCustomVariable(name).AsPermanent();
                    edited = true;
                    edit.MarkEdited();
                }
            }
        });
        return fields;
    }

    private void AddLeaderboardFields(List<Field> fields, RunMetadata metadata)
    {
        SpeedrunComSharp.Game game = metadata.Game;
        if (game == null)
        {
            fields.Add(new Info { Label = "This game wasn't found on speedrun.com." });
            return;
        }

        Field Pick(string label, IEnumerable<string> options, Func<string> get, Action<string> set)
        {
            List<string> list = ["", .. options];
            return new Choice { Label = label, Options = () => [.. list.Select(x => x.Length == 0 ? "—" : x)], Get = () => Math.Max(0, list.IndexOf(get() ?? "")), Set = i => { set(list[i]); edited = true; edit.MarkEdited(); } };
        }

        fields.Add(Pick("Platform", game.Platforms.Select(x => x.Name), () => metadata.PlatformName, v => metadata.PlatformName = v));
        if (game.Regions.Count > 0)
        {
            fields.Add(Pick("Region", game.Regions.Select(x => x.Name), () => metadata.RegionName, v => metadata.RegionName = v));
        }

        if (game.Ruleset.EmulatorsAllowed)
        {
            fields.Add(new Toggle { Label = "Uses emulator", Get = () => metadata.UsesEmulator, Set = v => { metadata.UsesEmulator = v; edited = true; edit.MarkEdited(); } });
        }

        if (metadata.CategoryAvailable)
        {
            foreach (SpeedrunComSharp.Variable variable in metadata.VariableValues.Keys)
            {
                fields.Add(Pick(variable.Name, variable.Values.Select(x => x.Value), () => metadata.VariableValueNames.TryGetValue(variable.Name, out string v) ? v : "", v =>
                {
                    metadata.VariableValueNames.Remove(variable.Name);
                    if (v.Length > 0)
                    {
                        metadata.VariableValueNames.Add(variable.Name, v);
                    }
                }));
            }

            if (metadata.Category?.Rules is { Length: > 0 } rules)
            {
                fields.Add(new ActionField { Label = "Read Rules…", Run = _ => App.Ask(rules, $"Rules for {metadata.Category.Name}") });
            }
        }
    }

    private void LookUp()
    {
        try
        {
            App.Wait("Looking up the game…", () => (Run.Metadata.Game, Run.Metadata.Category));
        }
        catch (OperationCanceledException) { }
    }

    private void SetGameIcon(Image image)
    {
        if (image != null)
        {
            Run.GameIcon = image;
            edited = true;
            edit.MarkEdited();
        }
    }

    private void DownloadIcon(bool boxart) => SetGameIcon(session.Try(() => App.Wait("Downloading…", () =>
    {
        SpeedrunComSharp.Assets assets = Run.Metadata.Game?.Assets ?? throw new InvalidOperationException("The game was not found on speedrun.com.");
        return boxart ? assets.GetBoxartImage() : assets.GetIconImage();
    }), "The image could not be downloaded."));

    private void Associate(RunMetadata metadata)
    {
        if (!string.IsNullOrEmpty(metadata.RunID))
        {
            App.OpenUrl($"https://www.speedrun.com/run/{metadata.RunID}");
            return;
        }

        if (App.Prompt("Enter Speedrun.com URL", "Speedrun.com Run URL:") is { Length: > 0 } url)
        {
            SpeedrunComSharp.Run run = session.Try(() => App.Wait("Looking up the run…", () => SpeedrunCom.Client.Runs.GetRunFromSiteUri(url)
                ?? throw new InvalidOperationException("The URL provided is not a valid speedrun.com Run URL.")), "The run could not be associated.");
            if (run != null)
            {
                Run.PatchRun(run);
                edited = true;
                edit.MarkEdited();
            }
        }
    }

    // ---- Auto splitter ----

    private List<Field> SplitterFields()
    {
        var fields = new List<Field> { new Section { Label = "Auto Splitter" } };
        AutoSplitter splitter = Run.IsAutoSplitterActive() ? Run.AutoSplitter : session.FindAutoSplitter(Run.GameName, out _);
        session.FindAutoSplitter(Run.GameName, out string problem);
        if (splitter == null)
        {
            fields.Add(new Info { Label = problem ?? (Run.GameName.Length == 0 ? "Enter the name of the game to find its auto splitter." : "There is no auto splitter for this game.") });
            fields.Add(new Info { Label = "Any .wasm auto splitter can be used with the Auto Splitting Runtime component of the layout." });
            return fields;
        }

        foreach (string line in TextWidth.Wrap(splitter.Description, 90))
        {
            fields.Add(new Info { Label = line });
        }

        fields.Add(new Toggle
        {
            Label = "Activated",
            Get = () => session.Settings.ActiveAutoSplitters.Contains(Run.GameName),
            Set = on =>
            {
                IList<string> active = session.Settings.ActiveAutoSplitters;
                active.Remove(Run.GameName);
                if (on)
                {
                    active.Add(Run.GameName);
                    session.ActivateAutoSplitter();
                }
                else
                {
                    Run.AutoSplitter?.Deactivate();
                }
            }
        });
        fields.Add(new Info { Label = "State", Value = () => Run.IsAutoSplitterActive() ? "running" : session.Settings.ActiveAutoSplitters.Contains(Run.GameName) ? "loading…" : "off" });
        if (splitter.Website is { } site)
        {
            fields.Add(new ActionField { Label = "Website", Run = _ => App.OpenUrl(site) });
        }

        if (Run.IsAutoSplitterActive() && Run.AutoSplitter.Component.GetSettingsControl(UI.LayoutMode.Vertical) is ContainerControl control)
        {
            fields.AddRange(ControlForm.Build(control));
            edit.MarkEdited();
        }

        return fields;
    }
}
