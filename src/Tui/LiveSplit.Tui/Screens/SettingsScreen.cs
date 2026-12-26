using LiveSplit.Localization;
using LiveSplit.Model.Comparisons;
using LiveSplit.Model.Input;
using LiveSplit.Options;
using LiveSplit.Tui.Ui;
using LiveSplit.Web;
using LiveSplit.Web.Share;
using System;
using System.Collections.Generic;
using System.Linq;

namespace LiveSplit.Tui.Screens;

public static class SettingsScreen
{
    public static void Open(App app, Session session)
    {
        var backup = (ISettings)session.Settings.Clone();
        string profile = session.State.CurrentHotkeyProfile;
        ISettings s = session.Settings;

        FormWindow form = app.ShowModal(new FormWindow("Settings",
            ("Hotkeys", () => Hotkeys(app, session)),
            ("Comparisons", () => Comparisons(s)),
            ("General", () => General(session)),
            ("Accounts", () => Accounts(app)))
        { PreferredHeight = 28 });

        if (form.Accepted)
        {
            session.SwitchComparisonGenerators();
            session.RegisterHotkeys();
            session.SaveSettings();
            if (session.HotkeyProblem is { } problem)
            {
                app.Toast(problem, Theme.Warning);
            }
        }
        else
        {
            session.Settings = session.State.Settings = backup;
            session.State.CurrentHotkeyProfile = profile;
            LanguageResolver.SetCurrentLanguageSetting(backup.UILanguage);
            session.RegisterHotkeys();
        }
    }

    private static List<Field> Hotkeys(App app, Session session)
    {
        IDictionary<string, HotkeyProfile> profiles = session.Settings.HotkeyProfiles;
        HotkeyProfile p = session.Profile;
        string current = session.State.CurrentHotkeyProfile;
        List<string> names = [.. profiles.Keys];
        Field Key(string label, Func<KeyOrButton> get, Action<KeyOrButton> set) => new HotkeyField { Label = label, Get = get, Set = set };
        string Name(string title, string initial)
        {
            string name = app.Prompt(title, "Hotkey Profile Name:", initial);
            if (name != null && (name.Length == 0 || profiles.ContainsKey(name)))
            {
                app.Error("A Hotkey Profile with this name already exists.");
                return null;
            }

            return name;
        }

        return
        [
            new Section { Label = "Profile" },
            new Choice { Label = "Active profile", Options = () => names, Get = () => names.IndexOf(current), Set = i => { session.State.CurrentHotkeyProfile = names[i]; session.RegisterHotkeys(); } },
            new ActionField { Label = "New", Run = _ => { if (Name("New Hotkey Profile", "") is { } name) { profiles[name] = (HotkeyProfile)p.Clone(); session.State.CurrentHotkeyProfile = name; } } },
            new ActionField { Label = "Rename", Run = _ => { if (Name("Rename Hotkey Profile", current) is { } name) { profiles.Remove(current); profiles[name] = p; session.State.CurrentHotkeyProfile = name; } } },
            new ActionField { Label = "Remove", Dangerous = true, Enabled = profiles.Count > 1, Run = _ => { profiles.Remove(current); session.State.CurrentHotkeyProfile = profiles.Keys.First(); } },
            new Section { Label = "Keys" },
            Key("Start / Split", () => p.SplitKey, v => p.SplitKey = v),
            Key("Reset", () => p.ResetKey, v => p.ResetKey = v),
            Key("Undo Split", () => p.UndoKey, v => p.UndoKey = v),
            Key("Skip Split", () => p.SkipKey, v => p.SkipKey = v),
            Key("Pause", () => p.PauseKey, v => p.PauseKey = v),
            Key("Previous Comparison", () => p.SwitchComparisonPrevious, v => p.SwitchComparisonPrevious = v),
            Key("Next Comparison", () => p.SwitchComparisonNext, v => p.SwitchComparisonNext = v),
            Key("Toggle Global Hotkeys", () => p.ToggleGlobalHotkeys, v => p.ToggleGlobalHotkeys = v),
            new Section { Label = "Behavior" },
            new Toggle { Label = "Global Hotkeys", Help = "They work while the game has the focus. Reads the keyboard directly.", Get = () => p.GlobalHotkeysEnabled, Set = v => { p.GlobalHotkeysEnabled = v; session.RegisterHotkeys(); if (session.HotkeyProblem is { } problem) { app.Toast(problem, Theme.Warning); } } },
            new Toggle { Label = "Double Tap Prevention", Help = "Ignores hotkeys that are pressed again within 300 ms.", Get = () => p.DoubleTapPrevention, Set = v => p.DoubleTapPrevention = v },
            new Toggle { Label = "Allow Gamepads as Hotkeys", Get = () => p.AllowGamepadsAsHotkeys, Set = v => { p.AllowGamepadsAsHotkeys = v; session.RegisterHotkeys(); } },
            new Number { Label = "Hotkey Delay", Unit = " s", Decimals = 1, Step = 0.1, Max = 60, Get = () => p.HotkeyDelay, Set = v => p.HotkeyDelay = (float)v }
        ];
    }

    private static List<Field> Comparisons(ISettings s)
    {
        var fields = new List<Field> { new Section { Label = "Generated comparisons" } };
        foreach (string name in s.ComparisonGeneratorStates.Keys.ToList())
        {
            fields.Add(new Toggle { Label = name, Get = () => s.ComparisonGeneratorStates[name], Set = v => s.ComparisonGeneratorStates[name] = v });
            if (name == SegmentPercentileComparisonGenerator.ComparisonName && s.ComparisonGeneratorStates[name])
            {
                fields.Add(new Number { Label = "Percentile", Indent = 1, Max = 100, Decimals = 1, Get = () => s.SegmentPercentile, Set = v => s.SegmentPercentile = v });
            }

            if (name == HCPComparisonGenerator.ComparisonName && s.ComparisonGeneratorStates[name])
            {
                fields.Add(new Number { Label = "Recent runs to consider", Indent = 1, Min = 1, Max = 1000, Get = () => s.HcpHistorySize, Set = v => s.HcpHistorySize = (int)v });
                fields.Add(new Number { Label = "Best runs to average", Indent = 1, Min = 1, Max = 1000, Get = () => s.HcpNBestRuns, Set = v => s.HcpNBestRuns = (int)v });
            }
        }

        fields.Add(new Section { Label = "Sum of Best" });
        fields.Add(new Toggle { Label = "Simple Sum of Best Calculation", Help = "Adds up the best segments, without looking for faster combinations in the history.", Get = () => s.SimpleSumOfBest, Set = v => s.SimpleSumOfBest = v });
        return fields;
    }

    private static List<Field> General(Session session)
    {
        ISettings s = session.Settings;
        List<AppLanguage> languages = [.. UiTextCatalog.Languages];
        return
        [
            new Section { Label = "Timer" },
            new Toggle { Label = "Warn On Reset If Better Times", Get = () => s.WarnOnReset, Set = v => s.WarnOnReset = v },
            new Number { Label = "Refresh Rate", Unit = " Hz", Min = 5, Max = 240, Step = 5, Get = () => s.RefreshRate, Set = v => s.RefreshRate = (int)v },
            new Section { Label = "Server" },
            new Number { Label = "Port", Help = "Lets other programs control the timer. Start it with Control › TCP Server.", Min = 1, Max = 65535, Get = () => s.ServerPort, Set = v => s.ServerPort = (int)v },
            Choice.Of("On startup", () => s.ServerStartup, v => s.ServerStartup = v, (ServerStartupType.Off, "Off"), (ServerStartupType.PreviousState, "As when it was closed"), (ServerStartupType.TCP, "Start TCP"), (ServerStartupType.Websocket, "Start WebSocket")),
            new Section { Label = "Language" },
            new Choice
            {
                Label = "Language of components",
                Options = () => ["Automatic", .. languages.Select(x => x.DisplayName)],
                Get = () => LanguageResolver.IsAuto(s.UILanguage) ? 0 : 1 + languages.FindIndex(x => x.Code == LanguageResolver.Resolve(s.UILanguage).Code),
                Set = i => { s.UILanguage = i == 0 ? LanguageResolver.AutoLanguageValue : LanguageResolver.ToSettingValue(languages[i - 1]); LanguageResolver.SetCurrentLanguageSetting(s.UILanguage); }
            },
            new Section { Label = "Files" },
            new Info { Label = "Settings", Value = () => session.Folder }
        ];
    }

    private static List<Field> Accounts(App app) =>
    [
        new Section { Label = "Accounts" },
        new Info { Label = "Tokens for sharing are kept in" },
        new Info { Label = CredentialManager.StorePath },
        new Info { Label = "Only your user can read that file, but it isn't encrypted." },
        new ActionField
        {
            Label = "Log Out Of All Accounts",
            Dangerous = true,
            Enabled = WebCredentials.AnyCredentialsExist(),
            Run = _ =>
            {
                WebCredentials.DeleteAllCredentials();
                Twitch.Instance.ClearAccessToken();
                SpeedrunCom.ClearAccessToken();
                app.Toast("You have been logged out.");
            }
        }
    ];
}
