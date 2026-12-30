using LiveSplit.Localization;
using LiveSplit.View;
using System;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace LiveSplitLinux.Tests;

internal static class Program
{
    // The originals may be read-only, as they are in the Nix store.
    private static void Copy(string from, string to) => File.WriteAllBytes(to, File.ReadAllBytes(from));

    private static int Main(string[] args)
    {
        string root = Path.GetFullPath(args.Length > 0 ? args[0] : ".");
        string shots = Environment.GetEnvironmentVariable("LIVESPLIT_TEST_SHOTS") is { Length: > 0 } dir ? dir : Path.Combine(root, "artifacts", "linux", "screenshots");
        Directory.CreateDirectory(shots);
        string work = Directory.CreateTempSubdirectory("livesplit-tests").FullName;
        Environment.CurrentDirectory = work;
        try
        {
            UiTextCatalog.Initialize(AppContext.BaseDirectory);
            string splits = Path.Combine(work, "test.lss"), layout = Path.Combine(work, "test.lsl");
            string data = Environment.GetEnvironmentVariable("LIVESPLIT_TEST_DATA") is { Length: > 0 } other ? other : Path.Combine(root, "linux", "tests", "data");
            Copy(Directory.GetFiles(data, "*.lss").Single(), splits);
            Copy(Directory.GetFiles(data, "*.lsl").Single(), layout);
            var driver = new Driver(new TimerForm(splits, layout, work), shots);
            Scenario.Run(driver, splits, layout, data, args.Length > 1 ? args[1] : "");
            Automation.OnFrame(driver.Frame);
            Application.Run(driver.Form);
            Console.WriteLine($"{driver.Checks} checks, {driver.Failures.Count} failures ({Automation.Renderer})");
            return driver.Failures.Count == 0 ? 0 : 1;
        }
        finally
        {
            Environment.CurrentDirectory = "/";   // a download may still be running, and would save here
            Directory.Delete(work, true);
        }
    }
}
