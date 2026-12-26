using System;
using System.IO;
using System.Linq;
using Xunit;

namespace LiveSplit.Tui.Tests;

/// <summary>Walks through every screen with a real file. Set LIVESPLIT_PICTURES and LIVESPLIT_SPLITS to see them.</summary>
public class Gallery
{
    [Fact]
    public void EveryScreenCanBeShown()
    {
        string splits = Environment.GetEnvironmentVariable("LIVESPLIT_SPLITS") is { Length: > 0 } file ? file : TestData.Save(TestData.CreateRun());
        using var h = new Harness(splits);
        h.Picture("01-ready");
        h.Model.Start();
        foreach (double t in new[] { 61.5, 119, 98, 84 })
        {
            if (h.State.CurrentSplitIndex < h.State.Run.Count - 1)
            {
                h.Elapse(t);
                h.Model.Split();
            }
        }

        h.Elapse(20);
        h.Picture("02-running");
        h.Screen.ShowInsights = true;
        h.Picture("03-insights");
        h.Screen.ShowInsights = false;

        h.Then(_ => { h.Picture("04-menu"); h.Press("Esc"); });
        h.Press("m");
        h.Then(_ => { h.Picture("05-help"); h.Press("Esc"); });
        h.Press("?");
        h.Then(_ =>
        {
            h.Picture("06-editor");
            h.Press("Tab");
            h.Press("Right");
            h.Picture("07-history");
            h.Press("Tab");
            h.Picture("08-run");
            h.Press("Tab");
            h.Picture("09-splitter");
            h.Press("Esc");
        });
        h.Press("e");
        h.Then(_ =>
        {
            h.Picture("10-layout");
            h.Then(_ => { h.Picture("11-layout-settings"); h.Press("Esc"); });
            h.Press("l");
            h.Then(_ => { h.Picture("12-component"); h.Press("Esc"); });
            h.Press("Down", "Enter");
            h.Then(_ => { h.Picture("13-timer-settings"); h.Press("Esc"); });
            h.Press("Down", "Enter");
            h.Press("Esc");
        });
        h.Press("l");
        h.Then(_ =>
        {
            h.Picture("14-hotkeys");
            h.Press("Tab");
            h.Picture("15-comparisons");
            h.Press("Tab");
            h.Picture("16-general");
            h.Press("Esc");
        });
        h.Press(",");
        h.Then(_ => { h.Picture("17-open"); h.Press("Esc"); });
        h.Press("o");
        h.Then(_ => { h.Picture("18-reset"); h.Press("Esc"); });
        h.Press("r");
        h.App.PickColorForPicture(h);
        Assert.Empty(h.Session.State.Run.Where(x => x == null));
    }
}

internal static class GalleryExtensions
{
    public static void PickColorForPicture(this Ui.App app, Harness h)
    {
        h.Then(_ => { h.Picture("19-color"); h.Press("Esc"); });
        app.PickColor(System.Drawing.Color.FromArgb(200, 41, 204, 84));
    }
}
