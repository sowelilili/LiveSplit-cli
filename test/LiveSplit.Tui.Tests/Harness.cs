using LiveSplit.Compat;
using LiveSplit.Model;
using LiveSplit.Tui.Rendering;
using LiveSplit.Tui.Screens;
using LiveSplit.Tui.Terminal;
using LiveSplit.Tui.Ui;
using LiveSplit.UI.Components;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;

[assembly: Xunit.CollectionBehavior(DisableTestParallelization = true)]

namespace LiveSplit.Tui.Tests;

/// <summary>The whole program without a terminal: keys go in, a screen full of text comes out.</summary>
public sealed class Harness : IDisposable
{
    public App App { get; } = new();
    public Session Session { get; }
    public TimerScreen Screen { get; }
    public string Folder { get; } = Path.Combine(Path.GetTempPath(), "livesplit-tui-" + Guid.NewGuid().ToString("N"));
    public LiveSplitState State => Session.State;

    /// <summary>What to do with every window that opens, in order.</summary>
    private readonly Queue<Action<Window>> script = new();
    public List<string> OpenedWindows { get; } = [];

    static Harness()
    {
        System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.InvariantCulture;

        // Opening splits looks the game up on speedrun.com. Tests shouldn't bother anyone, so requests go nowhere.
        System.Net.WebRequest.DefaultWebProxy = new System.Net.WebProxy("127.0.0.1", 9);
        System.Net.Http.HttpClient.DefaultProxy = System.Net.WebRequest.DefaultWebProxy;
        ComponentManager.ProgramPath = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "tui", "debug"));
    }

    public Harness(string splits = null, string layout = null, int width = 100, int height = 34)
    {
        Directory.CreateDirectory(Folder);
        Web.CredentialManager.StorePath = Path.Combine(Folder, "credentials.json");
        UiHost.Current = App;
        App.ScreenSize = new Size(width, height);
        App.Autopilot = window =>
        {
            OpenedWindows.Add(window.Title);
            if (!script.TryDequeue(out Action<Window> next))
            {
                throw new InvalidOperationException($"Unexpected window \"{window.Title}\":\n{Text()}");
            }

            next(window);
            return true;
        };
        Session = new Session(App, Folder, splits, layout, offline: true);
        Screen = new TimerScreen(Session);
        App.Main = Screen;
    }

    /// <summary>Queues what happens in the next window that opens.</summary>
    public Harness Then(Action<Window> action)
    {
        script.Enqueue(action);
        return this;
    }

    public Harness Then(params string[] keys) => Then(_ => Press(keys));

    public void Press(params string[] keys)
    {
        foreach (string key in keys)
        {
            foreach (InputEvent e in Parse(key))
            {
                App.Handle(e);
                Text(); // Windows only know their size once they have been drawn.
            }
        }
    }

    public void Type(string text) => Press([.. text.Select(x => x.ToString())]);

    private static IEnumerable<InputEvent> Parse(string key) => new InputParser().Feed(Encoding.UTF8.GetBytes(key switch
    {
        "Enter" => "\r",
        "Esc" => "\x1b",
        "Tab" => "\t",
        "Up" => "\x1b[A",
        "Down" => "\x1b[B",
        "Right" => "\x1b[C",
        "Left" => "\x1b[D",
        "Delete" => "\x1b[3~",
        "Insert" => "\x1b[2~",
        "F10" => "\x1b[21~",
        "Alt+Up" => "\x1b[1;3A",
        "Alt+Down" => "\x1b[1;3B",
        _ when key.StartsWith("Ctrl+") => ((char)(key[5] - 'A' + 1)).ToString(),
        _ => key
    }), true);

    public string Text()
    {
        Canvas canvas = App.Compose();
        var text = new StringBuilder();
        for (int y = 0; y < canvas.Height; y++)
        {
            for (int x = 0; x < canvas.Width; x++)
            {
                text.Append(canvas[x, y].Glyph);
            }

            text.Append('\n');
        }

        return text.ToString();
    }

    /// <summary>Saves a picture if a folder for them is set, to look at when working on the interface.</summary>
    public void Picture(string name)
    {
        if (Environment.GetEnvironmentVariable("LIVESPLIT_PICTURES") is { Length: > 0 } folder)
        {
            Directory.CreateDirectory(folder);
            ScreenshotRenderer.Render(App.Compose()).Save(Path.Combine(folder, name + ".png"));
        }
    }

    /// <summary>Moves the start of the attempt into the past, instead of waiting.</summary>
    public void Elapse(double seconds)
    {
        TimeSpan time = TimeSpan.FromSeconds(seconds);
        State.AdjustedStartTime -= time;
        State.StartTimeWithOffset -= time;
        State.StartTime -= time;
    }

    /// <summary>Double taps are ignored for a moment, which would only slow the tests down.</summary>
    public ITimerModel Model => ((DoubleTapPrevention)Session.Model).InternalModel;

    public void Dispose()
    {
        // The colors are shared by everything, including the next test.
        Screen.UseTheme(false, out _);
        Session.Dispose();
        App.Dispose();
        Environment.CurrentDirectory = AppContext.BaseDirectory;
        Directory.Delete(Folder, true);
    }
}
