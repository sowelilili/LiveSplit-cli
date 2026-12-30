using LiveSplit.Localization;
using LiveSplit.View;
using LiveSplitLinux;
using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Pipes;
using System.Windows.Forms;

namespace LiveSplit;

internal static class Program
{
    private const string Usage = """
        Usage: livesplit [options]

          -s FILE            open these splits
          -l FILE            open this layout
          --config DIR       where settings.cfg is kept (default: $XDG_CONFIG_HOME/LiveSplit)
          --command TEXT     send a LiveSplit Server command to the running instance and print the reply,
                             for example: --command startorsplit
          --size WxH         window size to use with --render
          --render FILE      draw the layout once, write it to a PNG file and exit
          --game-time        start with Game Time instead of Real Time
          --help             show this text
        """;

    [STAThread]
    private static int Main(string[] args)
    {
        string splitsPath = null, layoutPath = null, config = null, render = null;
        bool gameTime = false;
        System.Drawing.Size? size = null;
        for (int i = 0; i < args.Length; i++)
        {
            string Next()
            {
                if (i + 1 >= args.Length)
                {
                    Console.Error.WriteLine($"{args[i]} needs a value.");
                    Environment.Exit(2);
                }

                return args[++i];
            }

            switch (args[i])
            {
                case "-s": splitsPath = Path.GetFullPath(Next()); break;
                case "-l": layoutPath = Path.GetFullPath(Next()); break;
                case "--config": config = Path.GetFullPath(Next()); break;
                case "--render": render = Path.GetFullPath(Next()); break;
                case "--size": string[] wh = Next().Split('x'); size = new System.Drawing.Size(int.Parse(wh[0], CultureInfo.InvariantCulture), int.Parse(wh[1], CultureInfo.InvariantCulture)); break;
                case "--game-time": gameTime = true; break;
                case "--command": return SendCommand(Next());
                case "-h" or "--help": Console.WriteLine(Usage); return 0;
                default:
                    // Files opened from a file manager.
                    if (File.Exists(args[i]) && args[i].EndsWith(".lsl", StringComparison.OrdinalIgnoreCase))
                    {
                        layoutPath = Path.GetFullPath(args[i]);
                    }
                    else if (File.Exists(args[i]))
                    {
                        splitsPath = Path.GetFullPath(args[i]);
                    }
                    else
                    {
                        Console.Error.WriteLine($"Unknown option {args[i]}\n\n{Usage}");
                        return 2;
                    }

                    break;
            }
        }

        // Rendering must neither depend on nor change the user's settings.
        string temporary = render != null && config == null ? Directory.CreateTempSubdirectory("livesplit-render").FullName : null;
        config ??= temporary ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData, Environment.SpecialFolderOption.Create), "LiveSplit");
        Directory.CreateDirectory(config);
        Environment.CurrentDirectory = config;
        Trace.Listeners.Add(new ConsoleTraceListener(true) { Filter = new EventTypeFilter(SourceLevels.Warning) });

        try
        {
            UiTextCatalog.Initialize(AppContext.BaseDirectory);
            Application.EnableVisualStyles();
            Application.ThreadException += (_, e) => Options.Log.Error(e.Exception);
            var form = new TimerForm(splitsPath, layoutPath, config);
            if (gameTime)
            {
                form.CurrentState.CurrentTimingMethod = Model.TimingMethod.GameTime;
            }

            if (render != null)
            {
                RenderTo(form, render, size);
            }

            Application.Run(form);
            return 0;
        }
#if !DEBUG
        catch (Exception e) when (render == null)
        {
            Options.Log.Error(e);
            MessageBox.Show(
                string.Format(CultureInfo.CurrentCulture, UiLocalizer.TranslateKey(LocalizationKeys.CrashReason, "LiveSplit has crashed due to the following reason:\n\n{0}"), e.Message),
                UiLocalizer.TranslateKey(LocalizationKeys.Error, "Error"), MessageBoxButtons.OK, MessageBoxIcon.Error);
            return 1;
        }
#endif
        finally
        {
            if (temporary != null)
            {
                Directory.Delete(temporary, true);
            }
        }
    }

    private static void RenderTo(TimerForm form, string path, System.Drawing.Size? size)
    {
        // Component sizes settle over the first few frames.
        int frames = 0;
        Automation.OnFrame(() =>
        {
            form.Invalidate();
            if (frames == 15 && size.HasValue)
            {
                form.Size = size.Value;
            }

            if (++frames != 40)
            {
                return;
            }

            Automation.Capture(form).Save(path);
            Console.Error.WriteLine($"{form.Width}x{form.Height} {Automation.VideoDriver}: {Automation.Renderer}");
            Automation.Exit();
        });
    }

    private static int SendCommand(string command)
    {
        try
        {
            using var pipe = new NamedPipeClientStream(".", "LiveSplit", PipeDirection.InOut);
            pipe.Connect(1000);
            using var writer = new StreamWriter(pipe, leaveOpen: true) { AutoFlush = true };
            writer.WriteLine(command);
            if (command.StartsWith("get", StringComparison.OrdinalIgnoreCase) || command.StartsWith("ping", StringComparison.OrdinalIgnoreCase))
            {
                using var reader = new StreamReader(pipe, leaveOpen: true);
                // A LiveSplit that is busy, for example asking whether to save, does not answer.
                System.Threading.Tasks.Task<string> reply = reader.ReadLineAsync();
                if (!reply.Wait(5000))
                {
                    Console.Error.WriteLine("LiveSplit did not answer.");
                    Environment.Exit(1);
                }

                Console.WriteLine(reply.Result);
            }

            return 0;
        }
        catch (Exception e) when (e is TimeoutException or IOException)
        {
            Console.Error.WriteLine("LiveSplit is not running.");
            return 1;
        }
    }
}
