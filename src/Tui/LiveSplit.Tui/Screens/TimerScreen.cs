using LiveSplit.Model;
using LiveSplit.Model.Comparisons;
using LiveSplit.Model.Input;
using LiveSplit.Options;
using LiveSplit.Tui.Rendering;
using LiveSplit.Tui.Terminal;
using LiveSplit.Tui.Ui;
using LiveSplit.UI;
using LiveSplit.UI.Components;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace LiveSplit.Tui.Screens;

/// <summary>The timer itself, which everything else opens on top of.</summary>
public sealed class TimerScreen(Session session) : Window
{
    private readonly InsightsView insights = new(session.State);
    public LayoutView LayoutView { get; } = new();

    /// <summary>Null while the layout looks like it does on Windows.</summary>
    public INativeView Native { get; private set; }
    public bool ShowInsights { get; set; }
    public bool ShowStatus { get; set; } = true;
    private LiveSplitState State => session.State;

    public override Size Measure(Size available) => available;

    // ---- Drawing ----

    public Rectangle LayoutArea(Size screen)
    {
        int height = screen.Height - (ShowStatus ? 1 : 0);
        if (session.Layout.Mode == LayoutMode.Horizontal)
        {
            return new Rectangle(0, 0, screen.Width, Math.Min(height, LayoutView.HorizontalRows(session.Layout)));
        }

        int width = Math.Min(screen.Width, LayoutView.PreferredColumns(session.Layout));
        // A few spare columns next to the layout would only look like a mistake.
        width = screen.Width - width < 6 ? screen.Width : width;
        // Editors dock on the right, so make room for them.
        int docked = App?.Windows.Where(x => x.Placement == Placement.Right).Select(x => x.Measure(screen).Width + 2).DefaultIfEmpty(0).Max() ?? 0;
        if (docked > 0)
        {
            width = Math.Min(width, Math.Max(24, screen.Width - docked - 1));
        }

        bool side = (ShowInsights && screen.Width - width >= InsightsView.MinWidth) || docked > 0;
        int rows = Math.Min(height, Math.Max(1, LayoutView.MeasureRows(session.Layout, State, width)));
        return new Rectangle(side ? 0 : (screen.Width - width) / 2, side || rows >= height - 2 ? 0 : (height - rows) / 3, width, rows);
    }

    public override void Draw(Canvas c)
    {
        if (Native != null)
        {
            DrawNative(c, ShowStatus ? Status() : null);
            return;
        }

        Rectangle area = LayoutArea(new Size(c.Width, c.Height));
        LayoutView.Draw(c.View(area.X, area.Y, area.Width, area.Height), session.Layout, State);

        int space = c.Width - area.Right - 1;
        if (ShowInsights && session.Layout.Mode == LayoutMode.Vertical && space >= InsightsView.MinWidth)
        {
            insights.Draw(c.View(area.Right + 1, 0, space, c.Height - (ShowStatus ? 1 : 0)));
        }

        if (ShowStatus)
        {
            DrawStatus(c.View(0, c.Height - 1, c.Width, 1));
        }
    }

    /// <summary>The native view uses all the space there is, apart from what editors and the insights need.</summary>
    public void DrawNative(Canvas c, StatusLine status)
    {
        int docked = App?.Windows.Where(x => x.Placement == Placement.Right).Select(x => x.Measure(new Size(c.Width, c.Height)).Width + 2).DefaultIfEmpty(0).Max() ?? 0;
        int width = Math.Max(Math.Min(24, c.Width), c.Width - docked), panel = Math.Clamp(width / 3, InsightsView.MinWidth, 54);
        bool side = ShowInsights && status != null && width - panel >= InsightsView.MinWidth;
        Native.UpdateTheme(session);
        c.Fill(Theme.Current.Backdrop ?? Rgb.Default);
        Native.Draw(c.View(0, 0, width, c.Height), session, LayoutView, status, side ? panel : 0);
        if (side)
        {
            insights.Draw(c.View(width - panel, 1, panel - 1, c.Height - 2));
        }
    }

    /// <summary>Switches between the two looks. Returns false if the native one isn't available, and says why.</summary>
    public bool UseTheme(bool native, out string problem)
    {
        problem = null;
        if (native == (Native != null))
        {
            return true;
        }

        if (native)
        {
            Native = NativeLook.Create(out problem);
            Native?.UpdateTheme(session);
            App.Embeds = Native == null ? null : form => Native.Embeds(session, form);
            return Native != null;
        }

        Native.Dispose();
        Native = null;
        App.Embeds = null;
        Theme.Current = Theme.Classic;
        return true;
    }

    private void SwitchTheme()
    {
        INativeView before = Native;
        // What's typed there needs its window again.
        List<Form> inputs = before == null || State.CurrentPhase == TimerPhase.NotRunning ? [] : [.. session.Layout.Components.Select(x => Peek.Get<Form>(x, "GameTimeForm")).Where(x => x != null && before.Embeds(session, x))];
        if (UseTheme(Native == null, out string problem))
        {
            inputs.ForEach(x => x.Show());
            new TuiSettings { Native = Native != null }.Save(session.Folder);
        }
        else
        {
            App.Toast(problem, Theme.Warning);
        }
    }

    private StatusLine Status()
    {
        (string symbol, string text, Rgb color) = State.CurrentPhase switch
        {
            TimerPhase.Running => ("▶", "Running", Theme.Good),
            TimerPhase.Paused => ("⏸", "Paused", Theme.Warning),
            TimerPhase.Ended => ("■", "Finished", Theme.Accent),
            _ => ("○", "Ready", Theme.Muted)
        };

        var parts = new List<(string, Rgb)>();
        if (session.HotkeyProblem != null)
        {
            parts.Add(("⌨ blocked", Theme.Warning));
        }
        else if (session.Profile.GlobalHotkeysEnabled)
        {
            parts.Add(("⌨ global", Theme.Good));
        }

        if (session.Server.ServerState != ServerStateType.Off)
        {
            parts.Add(($"⇄ {(session.Server.ServerState == ServerStateType.TCP ? "TCP" : "WS")}:{session.Settings.ServerPort}", Theme.Good));
        }

        if (State.Run.IsAutoSplitterActive())
        {
            parts.Add(("⚡ auto", Theme.Good));
        }

        if (State.CurrentTimingMethod == TimingMethod.GameTime)
        {
            parts.Add(("Game Time", Theme.Accent));
        }

        parts.Add((CompositeComparisons.GetShortComparisonName(State.CurrentComparison), Theme.Muted));
        if (State.Run.HasChanged && !session.InTimerOnlyMode)
        {
            parts.Add(("● unsaved", Theme.Warning));
        }

        (string, string)[] hints = State.CurrentPhase switch
        {
            TimerPhase.Running => [("Space", "split"), ("U", "undo"), ("S", "skip"), ("P", "pause"), ("R", "reset"), ("M", "menu")],
            TimerPhase.Paused => [("Space", "resume"), ("R", "reset"), ("M", "menu")],
            TimerPhase.Ended => [("Space", "reset"), ("U", "undo"), ("Ctrl+S", "save"), ("M", "menu")],
            _ => [("Space", "start"), ("E", "edit"), ("L", "layout"), ("M", "menu"), ("?", "help")]
        };
        return new StatusLine(symbol, text, color, parts, hints);
    }

    private void DrawStatus(Canvas c)
    {
        StatusLine status = Status();
        int x = c.Text(1, 0, status.Symbol, status.Color) + 2;
        x += c.Text(x, 0, status.Text, status.Color, null, Style.Bold) + 2;
        int width = status.Parts.Sum(p => TextWidth.Measure(p.text) + 2), right = c.Width - width;
        string hints = string.Join(" · ", status.Hints.Select(h => $"{h.key} {h.what}"));
        if (right > x)
        {
            c.Text(x, 0, TextWidth.Measure(hints) < right - x ? hints : right - x > 8 ? "M menu" : "", Theme.Faint);
            foreach ((string part, Rgb partColor) in status.Parts)
            {
                c.Text(right, 0, part, partColor);
                right += TextWidth.Measure(part) + 2;
            }
        }
    }

    // ---- Input ----

    public override void OnMouse(MouseInput m)
    {
        switch (m.Action)
        {
            case MouseAction.Down when m.Button == MouseButtons.Right:
                OpenMenu(new Point(m.X, m.Y));
                break;
            case MouseAction.Down when m.Button == MouseButtons.Left:
                Native?.Click(m.X, m.Y);
                break;
            case MouseAction.WheelUp:
                session.Model.ScrollUp();
                break;
            case MouseAction.WheelDown:
                session.Model.ScrollDown();
                break;
        }
    }

    /// <summary>Dropping a file onto a terminal pastes its path.</summary>
    public override void OnPaste(string text)
    {
        string path = text.Trim().Trim('\'', '"').Replace("\\ ", " ");
        if (path.StartsWith("file://"))
        {
            path = new Uri(path).LocalPath;
        }

        if (File.Exists(path))
        {
            if (path.EndsWith(".lsl", StringComparison.OrdinalIgnoreCase))
            {
                session.OpenLayout(path);
            }
            else
            {
                session.OpenSplits(path);
            }
        }
    }

    /// <summary>
    /// The hotkeys of the profile come first. If they are global, the keyboard is read directly, and the same key
    /// arriving through the terminal must not count twice.
    /// </summary>
    private bool HandleHotkey(KeyInput key)
    {
        bool direct = session.Profile.GlobalHotkeysEnabled && EvdevKeyboard.DeviceCount > 0;
        bool Press(Keys k) => direct ? LowLevelKeyboardHook.IsRegistered(k) : LowLevelKeyboardHook.Press(k);
        if (Press(key.Key))
        {
            return true;
        }

        // Without help from the terminal, digits on the numpad look like the ones above the letters.
        return App.Device?.HasKittyKeyboard != true && key.Key is >= Keys.D0 and <= Keys.D9 && Press(Keys.NumPad0 + (key.Key - Keys.D0));
    }

    public override void OnKey(KeyInput key)
    {
        if (Native?.Press(session, key) == true || HandleHotkey(key))
        {
            return;
        }

        ITimerModel model = session.Model;
        switch (key.Key)
        {
            case Keys.Space or Keys.Enter: session.StartOrSplit(); break;
            case Keys.U or Keys.Back: model.UndoSplit(); break;
            case Keys.S: model.SkipSplit(); break;
            case Keys.P: model.Pause(); break;
            case Keys.R: session.Reset(); break;
            case Keys.Left: model.SwitchComparisonPrevious(); break;
            case Keys.Right: model.SwitchComparisonNext(); break;
            case Keys.Up: model.ScrollUp(); break;
            case Keys.Down: model.ScrollDown(); break;
            case Keys.T: SwitchTimingMethod(); break;
            case Keys.G: session.ToggleGlobalHotkeys(); break;
            case Keys.I: ShowInsights = !ShowInsights; break;
            case Keys.N: SwitchTheme(); break;
            case Keys.K | Keys.Control when Native != null: OpenCommands(); break;
            case Keys.H: ShowStatus = !ShowStatus; break;
            case Keys.E: RunEditor.Open(App, session); break;
            case Keys.L: LayoutEditor.Open(App, session, this); break;
            case Keys.O: session.OpenSplits(); break;
            case Keys.S | Keys.Control: session.SaveSplits(true); break;
            case Keys.Oemcomma: SettingsScreen.Open(App, session); break;
            case Keys.Oemplus or Keys.Oemplus | Keys.Shift or Keys.Add: Resize(1); break;
            case Keys.OemMinus or Keys.Subtract: Resize(-1); break;
            case Keys.M or Keys.F10 or Keys.Apps or Keys.Escape: OpenMenu(new Point(Native != null ? 2 : LayoutArea(App.ScreenSize).X + 2, 1)); break;
            case Keys.Q or Keys.C | Keys.Control or Keys.Q | Keys.Control: Quit(); break;
            case Keys.F1: HelpScreen.Open(App, session); break;
            default:
                if (key.Text == "?")
                {
                    HelpScreen.Open(App, session);
                }

                break;
        }
    }

    public void Resize(int columns)
    {
        session.Layout.VerticalWidth = (int)((Math.Clamp(LayoutView.PreferredColumns(session.Layout) + columns, 34, 160) * LayoutView.PixelsPerColumn) + 0.5f);
        session.Layout.HasChanged = true;
    }

    private void SwitchTimingMethod()
    {
        State.CurrentTimingMethod = State.CurrentTimingMethod == TimingMethod.RealTime ? TimingMethod.GameTime : TimingMethod.RealTime;
        App.Toast($"Comparing {(State.CurrentTimingMethod == TimingMethod.RealTime ? "Real" : "Game")} Time.");
    }

    public void Quit()
    {
        if (session.TryClose())
        {
            App.Quit = true;
        }
    }

    // ---- Menu ----

    private void OpenMenu(Point at) => MenuWindow.Show(App, "LiveSplit", MainMenu(), at);

    /// <summary>Everything in the menu as one list that can be searched, as in every app with this look.</summary>
    private void OpenCommands()
    {
        var commands = new List<(string name, MenuItem item)>();
        void Collect(IEnumerable<MenuItem> items, string path)
        {
            foreach (MenuItem item in items.Where(x => !x.IsSeparator && x.Enabled))
            {
                if (item.Children != null)
                {
                    Collect(item.Children(), $"{path}{item.Text} › ");
                    continue;
                }

                commands.Add((path + item.Text + (item.Checked == true ? "  ●" : "") + (item.Shortcut != null ? $"  ({item.Shortcut})" : ""), item));
            }
        }

        Collect(MainMenu(), "");
        int picked = App.Pick("Commands", [.. commands.Select(x => x.name)]);
        if (picked >= 0)
        {
            commands[picked].item.Action?.Invoke();
        }
    }

    public IEnumerable<MenuItem> MainMenu()
    {
        yield return new("Edit Splits…", () => RunEditor.Open(App, session), Shortcut: "E");
        yield return new("Open Splits", Children: OpenSplitsMenu);
        yield return new("Save Splits", () => session.SaveSplits(true), Shortcut: "Ctrl+S");
        yield return new("Save Splits As…", () => session.SaveSplitsAs());
        yield return new("Close Splits", session.CloseSplits);
        yield return MenuItem.Separator;
        yield return new("Control", Children: ControlMenu);
        yield return new("Compare Against", Children: ComparisonMenu);
        yield return MenuItem.Separator;
        yield return new("Share…", () => ShareScreen.Open(App, session));
        yield return new("Insights", () => ShowInsights = !ShowInsights, Shortcut: "I", Checked: ShowInsights);
        yield return new("Native Theme", SwitchTheme, Shortcut: "N", Checked: Native != null);
        yield return MenuItem.Separator;
        yield return new("Edit Layout…", () => LayoutEditor.Open(App, session, this), Shortcut: "L");
        yield return new("Open Layout", Children: OpenLayoutMenu);
        yield return new("Save Layout", () => session.SaveLayout());
        yield return new("Save Layout As…", () => session.SaveLayoutAs());
        yield return MenuItem.Separator;
        yield return new("Settings…", () => SettingsScreen.Open(App, session), Shortcut: ",");
        yield return new("Log…", () => LogScreen.Open(App));
        yield return new("Help…", () => HelpScreen.Open(App, session), Shortcut: "?");
        yield return new("About…", () => HelpScreen.About(App));
        yield return new("Exit", Quit, Shortcut: "Q");
    }

    private IEnumerable<MenuItem> OpenSplitsMenu()
    {
        yield return new("From File…", session.OpenSplits, Shortcut: "O");
        yield return new("From URL…", session.OpenSplitsFromUrl);
        yield return MenuItem.Separator;

        // The same splits may have been used with several timing methods and hotkey profiles.
        foreach (RecentSplitsFile file in session.Settings.RecentSplits.Reverse().Where(x => !string.IsNullOrEmpty(x.Path)).Take(12))
        {
            string name = string.Join(" - ", new[] { file.GameName, file.CategoryName }.Where(x => !string.IsNullOrEmpty(x)));
            yield return new(name.Length > 0 ? $"{name}  ({Path.GetFileName(file.Path)})" : Path.GetFileName(file.Path), () => session.OpenSplits(file.Path), Enabled: File.Exists(file.Path));
        }

        yield return new("Clear History", () => session.Settings.RecentSplits.Clear());
    }

    private IEnumerable<MenuItem> OpenLayoutMenu()
    {
        yield return new("From File…", session.OpenLayout);
        yield return new("From URL…", session.OpenLayoutFromUrl);
        yield return new("Default", session.LoadDefaultLayout);
        yield return MenuItem.Separator;
        foreach (string path in session.Settings.RecentLayouts.Reverse().Where(x => !string.IsNullOrEmpty(x)))
        {
            yield return new(Path.GetFileNameWithoutExtension(path), () => session.OpenLayout(path), Enabled: File.Exists(path));
        }

        yield return new("Clear History", () => session.Settings.RecentLayouts.Clear());
    }

    private IEnumerable<MenuItem> ControlMenu()
    {
        TimerPhase phase = State.CurrentPhase;
        bool active = phase is TimerPhase.Running or TimerPhase.Paused;
        ITimerModel model = session.Model;
        yield return new(phase switch { TimerPhase.Running => "Split", TimerPhase.Paused => "Resume", TimerPhase.Ended => "Reset", _ => "Start" }, session.StartOrSplit, Shortcut: "Space");
        yield return new("Reset", session.Reset, Shortcut: "R", Enabled: phase != TimerPhase.NotRunning);
        yield return new("Undo Split", model.UndoSplit, Shortcut: "U", Enabled: phase != TimerPhase.NotRunning && State.CurrentSplitIndex > 0);
        yield return new("Skip Split", model.SkipSplit, Shortcut: "S", Enabled: active && State.CurrentSplitIndex < State.Run.Count - 1);
        yield return new("Pause", model.Pause, Shortcut: "P", Enabled: phase == TimerPhase.Running);
        yield return new("Undo All Pauses", model.UndoAllPauses, Enabled: State.PauseTime > TimeSpan.Zero);
        yield return MenuItem.Separator;
        yield return new("Global Hotkeys", session.ToggleGlobalHotkeys, Shortcut: "G", Checked: session.Profile.GlobalHotkeysEnabled);
        yield return MenuItem.Separator;
        yield return new("TCP Server", () => session.ToggleServer(ServerStateType.TCP), Checked: session.Server.ServerState == ServerStateType.TCP);
        yield return new("WebSocket Server", () => session.ToggleServer(ServerStateType.Websocket), Checked: session.Server.ServerState == ServerStateType.Websocket);

        IEnumerable<IComponent> components = session.Layout.Components;
        if (State.Run.IsAutoSplitterActive())
        {
            components = components.Append(State.Run.AutoSplitter.Component);
        }

        foreach (IComponent component in components.Where(x => x.ContextMenuControls is { Count: > 0 }))
        {
            yield return MenuItem.Separator;
            foreach (KeyValuePair<string, Action> control in component.ContextMenuControls)
            {
                yield return new(control.Key, control.Value);
            }
        }
    }

    private IEnumerable<MenuItem> ComparisonMenu()
    {
        MenuItem Item(string name) => new(name, () => session.SwitchComparison(name), Checked: State.CurrentComparison == name);
        foreach (string comparison in State.Run.CustomComparisons)
        {
            yield return Item(comparison);
        }

        yield return MenuItem.Separator;
        foreach (IComparisonGenerator generator in State.Run.ComparisonGenerators)
        {
            yield return Item(generator.Name);
        }

        yield return MenuItem.Separator;
        yield return new("Real Time", () => State.CurrentTimingMethod = TimingMethod.RealTime, Checked: State.CurrentTimingMethod == TimingMethod.RealTime);
        yield return new("Game Time", () => State.CurrentTimingMethod = TimingMethod.GameTime, Checked: State.CurrentTimingMethod == TimingMethod.GameTime);
    }
}
