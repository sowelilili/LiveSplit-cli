using LiveSplit.Localization;
using LiveSplit.Model;
using LiveSplit.Model.Comparisons;
using LiveSplit.Model.Input;
using LiveSplit.Model.RunSavers;
using LiveSplit.Options;
using LiveSplit.Options.SettingsFactories;
using LiveSplit.Options.SettingsSavers;
using LiveSplit.Server;
using LiveSplit.Tui.Ui;
using LiveSplit.UI;
using LiveSplit.UI.Components;
using LiveSplit.UI.LayoutFactories;
using LiveSplit.UI.LayoutSavers;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Windows.Forms;

namespace LiveSplit.Tui;

/// <summary>
/// Everything LiveSplit's main window does apart from drawing: it owns the state, loads and saves files, and reacts to
/// hotkeys. The behavior follows TimerForm.cs, which can't be used here as it is a window.
/// </summary>
public sealed class Session : IDisposable
{
    public const string SettingsFile = "settings.cfg";

    private readonly App app;
    private readonly IComparisonGeneratorsFactory generatorsFactory = new StandardComparisonGeneratorsFactory();
    private readonly XMLRunSaver runSaver = new();
    private readonly XMLLayoutSaver layoutSaver = new();
    private readonly Dictionary<AutoSplitter, AutoSplitter> wasmVariants = [];
    private bool resetMessageShown;

    public LiveSplitState State { get; }
    public ITimerModel Model { get; }
    public ISettings Settings { get; set; }
    public ILayout Layout { get; private set; }
    public CompositeHook Hook { get; }
    public CommandServer Server { get; }
    public bool InTimerOnlyMode { get; private set; }
    public string Folder { get; }

    /// <summary>Used when sharing and by the server.</summary>
    public Func<Image> TakeScreenshot { get; set; } = () => null;

    public event Action LayoutChanged;

    static Session()
    {
        // The backend looks up games with blocking requests. Those must not take the threads away that auto splitters
        // tick on, which happens quickly as new ones are only added slowly beyond the minimum.
        System.Threading.ThreadPool.GetMinThreads(out int workers, out int completion);
        System.Threading.ThreadPool.SetMinThreads(Math.Max(workers, 64), completion);
    }

    public Session(App app, string folder, string splitsPath = null, string layoutPath = null, bool offline = false)
    {
        this.app = app;
        Folder = folder;
        Directory.CreateDirectory(Path.Combine(folder, ComponentManager.PATH_COMPONENTS));
        ComponentManager.BasePath = folder;

        // The list of auto splitters is stored relative to the current directory.
        Environment.CurrentDirectory = folder;

        LoadSettings();
        State = new LiveSplitState(null, new Form { Text = "LiveSplit" }, null, null, Settings);
        Model = new DoubleTapPrevention(new TimerModel());
        State.CurrentHotkeyProfile = Settings.HotkeyProfiles.First().Key;

        IRun run = null;
        string path = splitsPath ?? (Settings.RecentSplits.Count > 0 ? Settings.RecentSplits[^1].Path : null);
        if (!string.IsNullOrEmpty(path))
        {
            try
            {
                ApplyRecentState(path);
                run = LoadRun(path);
            }
            catch (Exception ex)
            {
                Log.Error(ex);
                app.Toast($"{Path.GetFileName(path)} could not be opened: {ex.Message}", Theme.Bad);
            }
        }

        InTimerOnlyMode = run == null;
        run ??= EmptyRun();
        run.FixSplits();
        State.Run = run;

        string layout = layoutPath ?? (Settings.RecentLayouts.Count > 0 ? Settings.RecentLayouts[^1] : null);
        ILayout loaded = null;
        try
        {
            loaded = string.IsNullOrEmpty(layout) ? null : LoadLayout(layout);
        }
        catch (Exception ex)
        {
            Log.Error(ex);
            app.Toast($"{Path.GetFileName(layout)} could not be opened: {ex.Message}", Theme.Bad);
        }

        SetLayout(loaded ?? (InTimerOnlyMode ? TimerOnlyLayout() : DefaultLayout()));

        SwitchComparisonGenerators();
        SwitchComparison(Settings.LastComparison);
        Model.CurrentState = State;
        State.OnReset += OnReset;

        Hook = new CompositeHook(false);
        Hook.KeyOrButtonPressed += OnHotkey;
        HotkeyWindow.GamepadHook = Hook;
        RegisterHotkeys();

        // Commands arrive on other threads.
        T OnUi<T>(Func<T> action)
        {
            T result = default;
            app.Send(() => result = action());
            return result;
        }

        Server = new CommandServer(State, RegisterHotkeys,
            () => OnUi(() => TakeScreenshot()),
            quiet => OnUi(() => SaveLayout(quiet)),
            (askForPb, quiet) => OnUi(() => SaveSplits(askForPb, quiet)),
            (path, quiet) => OnUi(() => OpenLayout(path, quiet)),
            (path, quiet) => OnUi(() => OpenSplits(path, quiet)));
        if (!offline)
        {
            StartServer();
            RefreshAutoSplitters();
        }
    }

    // ---- Settings ----

    private void LoadSettings()
    {
        string path = Path.Combine(Folder, SettingsFile);
        try
        {
            if (File.Exists(path))
            {
                using FileStream stream = File.OpenRead(path);
                Settings = new XMLSettingsFactory(stream).Create();
            }
        }
        catch (Exception ex)
        {
            Log.Error(ex);
            app.Toast($"The settings could not be read: {ex.Message}", Theme.Bad);
            // Don't silently replace something that may still be repaired.
            File.Copy(path, path + ".broken", true);
        }

        Settings ??= new StandardSettingsFactory().Create();
        LanguageResolver.SetCurrentLanguageSetting(Settings.UILanguage);
    }

    public bool SaveSettings()
    {
        try
        {
            Settings.LastComparison = State.CurrentComparison;
            RememberSplits();
            using var memory = new MemoryStream();
            new XMLSettingsSaver().Save(Settings, memory);
            WriteFile(Path.Combine(Folder, SettingsFile), memory);
            return true;
        }
        catch (Exception ex)
        {
            Log.Error(ex);
            app.Error($"Settings could not be saved!\n{ex.Message}");
            return false;
        }
    }

    /// <summary>Writes next to the target first, so an error halfway through never destroys years of history.</summary>
    private static void WriteFile(string path, MemoryStream content)
    {
        path = File.Exists(path) ? File.ResolveLinkTarget(path, true)?.FullName ?? path : path;
        string temporary = path + ".tmp";
        using (FileStream stream = File.Create(temporary))
        {
            stream.Write(content.GetBuffer(), 0, (int)content.Length);
            stream.Flush(true);
        }

        if (File.Exists(path) && !OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(temporary, File.GetUnixFileMode(path));
        }

        File.Move(temporary, path, true);
    }

    // ---- Hotkeys ----

    public HotkeyProfile Profile => Settings.HotkeyProfiles[State.CurrentHotkeyProfile];

    public void RegisterHotkeys()
    {
        if (!app.IsUiThread)
        {
            app.Post(RegisterHotkeys);
            return;
        }

        Settings.RegisterHotkeys(Hook, State.CurrentHotkeyProfile);
        if (Profile.GlobalHotkeysEnabled)
        {
            EvdevKeyboard.Start();
        }
    }

    /// <summary>Reports why global hotkeys don't work, if they don't.</summary>
    public string HotkeyProblem => Profile.GlobalHotkeysEnabled && EvdevKeyboard.DeviceCount == 0 ? EvdevKeyboard.Problem : null;

    public void ToggleGlobalHotkeys()
    {
        Profile.GlobalHotkeysEnabled = !Profile.GlobalHotkeysEnabled;
        RegisterHotkeys();
        app.Toast(HotkeyProblem ?? $"Global hotkeys are {(Profile.GlobalHotkeysEnabled ? "on" : "off")}.", HotkeyProblem != null ? Theme.Warning : null);
    }

    private void OnHotkey(object sender, KeyOrButton e)
    {
        if (!app.IsUiThread)
        {
            app.Post(() => OnHotkey(sender, e));
            return;
        }

        HotkeyProfile profile = Profile;
        if ((app.Focused || profile.GlobalHotkeysEnabled) && !app.IsInDialog)
        {
            if (profile.SplitKey == e)
            {
                Delayed(profile.HotkeyDelay, StartOrSplit);
            }
            else if (profile.UndoKey == e)
            {
                Model.UndoSplit();
            }
            else if (profile.SkipKey == e)
            {
                Model.SkipSplit();
            }
            else if (profile.ResetKey == e)
            {
                Reset();
            }
            else if (profile.PauseKey == e)
            {
                Delayed(profile.HotkeyDelay, Model.Pause);
            }
            else if (profile.SwitchComparisonPrevious == e)
            {
                Model.SwitchComparisonPrevious();
            }
            else if (profile.SwitchComparisonNext == e)
            {
                Model.SwitchComparisonNext();
            }
        }

        if (profile.ToggleGlobalHotkeys == e)
        {
            ToggleGlobalHotkeys();
        }
    }

    private void Delayed(float seconds, Action action)
    {
        if (seconds <= 0)
        {
            action();
            return;
        }

        System.Threading.Tasks.Task.Delay(TimeSpan.FromSeconds(seconds)).ContinueWith(_ => app.Post(action));
    }

    // ---- Timer ----

    public void StartOrSplit()
    {
        switch (State.CurrentPhase)
        {
            case TimerPhase.Running: Model.Split(); break;
            case TimerPhase.Paused: Model.Pause(); break;
            case TimerPhase.NotRunning: Model.Start(); break;
            case TimerPhase.Ended: Model.Reset(); break;
        }
    }

    public void Reset()
    {
        if (resetMessageShown || State.CurrentPhase == TimerPhase.NotRunning)
        {
            return;
        }

        DialogResult result = DialogResult.Yes;
        if (Settings.WarnOnReset && !InTimerOnlyMode && BeatsAnything())
        {
            resetMessageShown = true;
            result = app.Ask("You have beaten some of your best times.\nDo you want to update them?", "Update Times?", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
            resetMessageShown = false;
        }

        if (result != DialogResult.Cancel)
        {
            Model.Reset(result == DialogResult.Yes);
        }
    }

    private bool BeatsAnything()
    {
        TimingMethod method = State.CurrentTimingMethod;
        TimeSpan? final = State.Run[^1].SplitTime[method], pb = State.Run[^1].PersonalBestSplitTime[method];
        return Enumerable.Range(0, State.Run.Count).Any(i => LiveSplitStateHelper.CheckBestSegment(State, i, method))
            || (final != null && pb == null) || final < pb;
    }

    private void OnReset(object sender, TimerPhase e)
    {
        RegenerateComparisons();
        app.Post(() =>
        {
            if (InTimerOnlyMode && State.CurrentPhase == TimerPhase.NotRunning)
            {
                IRun run = EmptyRun();
                run.Offset = State.Run.Offset;
                SetRun(run);
            }

            ActivateAutoSplitter();
        });
    }

    // ---- Comparisons ----

    public void RegenerateComparisons()
    {
        foreach (IComparisonGenerator generator in State.Run.ComparisonGenerators)
        {
            generator.Generate(Settings);
        }
    }

    public void SwitchComparisonGenerators()
    {
        foreach (IComparisonGenerator generator in new StandardComparisonGeneratorsFactory().GetAllGenerators(State.Run))
        {
            if (State.Run.ComparisonGenerators.FirstOrDefault(x => x.Name == generator.Name) is { } existing)
            {
                State.Run.ComparisonGenerators.Remove(existing);
            }

            if (Settings.ComparisonGeneratorStates[generator.Name])
            {
                State.Run.ComparisonGenerators.Add(generator);
            }
        }

        SwitchComparison(State.CurrentComparison);
        RegenerateComparisons();
    }

    public void SwitchComparison(string name) => State.CurrentComparison = State.Run.Comparisons.Contains(name) ? name : Run.PersonalBestComparisonName;

    // ---- Splits ----

    private IRun EmptyRun()
    {
        var run = new Run(generatorsFactory) { GameName = "", CategoryName = "" };
        run.AddSegment("");
        return run;
    }

    /// <summary>Opens a file without making it the current run.</summary>
    public IRun ReadRun(Stream stream, string path) => SplitsReader.Read(stream, path, generatorsFactory);

    private IRun LoadRun(string path)
    {
        using FileStream stream = File.OpenRead(path);
        IRun run = ReadRun(stream, path);
        Settings.AddToRecentSplits(path, run, State.CurrentTimingMethod, State.CurrentHotkeyProfile);
        return run;
    }

    private void ApplyRecentState(string path)
    {
        RecentSplitsFile recent = Settings.RecentSplits.LastOrDefault(x => x.Path == path);
        if (recent.Path == null)
        {
            return;
        }

        State.CurrentTimingMethod = recent.LastTimingMethod;
        if (Settings.HotkeyProfiles.ContainsKey(recent.LastHotkeyProfile ?? ""))
        {
            State.CurrentHotkeyProfile = recent.LastHotkeyProfile;
            if (Hook != null)
            {
                RegisterHotkeys();
            }
        }
    }

    private void RememberSplits()
    {
        if (State.Run.FilePath is { } path && Settings.RecentSplits.Any(x => x.Path == path))
        {
            Settings.AddToRecentSplits(path, State.Run, State.CurrentTimingMethod, State.CurrentHotkeyProfile);
        }
    }

    public void SetRun(IRun run)
    {
        run.ComparisonGenerators = [.. State.Run.ComparisonGenerators];
        foreach (IComparisonGenerator generator in run.ComparisonGenerators)
        {
            generator.Run = run;
        }

        run.FixSplits();
        State.Run.AutoSplitter?.DetachFromRun();
        State.Run = run;
        RegenerateComparisons();
        SwitchComparison(State.CurrentComparison);
        RefreshAutoSplitters();
        app.Invalidate();

        if (run.LayoutPath == "?default")
        {
            LoadDefaultLayout();
        }
        else if (!string.IsNullOrEmpty(run.LayoutPath) && Layout.FilePath != run.LayoutPath && File.Exists(run.LayoutPath))
        {
            OpenLayout(run.LayoutPath);
        }
    }

    /// <summary>The run and the layout stop being placeholders as soon as there are actual splits.</summary>
    public void LeaveTimerOnlyMode()
    {
        if (InTimerOnlyMode)
        {
            InTimerOnlyMode = false;
            if (IsTimerOnly(Layout) && Layout.FilePath == null)
            {
                string last = Settings.RecentLayouts.LastOrDefault(File.Exists);
                if (last == null || !OpenLayout(last, quiet: true))
                {
                    SetLayout(DefaultLayout());
                    Settings.AddToRecentLayouts("");
                }
            }
        }
    }

    public bool OpenSplits(string path, bool quiet = false, Action<IRun> prepare = null)
    {
        try
        {
            if (quiet)
            {
                Model.Reset();
            }
            else if (!ConfirmSplitsSaved())
            {
                return false;
            }

            RememberSplits();
            IRun run;
            using (FileStream stream = File.OpenRead(path))
            {
                run = ReadRun(stream, path);
            }

            prepare?.Invoke(run);
            ApplyRecentState(path);
            Settings.AddToRecentSplits(path, run, State.CurrentTimingMethod, State.CurrentHotkeyProfile);
            LeaveTimerOnlyMode();
            SetRun(run);
            State.CallRunManuallyModified();
            return true;
        }
        catch (Exception ex)
        {
            Log.Error(ex);
            if (!quiet)
            {
                app.Error($"The selected file was not recognized as a splits file.\n\n{ex.Message}");
            }

            return false;
        }
    }

    public void OpenSplits()
    {
        using var dialog = new OpenFileDialog { Title = "Open Splits", Filter = "LiveSplit Splits (*.lss)|*.lss|All files (*.*)|*.*", InitialDirectory = RecentFolder(Settings.RecentSplits.Select(x => x.Path)) };
        if (dialog.ShowDialog() == DialogResult.OK)
        {
            OpenSplits(dialog.FileName);
        }
    }

    private static string RecentFolder(IEnumerable<string> paths) => paths.LastOrDefault(x => !string.IsNullOrEmpty(x)) is { } path ? Path.GetDirectoryName(path) : "";

    /// <summary>Makes an unsaved run the current one, like something downloaded.</summary>
    public void UseRun(IRun run)
    {
        if (ConfirmSplitsSaved())
        {
            LeaveTimerOnlyMode();
            run.HasChanged = true;
            SetRun(run);
            State.CallRunManuallyModified();
        }
    }

    private MemoryStream Download(string url) => app.Wait("Downloading…", () =>
    {
        using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("LiveSplit");
        return new MemoryStream(client.GetByteArrayAsync(url).GetAwaiter().GetResult());
    });

    public void OpenSplitsFromUrl()
    {
        if (app.Prompt("Open Splits from URL", "URL:") is { Length: > 0 } url && Try(() => ReadRun(Download(url), ""), "The splits could not be opened.") is { } run)
        {
            UseRun(run);
        }
    }

    public T Try<T>(Func<T> action, string problem) where T : class
    {
        try
        {
            return action();
        }
        catch (OperationCanceledException)
        {
            return null;
        }
        catch (Exception ex)
        {
            Log.Error(ex);
            app.Error($"{problem}\n\n{ex.Message}");
            return null;
        }
    }

    public bool SaveSplitsAs()
    {
        using var dialog = new SaveFileDialog
        {
            Title = "Save Splits As",
            FileName = (State.Run.GetExtendedFileName() is { Length: > 0 } name ? name : "Splits") + ".lss",
            Filter = "LiveSplit Splits (*.lss)|*.lss",
            InitialDirectory = RecentFolder(Settings.RecentSplits.Select(x => x.Path))
        };
        if (dialog.ShowDialog() != DialogResult.OK)
        {
            return false;
        }

        string previous = State.Run.FilePath;
        State.Run.FilePath = dialog.FileName;
        if (SaveSplits(true))
        {
            return true;
        }

        State.Run.FilePath = previous;
        return false;
    }

    public bool SaveSplits(bool askForPb, bool quiet = false)
    {
        string path = State.Run.FilePath;
        if (path == null)
        {
            if (!quiet)
            {
                return SaveSplitsAs();
            }

            path = Path.Combine(Folder, (State.Run.GetExtendedFileName() is { Length: > 0 } name ? name : "Splits") + ".lss");
        }

        State.Run.FixSplits();
        TimingMethod method = State.CurrentTimingMethod;
        DialogResult result = DialogResult.No;
        bool notBetter = State.CurrentPhase is TimerPhase.Running or TimerPhase.Paused
            || (State.CurrentPhase == TimerPhase.Ended && State.Run[^1].PersonalBestSplitTime[method] != null && State.Run[^1].SplitTime[method] >= State.Run[^1].PersonalBestSplitTime[method]);
        if (askForPb && !quiet && notBetter)
        {
            result = app.Ask("This run did not beat your current splits. Would you like to save this run as a Personal Best?", "Save as Personal Best?", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
            if (result == DialogResult.Cancel)
            {
                return false;
            }

            if (result == DialogResult.Yes)
            {
                Model.ResetAndSetAttemptAsPB();
            }
        }

        try
        {
            IRun saved = result == DialogResult.No ? SaveCopy(path) : Write(State.Run, path);
            State.Run.HasChanged = false;
            State.Run.FilePath ??= path;
            Settings.AddToRecentSplits(path, saved, State.CurrentTimingMethod, State.CurrentHotkeyProfile);
            app.Toast($"Saved {Path.GetFileName(path)}", Theme.Good);
            return true;
        }
        catch (Exception ex)
        {
            Log.Error(ex);
            if (!quiet)
            {
                app.Error($"Splits could not be saved!\n\n{ex.Message}");
            }

            return false;
        }
    }

    private IRun Write(IRun run, string path)
    {
        using var memory = new MemoryStream();
        runSaver.Save(run, memory);
        WriteFile(path, memory);
        return run;
    }

    /// <summary>Saves the running attempt as if it ended now, but keeps it going.</summary>
    public IRun SaveCopy(string path)
    {
        var copy = (LiveSplitState)State.Clone();
        new TimerModel { CurrentState = copy }.Reset();
        return Write(copy.Run, path);
    }

    public bool ConfirmSplitsSaved()
    {
        if (!InTimerOnlyMode && State.Run.HasChanged)
        {
            DialogResult result = app.Ask("Your splits have been updated but not yet saved.\nDo you want to save your splits now?", "Save Splits?", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
            if (result == DialogResult.Cancel || (result == DialogResult.Yes && !SaveSplits(false)))
            {
                return false;
            }
        }

        Model.Reset();
        return true;
    }

    public void CloseSplits()
    {
        if (!ConfirmSplitsSaved() || (!IsTimerOnly(Layout) && !ConfirmLayoutSaved()))
        {
            return;
        }

        RememberSplits();
        InTimerOnlyMode = true;
        SetRun(EmptyRun());
        Settings.AddToRecentSplits("", null, TimingMethod.RealTime, State.CurrentHotkeyProfile);
        if (!IsTimerOnly(Layout))
        {
            ILayout layout = TimerOnlyLayout();
            layout.Settings = Layout.Settings;
            layout.Mode = Layout.Mode;
            SetLayout(layout);
            Settings.AddToRecentLayouts("");
        }
    }

    // ---- Layout ----

    private static bool IsTimerOnly(ILayout layout) => layout.Components.Count() == 1 && layout.Components.First().ComponentName == "Timer";

    private ILayout DefaultLayout()
    {
        using Stream stream = typeof(Session).Assembly.GetManifestResourceStream("DefaultLayout.lsl");
        return new XMLLayoutFactory(stream).Create(State);
    }

    private ILayout TimerOnlyLayout()
    {
        var layout = new Layout { Mode = LayoutMode.Vertical, VerticalWidth = 252, VerticalHeight = 50, HorizontalWidth = 252, HorizontalHeight = 50, Settings = new StandardLayoutSettingsFactory().Create() };
        layout.LayoutComponents.Add(ComponentManager.LoadLayoutComponent("LiveSplit.Timer.dll", State));
        return layout;
    }

    private ILayout LoadLayout(string path)
    {
        using FileStream stream = File.OpenRead(path);
        ILayout layout = new XMLLayoutFactory(stream).Create(State);
        layout.FilePath = path;
        Settings.AddToRecentLayouts(path);
        return layout;
    }

    /// <summary>Components with hotkeys of their own, like the counter, don't give them back.</summary>
    public static void Dispose(IComponent component)
    {
        Rendering.Peek.Get<CompositeHook>(Rendering.Peek.Raw(component, "Settings"), "Hook")?.UnregisterAllHotkeys();
        component.Dispose();
    }

    public void SetLayout(ILayout layout)
    {
        if (Layout != null && Layout != layout)
        {
            foreach (IComponent component in Layout.Components.Except(layout.Components))
            {
                Dispose(component);
            }

            foreach (IDeactivatableComponent component in layout.Components.Except(Layout.Components).OfType<IDeactivatableComponent>())
            {
                component.Activated = true;
            }
        }

        Layout = layout;
        State.Layout = layout;
        State.LayoutSettings = layout.Settings;
        LayoutChanged?.Invoke();
        app.Invalidate();
    }

    public bool OpenLayout(string path, bool quiet = false)
    {
        try
        {
            if (!quiet && !ConfirmLayoutSaved())
            {
                return false;
            }

            SetLayout(LoadLayout(path));
            return true;
        }
        catch (Exception ex)
        {
            Log.Error(ex);
            if (!quiet)
            {
                app.Error($"The selected file was not recognized as a layout file.\n\n{ex.Message}");
            }

            return false;
        }
    }

    public void OpenLayout()
    {
        using var dialog = new OpenFileDialog { Title = "Open Layout", Filter = "LiveSplit Layout (*.lsl)|*.lsl|All files (*.*)|*.*", InitialDirectory = RecentFolder(Settings.RecentLayouts) };
        if (dialog.ShowDialog() == DialogResult.OK)
        {
            OpenLayout(dialog.FileName);
        }
    }

    public void OpenLayoutFromUrl()
    {
        if (app.Prompt("Open Layout from URL", "URL:") is { Length: > 0 } url
            && Try(() => new XMLLayoutFactory(Download(url)).Create(State), "The layout could not be opened.") is { } layout && ConfirmLayoutSaved())
        {
            layout.HasChanged = true;
            SetLayout(layout);
        }
    }

    public void LoadDefaultLayout()
    {
        if (ConfirmLayoutSaved())
        {
            SetLayout(DefaultLayout());
            Settings.AddToRecentLayouts("");
        }
    }

    public bool SaveLayoutAs()
    {
        using var dialog = new SaveFileDialog { Title = "Save Layout As", FileName = "Layout.lsl", Filter = "LiveSplit Layout (*.lsl)|*.lsl", InitialDirectory = RecentFolder(Settings.RecentLayouts) };
        if (dialog.ShowDialog() != DialogResult.OK)
        {
            return false;
        }

        string previous = Layout.FilePath;
        Layout.FilePath = dialog.FileName;
        if (SaveLayout())
        {
            return true;
        }

        Layout.FilePath = previous;
        return false;
    }

    public bool SaveLayout(bool quiet = false)
    {
        string path = Layout.FilePath;
        if (path == null)
        {
            if (!quiet)
            {
                return SaveLayoutAs();
            }

            path = Path.Combine(Folder, "Layout.lsl");
        }

        try
        {
            using var memory = new MemoryStream();
            layoutSaver.Save(Layout, memory);
            WriteFile(path, memory);
            Layout.HasChanged = false;
            Settings.AddToRecentLayouts(path);
            app.Toast($"Saved {Path.GetFileName(path)}", Theme.Good);
            return true;
        }
        catch (Exception ex)
        {
            Log.Error(ex);
            if (!quiet)
            {
                app.Error($"Layout could not be saved!\n\n{ex.Message}");
            }

            return false;
        }
    }

    public bool ConfirmLayoutSaved()
    {
        if (!Layout.HasChanged)
        {
            return true;
        }

        DialogResult result = app.Ask("Your layout has been updated but not yet saved.\nDo you want to save your layout now?", "Save Layout?", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
        return result != DialogResult.Cancel && (result == DialogResult.No || SaveLayout());
    }

    /// <summary>A snapshot to go back to when an editor is cancelled.</summary>
    public byte[] SnapshotLayout()
    {
        using var memory = new MemoryStream();
        layoutSaver.Save(Layout, memory);
        return memory.ToArray();
    }

    public void RestoreLayout(byte[] snapshot, bool hadChanged)
    {
        ILayout layout = new XMLLayoutFactory(new MemoryStream(snapshot)).Create(State);
        layout.FilePath = Layout.FilePath;
        layout.HasChanged = hadChanged;
        SetLayout(layout);
    }

    // ---- Auto splitters ----

    private void RefreshAutoSplitters()
    {
        AutoSplitterFactory factory = AutoSplitterFactory.Instance;
        if (factory == null || app.Device == null)
        {
            return;
        }

        if (factory.NeedsRefresh)
        {
            factory.RefreshIfStaleAsync(null).ContinueWith(_ => app.Post(ActivateAutoSplitter));
        }

        ActivateAutoSplitter();
    }

    /// <summary>
    /// The auto splitter for the current game that can be used here, if there is one. Scripts (ASL) and .NET components
    /// are Windows only, but many games also have one for the auto splitting runtime.
    /// </summary>
    public AutoSplitter FindAutoSplitter(string game, out string problem)
    {
        problem = null;
        AutoSplitter splitter = AutoSplitterFactory.Instance?.Create(game);
        if (splitter == null)
        {
            return null;
        }

        if (!ComponentManager.HasAutoSplittingRuntime)
        {
            problem = "Auto splitters need the auto splitting runtime. Run src/Tui/build-native.sh to build it.";
            return null;
        }

        if (splitter.Type == AutoSplitterType.AutoSplittingRuntimeScript)
        {
            return splitter;
        }

        if (string.IsNullOrEmpty(splitter.AutoSplittingRuntime?.URL))
        {
            problem = "The auto splitter for this game only works on Windows.";
            return null;
        }

        if (!wasmVariants.TryGetValue(splitter, out AutoSplitter variant))
        {
            variant = wasmVariants[splitter] = new AutoSplitter
            {
                Description = splitter.AutoSplittingRuntime.Description ?? splitter.Description,
                Games = splitter.Games,
                URLs = [splitter.AutoSplittingRuntime.URL],
                Type = AutoSplitterType.AutoSplittingRuntimeScript,
                Website = splitter.AutoSplittingRuntime.Website ?? splitter.Website
            };
        }

        return variant;
    }

    public async void ActivateAutoSplitter()
    {
        try
        {
            IRun run = State.Run;
            if (run.AutoSplitter?.IsActivated != true)
            {
                AutoSplitter latest = FindAutoSplitter(run.GameName, out _);
                if (run.AutoSplitter != latest)
                {
                    run.AutoSplitter?.DetachFromRun();
                    run.AutoSplitter = latest;
                }
            }

            if (run.AutoSplitter is { IsActivated: false } splitter && Settings.ActiveAutoSplitters.Contains(run.GameName))
            {
                await System.Threading.Tasks.Task.Run(() => splitter.ActivateAsync(State));
                app.Invalidate();
            }
        }
        catch (Exception ex)
        {
            Log.Error(ex);
        }
    }

    // ---- Server ----

    private void StartServer()
    {
        try
        {
            Server.StartNamedPipe();
        }
        catch (Exception ex)
        {
            // Another instance is already listening.
            Log.Warning($"The named pipe is not available: {ex.Message}");
        }

        ServerStateType start = Settings.ServerStartup switch
        {
            ServerStartupType.TCP => ServerStateType.TCP,
            ServerStartupType.Websocket => ServerStateType.Websocket,
            ServerStartupType.PreviousState => Settings.ServerState,
            _ => ServerStateType.Off
        };
        if (start != ServerStateType.Off)
        {
            ToggleServer(start);
        }
    }

    public void ToggleServer(ServerStateType type)
    {
        try
        {
            bool stop = Server.ServerState == type;
            Server.StopTcp();
            Server.StopWs();
            if (!stop && type == ServerStateType.TCP)
            {
                Server.StartTcp();
            }
            else if (!stop)
            {
                Server.StartWs();
            }

            Settings.ServerState = Server.ServerState;
            app.Toast(stop ? "The server was stopped." : $"The {(type == ServerStateType.TCP ? "TCP" : "WebSocket")} server listens on port {Settings.ServerPort}.");
        }
        catch (Exception ex)
        {
            Log.Error(ex);
            app.Toast($"The server could not be started: {ex.Message}", Theme.Bad);
        }
    }

    public bool TryClose()
    {
        if (!ConfirmSplitsSaved() || !ConfirmLayoutSaved())
        {
            return false;
        }

        SaveSettings();
        return true;
    }

    public void Dispose()
    {
        foreach (IComponent component in Layout.Components)
        {
            Dispose(component);
        }

        Settings.UnregisterAllHotkeys(Hook);
        State.Run.AutoSplitter?.DetachFromRun();
        Server.StopAll();
    }
}
