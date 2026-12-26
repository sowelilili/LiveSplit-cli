using LiveSplit.Model;
using LiveSplit.Tui.Rendering;
using LiveSplit.Tui.Terminal;
using LiveSplit.Tui.Ui;
using LiveSplit.UI.Components;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Xunit;

namespace LiveSplit.Tui.Tests;

/// <summary>The look made for terminals. There's nothing to test if LiveSplit was built without Tessera.</summary>
public class NativeTests
{
    private static readonly bool available = IsAvailable();

    private static bool IsAvailable()
    {
        using INativeView view = NativeLook.Create(out _);
        return view != null;
    }

    private static readonly string[] Everything = ["Title", "Splits", "Timer", "RunPrediction", "PreviousSegment", "SumOfBest", "PossibleTimeSave", "Graph"];

    private static Harness Create(IRun run, int width = 120, int height = 40, params string[] components)
        => Create(TestData.Save(run), width, height, components);

    private static Harness Create(string splits, int width, int height, params string[] components)
    {
        var h = new Harness(splits, width: width, height: height);
        if (components.Length > 0)
        {
            h.Session.Layout.LayoutComponents.Clear();
            foreach (string name in components)
            {
                Add(h, name);
            }
        }

        Assert.True(h.Screen.UseTheme(true, out string problem), problem);
        h.Screen.Native.SetStep(1);
        return h;
    }

    private static ILayoutComponent Add(Harness h, string name)
    {
        ILayoutComponent component = ComponentManager.LoadLayoutComponent($"LiveSplit.{name}.dll", h.State);
        if (name == "RunPrediction")
        {
            object settings = component.Component.GetSettingsControl(UI.LayoutMode.Vertical);
            settings.GetType().GetProperty("Comparison").SetValue(settings, "Best Segments");
        }

        h.Session.Layout.LayoutComponents.Add(component);
        return component;
    }

    /// <summary>What's on the screen once everything has arrived.</summary>
    private static string Settled(Harness h)
    {
        h.Text();
        h.Text();
        return h.Text();
    }

    private static void Split(Harness h, double seconds)
    {
        h.Elapse(seconds);
        h.Model.Split();
    }

    /// <summary>Walks through the states of a run. Set LIVESPLIT_PICTURES and LIVESPLIT_SPLITS to see them.</summary>
    [Theory]
    [InlineData(60, 20)]
    [InlineData(80, 24)]
    [InlineData(80, 40)]
    [InlineData(120, 40)]
    [InlineData(200, 60)]
    public void EveryStateCanBeShown(int width, int height)
    {
        if (!available)
        {
            return;
        }

        string splits = Environment.GetEnvironmentVariable("LIVESPLIT_SPLITS") is { Length: > 0 } file ? file : TestData.Save(TestData.CreateRun());
        using Harness h = Create(splits, width, height, Everything);
        void Picture(string name)
        {
            Settled(h);
            h.Picture($"native-{width}x{height}-{name}");
        }

        Picture("1-ready");
        TimeSpan Target(int i) => h.State.Run[i].Comparisons["Personal Best"].RealTime.Value - (i == 0 ? TimeSpan.Zero : h.State.Run[i - 1].Comparisons["Personal Best"].RealTime.Value);
        TimeSpan Best(int i) => h.State.Run[i].BestSegmentTime.RealTime.Value;
        h.Model.Start();
        Split(h, Target(0).TotalSeconds - 0.6);
        Split(h, Target(1).TotalSeconds + 1.3);
        Split(h, Best(2).TotalSeconds - 0.4);
        h.Elapse(Target(3).TotalSeconds * 0.4);
        Picture("2-ahead");
        h.Elapse(Target(3).TotalSeconds * 0.75);
        Picture("3-behind");
        while (h.State.CurrentSplitIndex < h.State.Run.Count - 1)
        {
            Split(h, 3);
        }

        h.Model.Pause();
        Picture("4-paused");
        h.Model.Pause();
        h.Elapse(Target(h.State.Run.Count - 1).TotalSeconds);
        h.Model.Split();
        Picture("5-finished");
        h.Screen.ShowInsights = true;
        Picture("6-insights");
        h.Then(_ => { h.Picture($"native-{width}x{height}-7-menu"); h.Press("Esc"); });
        h.Press("m");
        h.Model.Reset();
        Assert.DoesNotContain("Object reference", Settled(h));
    }

    private static Run LongRun(int count, string name = "Segment")
    {
        var run = new Run(new Model.Comparisons.StandardComparisonGeneratorsFactory()) { GameName = "Long", CategoryName = "Game" };
        for (int i = 1; i <= count; i++)
        {
            run.AddSegment($"{name} {i:00}", new Time(TimeSpan.FromMinutes(i)), new Time(TimeSpan.FromSeconds(50)));
        }

        return run;
    }

    [Theory]
    [InlineData(60, 20)]
    [InlineData(120, 40)]
    public void TheCurrentAndTheLastSplitAreAlwaysVisible(int width, int height)
    {
        if (!available)
        {
            return;
        }

        using Harness h = Create(LongRun(60), width, height);
        h.Model.Start();
        for (int i = 1; i <= 60; i++)
        {
            string text = Settled(h);
            Assert.Contains($"Segment {i:00}", text);
            Assert.Contains("Segment 60", text);
            if (i == 30)
            {
                h.Picture($"native-many-{width}");
            }

            Split(h, 55);
        }

        Assert.Contains("★ New", Settled(h));
        h.Session.Model.ScrollUp();
        Settled(h);
    }

    [Theory]
    [InlineData("Splits", 14)]
    [InlineData("Subsplits", 14)]
    [InlineData("Subsplits", 40)]
    public void SectionsAreShown(string component, int height)
    {
        if (!available)
        {
            return;
        }

        IRun run = LongRun(9, "Level");
        run[0].Name = "-Gate";
        run[1].Name = "-Tower";
        run[2].Name = "{World 1} Keeper";
        run[3].Name = "-Shore";
        run[4].Name = "{World 2} Whale";
        using Harness h = Create(run, 90, height, "Title", component, "DetailedTimer");
        Settled(h);
        h.Model.Start();
        h.Elapse(20);
        string text = Settled(h);
        h.Picture($"native-{component}-{height}");
        Assert.Contains("Gate", text);
        if (component == "Subsplits")
        {
            Assert.Contains("World 1", text);
            Assert.DoesNotContain("Shore", text);
            Assert.DoesNotContain("-Gate", text);
        }
    }

    [Fact]
    public void UnusualRunsCanBeShown()
    {
        if (!available)
        {
            return;
        }

        using (var h = Create((string)null, 100, 30))
        {
            Settled(h);
            h.Picture("native-odd-nothing");
            h.Model.Start();
            h.Elapse(5025);
            Assert.DoesNotContain("reference", Settled(h));
            h.Picture("native-odd-timer");
            h.Model.Split();
            Settled(h);
        }

        IRun first = LongRun(5, "A segment with a name that goes on for much longer than anybody would ever want to read");
        first.GameName = "The Legend of the Extraordinarily Long Title: Definitive Anniversary Edition 日本語版";
        first.CategoryName = "All Dungeons, All Hearts, No Major Glitches (Restricted Items)";
        first[1].Name = "スーパーマリオ64の長い名前のセグメント";
        foreach (ISegment segment in first)
        {
            segment.PersonalBestSplitTime = default;
            segment.BestSegmentTime = default;
        }

        foreach (int width in new[] { 60, 120 })
        {
            using Harness h = Create(first, width, 30, Everything);
            h.Model.Start();
            Split(h, 75);
            h.Elapse(20);
            Assert.DoesNotContain("reference", Settled(h));
            h.Picture($"native-odd-first-{width}");
            Split(h, 5);
            Settled(h);
        }

        using Harness none = Create(TestData.CreateRun(), 80, 30, Everything);
        none.Session.State.CurrentComparison = "None";
        none.State.LayoutSettings.UseRainbowColor = true;
        none.Model.Start();
        Split(none, 40);
        none.Elapse(20);
        Assert.Contains("No comparison", Settled(none));
        none.Picture("native-odd-none");
    }

    [Fact]
    public void TheHighlightMovesToTheNextSplit()
    {
        if (!available)
        {
            return;
        }

        using Harness h = Create(TestData.CreateRun(), 120, 40, Everything);
        h.Model.Start();
        h.Elapse(54);
        Settled(h);
        Assert.False(h.Screen.Native.Moving);
        h.Screen.Native.SetStep(0.04f);
        h.Model.Split();
        for (int i = 0; i < 6; i++)
        {
            h.Text();
            Assert.True(h.Screen.Native.Moving);
            h.Picture($"native-moving-{i}");
        }

        h.Screen.Native.SetStep(1);
        Settled(h);
        Assert.False(h.Screen.Native.Moving);
    }

    [Fact]
    public void NoComponentGetsLost()
    {
        if (!available)
        {
            return;
        }

        using Harness h = Create(TestData.CreateRun(), 120, 60, [.. ComponentManager.ComponentFactories.Keys.Select(x => x.Replace("LiveSplit.", "").Replace(".dll", "")).Order()]);
        h.Model.Start();
        Split(h, 54);
        Split(h, 70);
        h.Elapse(20);
        string text = Settled(h);
        h.Picture("native-all");
        foreach (string expected in new[] { "Test Quest", "Previous segment", "Sum of best", "Total playtime", "Possible time save", "Best possible time", "Lead over the run", "Segment" })
        {
            Assert.Contains(expected, text);
        }

        Assert.DoesNotContain("Object reference", text);
        Assert.Contains(h.Screen.LayoutView.Areas, x => x.component.Component.GetType().Name == "HotkeyIndicator");

        // The layout editor needs to know where everything is, and makes room for itself.
        h.Then(_ =>
        {
            Assert.Contains("Components", Settled(h));
            Assert.All(h.Screen.LayoutView.Areas, x => Assert.True(x.area.Right < h.App.Windows[0].Bounds.X));
            h.Picture("native-all-editor");
            h.Press("Esc");
        });
        h.Press("l");
        h.Session.Layout.Mode = UI.LayoutMode.Horizontal;
        Assert.Contains("Test Quest", Settled(h));
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(20, 5)]
    [InlineData(40, 12)]
    [InlineData(300, 100)]
    public void AnySizeOfTerminalWorks(int width, int height)
    {
        if (!available)
        {
            return;
        }

        using Harness h = Create(TestData.CreateRun(), width, height, [.. Everything, "DetailedTimer", "Subsplits"]);
        Settled(h);
        h.Model.Start();
        Split(h, 60);
        h.Screen.ShowInsights = true;
        Settled(h);
        h.Then(_ => h.Text());
        h.Press("m");
    }

    [Fact]
    public void TheThemeIsSwitchedAndRemembered()
    {
        using var h = new Harness(TestData.Save(TestData.CreateRun()));
        Assert.Null(h.Screen.Native);
        Assert.False(TuiSettings.Load(h.Folder).Native);
        Assert.Same(Theme.Classic, Theme.Current);
        string classic = h.Text();
        h.Press("n");
        if (!available)
        {
            Assert.Null(h.Screen.Native);
            return;
        }

        Assert.NotNull(h.Screen.Native);
        Assert.True(TuiSettings.Load(h.Folder).Native);
        Assert.NotEqual(Theme.Classic.Panel, Theme.Panel);
        Assert.Contains("4 splits", Settled(h));
        h.Press("n");
        Assert.Same(Theme.Classic, Theme.Current);
        Assert.False(TuiSettings.Load(h.Folder).Native);
        Assert.Equal(classic, h.Text());
        File.WriteAllText(Path.Combine(h.Folder, "terminal.json"), "{");
        Assert.False(TuiSettings.Load(h.Folder).Native);
    }

    [Fact]
    public void WideCharactersKeepTheirWidth()
    {
        if (!available)
        {
            return;
        }

        IRun run = TestData.CreateRun();
        run[1].Name = "日本 Castle";
        using Harness h = Create(run, 80, 30, "Splits");
        Settled(h);
        Canvas canvas = h.App.Compose();
        for (int y = 0; y < canvas.Height; y++)
        {
            for (int x = 0; x < canvas.Width; x++)
            {
                if (canvas[x, y].Glyph == "日")
                {
                    Assert.Null(canvas[x + 1, y].Glyph);
                    Assert.Equal("本", canvas[x + 2, y].Glyph);
                    Assert.Equal("C", canvas[x + 5, y].Glyph);
                    return;
                }
            }
        }

        Assert.Fail("The name isn't there.");
    }
}
