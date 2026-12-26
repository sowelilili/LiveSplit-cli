using LiveSplit.Tui.Ui;
using System;
using System.Windows.Forms;
using Xunit;

namespace LiveSplit.Tui.Tests;

/// <summary>Every window in the native look.</summary>
public class NativeGallery
{
    [Theory]
    [InlineData(120, 40)]
    [InlineData(80, 24)]
    public void EveryScreenCanBeShown(int width, int height)
    {
        string splits = Environment.GetEnvironmentVariable("LIVESPLIT_SPLITS") is { Length: > 0 } file ? file : TestData.Save(TestData.CreateRun());
        using var h = new Harness(splits, width: width, height: height);
        if (!h.Screen.UseTheme(true, out _))
        {
            return;
        }

        h.Screen.Native.SetStep(1);
        string prefix = $"n{width}-";
        Gallery.Walk(h, prefix);

        // What the walk doesn't come by.
        void Shown(string name, Action open)
        {
            h.Then(_ => { h.Picture(prefix + name); h.Press("Esc"); });
            open();
        }

        Shown("20-share", () => Screens.ShareScreen.Open(h.App, h.Session));
        Shown("21-confirm", () => h.App.Ask("Your splits have been updated but not yet saved.\nDo you want to save your splits now?", "Save Splits?", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question));
        Shown("22-error", () => h.App.Error("The run could not be shared.\n\nThe server is taking a break."));
        Shown("23-prompt", () => h.App.Prompt("Open Splits from URL", "Address:", "https://example.com/run.lss"));
        Shown("24-pick", () => h.App.Pick("Comparison", ["Personal Best", "Best Segments", "Average Segments", "Median Segments", "Latest Run"], 2));
        Shown("25-hotkey", () => h.App.ShowModal(new HotkeyWindow("Start / Split")));
        Shown("26-wait", () => h.App.ShowModal(new WaitWindow("Checking the run…")));
        Shown("27-about", () => Screens.HelpScreen.About(h.App));
        Shown("28-log", () => Screens.LogScreen.Open(h.App));
        h.App.Toast("Global hotkeys are on.");
        h.App.Toast("That file doesn't exist.", Theme.Bad);
        h.Picture(prefix + "29-toasts");
    }
}
