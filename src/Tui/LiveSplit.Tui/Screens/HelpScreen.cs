using LiveSplit.Model.Input;
using LiveSplit.Options;
using LiveSplit.Tui.Terminal;
using LiveSplit.Tui.Ui;
using LiveSplit.Updates;
using System;
using System.Collections.Generic;
using System.Linq;

namespace LiveSplit.Tui.Screens;

public static class HelpScreen
{
    public static void Open(App app, Session session)
    {
        static Field Key(string key, string text) => new Info { Label = key, Value = () => text, Color = Theme.Text, IsKey = true };
        static string Hotkey(KeyOrButton key) => key == null ? "" : $"  (hotkey: {key})";
        HotkeyProfile p = session.Profile;
        app.ShowModal(new FormWindow("Help", () =>
        [
            new Section { Label = "Timer" },
            Key("Space, Enter", "start, split, resume" + Hotkey(p.SplitKey)),
            Key("U, Backspace", "undo the last split" + Hotkey(p.UndoKey)),
            Key("S", "skip the split" + Hotkey(p.SkipKey)),
            Key("P", "pause" + Hotkey(p.PauseKey)),
            Key("R", "reset" + Hotkey(p.ResetKey)),
            Key("← →", "switch the comparison"),
            Key("↑ ↓", "scroll through the splits"),
            Key("T", "switch between Real Time and Game Time"),
            Key("G", "turn global hotkeys on or off" + Hotkey(p.ToggleGlobalHotkeys)),
            new Section { Label = "Everything else" },
            Key("M, right click", "menu with everything there is"),
            .. Theme.Current.Frameless ? new[] { Key("Ctrl+K", "find any of it by its name") } : [],
            Key("E", "edit splits"),
            Key("L", "edit layout"),
            Key("O, Ctrl+S", "open and save splits"),
            Key("I", "insights: history, pace, and where runs end"),
            Key(",", "settings"),
            Key("N", "switch between the native theme and the layout's look"),
            Key("+ −", "make the layout wider or narrower"),
            Key("H", "hide the status line, for capturing the terminal"),
            Key("Ctrl+L", "redraw the screen"),
            Key("Q", "quit"),
            new Section { Label = "Good to know" },
            new Info { Label = "Drop a .lss or .lsl file onto the terminal to open it." },
            new Info { Label = "Paste a list of names into the splits editor to add segments." },
            new Info { Label = app.Device?.HasKittyKeyboard == false ? "This terminal can't tell the numpad apart, so 1 and Numpad 1 are the same." : "Keys on the numpad are told apart from the regular ones." }
        ])
        { HasButtons = false });
    }

    public static void About(App app) => app.Ask(
        $"LiveSplit {Git.Version ?? ""}\nin your terminal\n\nA timer program for speedrunners that is both easy to use and full of features.\n\nhttps://livesplit.org\nhttps://github.com/LiveSplit/LiveSplit\n\n"
        + $"Splits formats: {(LiveSplitCoreFactory.IsAvailable ? "all (livesplit-core)" : ".lss only, livesplit-core is not built")}\nComponents: {UI.Components.ComponentManager.ComponentFactories.Count}", "About LiveSplit");
}

public static class LogScreen
{
    public static void Open(App app) => app.ShowModal(new FormWindow("Log", () =>
    {
        var fields = new List<Field>();
        foreach (LogEntry entry in Log.Entries.Reverse())
        {
            Rgb color = entry.Level switch { LogLevel.Error => Theme.Bad, LogLevel.Warning => Theme.Warning, _ => Theme.Muted };
            bool first = true;
            foreach (string line in TextWidth.Wrap(entry.Message, 88))
            {
                fields.Add(new LogLine { Label = (first ? entry.Time.ToString("HH:mm:ss  ") : "          ") + line, Color = color });
                first = false;
            }
        }

        return fields.Count > 0 ? fields : [new Info { Label = "Nothing has happened yet." }];
    })
    { HasButtons = false, PreferredWidth = 104 });

    /// <summary>Focusable, so the list can be scrolled.</summary>
    private sealed class LogLine : Field
    {
        public Rgb Color { get; init; }
        public override void Draw(Canvas c, int y, int valueX, bool focused) => c.Text(2, y, Label, focused ? Theme.Text : Color);
    }
}
