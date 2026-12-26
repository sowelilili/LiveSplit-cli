using LiveSplit.Localization;
using LiveSplit.Model;
using LiveSplit.Options;
using LiveSplit.Compat;
using LiveSplit.Tui.Rendering;
using LiveSplit.Tui.Screens;
using LiveSplit.Tui.Terminal;
using LiveSplit.Tui.Ui;
using LiveSplit.Web.Share;
using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace LiveSplit.Tui;

public static class Program
{
    private const string Usage = """
        LiveSplit in your terminal.

        Usage: livesplit-tui [options] [splits.lss] [layout.lsl]

          -s, --splits <file>      Splits to open. By default, the ones used last.
          -l, --layout <file>      Layout to open. By default, the one used last.
              --config <folder>    Where settings are kept. By default ~/.config/LiveSplit.
              --insights           Show the insights next to the timer.
              --no-status          Hide the status line at the bottom.
              --theme <name>       native or classic. By default, the one chosen last.
              --screenshot <file>  Save a picture of the timer and exit.
              --size <WxH>         Columns and rows for --screenshot.
          -h, --help               Show this help.
        """;

    public static int Main(string[] args)
    {
        string splits = null, layout = null, screenshot = null;
        string config = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData, Environment.SpecialFolderOption.DoNotVerify), "LiveSplit");
        bool insights = false, status = true;
        bool? native = null;
        var size = new System.Drawing.Size(80, 32);

        for (int i = 0; i < args.Length; i++)
        {
            string Next() => ++i < args.Length ? args[i] : throw new ArgumentException($"{args[i - 1]} needs a value.");
            try
            {
                switch (args[i])
                {
                    case "-h" or "--help":
                        Console.WriteLine(Usage);
                        return 0;
                    case "-s" or "--splits": splits = Path.GetFullPath(Next()); break;
                    case "-l" or "--layout": layout = Path.GetFullPath(Next()); break;
                    case "--config": config = Path.GetFullPath(Next()); break;
                    case "--insights": insights = true; break;
                    case "--no-status": status = false; break;
                    case "--theme":
                        native = Next().ToLowerInvariant() switch
                        {
                            "native" => true,
                            "classic" => false,
                            var other => throw new ArgumentException($"There is no theme called {other}, only native and classic.")
                        };
                        break;
                    case "--screenshot": screenshot = Path.GetFullPath(Next()); break;
                    case "--size":
                        int[] parts = [.. Next().Split('x').Select(int.Parse)];
                        size = new System.Drawing.Size(parts[0], parts[1]);
                        break;
                    case var option when option.StartsWith('-'):
                        throw new ArgumentException($"Unknown option {option}.");
                    case var file when file.EndsWith(".lsl", StringComparison.OrdinalIgnoreCase): layout = Path.GetFullPath(file); break;
                    case var file: splits = Path.GetFullPath(file); break;
                }
            }
            catch (Exception ex) when (ex is ArgumentException or FormatException or IndexOutOfRangeException)
            {
                Console.Error.WriteLine($"{ex.Message}\nTry livesplit-tui --help.");
                return 2;
            }
        }

        foreach (string file in new[] { splits, layout }.Where(x => x != null && !File.Exists(x)))
        {
            Console.Error.WriteLine($"{file} doesn't exist.");
            return 1;
        }

        if (screenshot == null && !TerminalDevice.IsAvailable)
        {
            Console.Error.WriteLine(OperatingSystem.IsWindows()
                ? "This is for Linux and macOS. On Windows, use the regular LiveSplit."
                : "LiveSplit needs a terminal to run in.");
            return 1;
        }

        // Files must look the same no matter where they are saved.
        CultureInfo.DefaultThreadCurrentCulture = CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        Web.CredentialManager.StorePath = Path.Combine(config, "credentials.json");
        UiTextCatalog.Initialize(AppContext.BaseDirectory);
        Log.OpenFile(Path.Combine(config, "livesplit.log"));

        using var app = new App();
        UiHost.Current = app;
        SpeedrunCom.Authenticator = new SpeedrunComLogin(app);

        if (screenshot != null)
        {
            using var session = new Session(app, config, splits, layout, offline: true);
            app.ScreenSize = size;
            var screen = new TimerScreen(session) { ShowInsights = insights, ShowStatus = status };
            app.Main = screen;
            if ((native ?? TuiSettings.Load(config).Native) && !screen.UseTheme(true, out string problem))
            {
                Console.Error.WriteLine(problem);
            }

            // Everything that moves should have arrived.
            screen.Native?.SetStep(1);
            app.Compose();
            app.Compose();
            ScreenshotRenderer.Render(app.Compose()).Save(screenshot);
            return 0;
        }

        return RunInteractive(app, config, splits, layout, insights, status, native);
    }

    private static int RunInteractive(App app, string config, string splits, string layout, bool insights, bool status, bool? native)
    {
        app.Attach();
        Exception crash = null;
        try
        {
            using var session = new Session(app, config, splits, layout);
            var screen = new TimerScreen(session) { ShowInsights = insights, ShowStatus = status };
            app.Main = screen;
            if ((native ?? TuiSettings.Load(config).Native) && !screen.UseTheme(true, out string problem))
            {
                app.Toast(problem, Theme.Warning);
            }

            session.TakeScreenshot = () =>
            {
                if (screen.Native != null)
                {
                    var all = new Canvas(app.ScreenSize.Width, app.ScreenSize.Height);
                    screen.DrawNative(all, null);
                    return ScreenshotRenderer.Render(all);
                }

                System.Drawing.Rectangle area = screen.LayoutArea(app.ScreenSize);
                var canvas = new Canvas(area.Width, area.Height);
                new LayoutView().Draw(canvas, session.Layout, session.State);
                return ScreenshotRenderer.Render(canvas);
            };

            // Smooth while time is running, and next to no work otherwise.
            app.FrameInterval = () =>
            {
                double interval = session.State.CurrentPhase == TimerPhase.Running ? 1000.0 / Math.Clamp(session.Settings.RefreshRate, 5, 240) : 100;
                return screen.Native?.Moving == true ? Math.Min(interval, 16) : interval;
            };
            app.Tick = () =>
            {
                Form.ActiveForm = app.Focused ? session.State.Form : null;
                string name = session.State.Run.GetExtendedName();
                app.Device.SetTitle(name.Length > 0 ? $"{name} — LiveSplit" : "LiveSplit");
            };

            // Closing the terminal or stopping the process must not lose a run.
            void Rescue(PosixSignalContext context)
            {
                context.Cancel = true;
                app.Post(() =>
                {
                    SaveRecovery(session);
                    app.Handle(null);
                });
            }

            using var hangup = PosixSignalRegistration.Create(PosixSignal.SIGHUP, Rescue);
            using var terminate = PosixSignalRegistration.Create(PosixSignal.SIGTERM, Rescue);
            app.Run();
            if (app.TerminalLost)
            {
                SaveRecovery(session);
            }

            session.SaveSettings();
        }
        catch (Exception ex)
        {
            Log.Error(ex);
            crash = ex;
        }

        app.Dispose();
        if (crash != null)
        {
            Console.Error.WriteLine($"LiveSplit crashed: {crash.Message}\nThe details are in {Path.Combine(config, "livesplit.log")}.");
            return 1;
        }

        return 0;
    }

    /// <summary>Unsaved splits go to a separate file, as there's nobody to ask whether they should be kept.</summary>
    private static void SaveRecovery(Session session)
    {
        if (session.State.Run.HasChanged && !session.InTimerOnlyMode)
        {
            string file = Path.Combine(session.Folder, $"Recovered {DateTime.Now:yyyy-MM-dd HH-mm-ss}.lss");
            session.SaveCopy(file);
            Log.Warning($"LiveSplit was stopped with unsaved splits. They are in \"{file}\".");
        }
    }
}
