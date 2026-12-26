using LiveSplit.Model;
using LiveSplit.UI;
using LiveSplit.UI.Components;
using System;
using System.IO;
using System.Linq;
using Xunit;

namespace LiveSplit.Tui.Tests;

public class LayoutTests
{
    private static Harness Create(int width = 100, int height = 60)
    {
        IRun run = TestData.CreateRun();
        return new Harness(TestData.Save(run), width: width, height: height);
    }

    private static ILayoutComponent Add(Harness h, string name)
    {
        ILayoutComponent component = ComponentManager.LoadLayoutComponent(name, h.State);
        h.Session.Layout.LayoutComponents.Add(component);
        return component;
    }

    [Fact]
    public void AllComponentsAreAvailable()
    {
        using Harness h = Create();
        string[] expected = ["AutoSplittingRuntime", "BlankSpace", "ComparisonTime", "Counter", "CurrentComparison", "Delta", "DetailedTimer", "Graph", "HotkeyIndicator", "ManualGameTime",
            "PossibleTimeSave", "PreviousSegment", "RunPrediction", "Sound", "Splits", "Subsplits", "SumOfBest", "Text", "TheRun", "Timer", "Title", "TotalPlaytime", "Video", "WorldRecord"];
        Assert.Equal(expected, ComponentManager.ComponentFactories.Keys.Select(x => x.Replace("LiveSplit.", "").Replace(".dll", "")).Order());
    }

    [Fact]
    public void EveryComponentCanBeShownTogether()
    {
        using Harness h = Create(height: 64);
        h.Session.Layout.LayoutComponents.Clear();
        foreach (string name in ComponentManager.ComponentFactories.Keys.Order())
        {
            Add(h, name);
        }

        h.Picture("30-all-ready");
        h.Model.Start();
        h.Elapse(54);
        h.Model.Split();
        h.Elapse(70);
        h.Model.Split();
        h.Elapse(30);
        h.Text();
        h.Picture("31-all-running");
        string text = h.Text();
        Assert.Contains("Test Quest", text);
        Assert.Contains("Sum of Best", text);
        Assert.Contains("Previous Segment", text);
        Assert.Contains("Current Pace", text);
        Assert.Contains("Total Playtime", text);
        Assert.Contains("Best Segment", text);
        Assert.DoesNotContain("Object reference", text);
        Assert.DoesNotContain(Options.Log.Entries, x => x.Level == Options.LogLevel.Error && x.Message.Contains("Object reference"));

        h.Session.Layout.Mode = LayoutMode.Horizontal;
        h.Session.Layout.HorizontalHeight = 60;
        h.Picture("32-all-horizontal");
        h.Text();
    }

    [Theory]
    [InlineData(20, 5)]
    [InlineData(1, 1)]
    [InlineData(40, 12)]
    [InlineData(300, 100)]
    public void AnySizeOfTerminalWorks(int width, int height)
    {
        using Harness h = Create(width, height);
        Add(h, "LiveSplit.Graph.dll");
        Add(h, "LiveSplit.DetailedTimer.dll");
        Add(h, "LiveSplit.Subsplits.dll");
        h.Text();
        h.Model.Start();
        h.Elapse(60);
        h.Model.Split();
        h.Text();
        h.Session.Layout.Mode = LayoutMode.Horizontal;
        h.Text();
        h.Then(_ => h.Text());
        h.Press("e");
    }

    [Fact]
    public void CurrentSplitStaysVisibleWhenSpaceIsTight()
    {
        var run = new Run(new Model.Comparisons.StandardComparisonGeneratorsFactory()) { GameName = "Long", CategoryName = "Game" };
        for (int i = 1; i <= 40; i++)
        {
            run.AddSegment($"Segment {i:00}", new Time(TimeSpan.FromMinutes(i)));
        }

        using var h = new Harness(TestData.Save(run), width: 60, height: 14);
        h.Model.Start();
        for (int i = 1; i <= 40; i++)
        {
            Assert.Contains($"Segment {i:00}", h.Text());
            Assert.Contains("Segment 40", h.Text());
            h.Elapse(50);
            h.Model.Split();
        }
    }

    [Fact]
    public void SubsplitsCollapseSections()
    {
        IRun run = TestData.CreateRun();
        run[0].Name = "-First";
        run[1].Name = "{World 1} Second";
        run[2].Name = "-Third";
        run[3].Name = "{World 2} Last";
        using var h = new Harness(TestData.Save(run), height: 40);
        h.Session.Layout.LayoutComponents.Clear();
        Add(h, "LiveSplit.Subsplits.dll");
        Assert.Contains("World 1", h.Text());
        h.Model.Start();
        h.Elapse(10);
        string text = h.Text();
        h.Picture("33-subsplits");
        Assert.Contains("First", text);
        Assert.Contains("Second", text);
        Assert.Contains("World 2", text);
        Assert.DoesNotContain("Third", text);
    }

    [Fact]
    public void LayoutsRoundTrip()
    {
        using Harness h = Create();
        h.Session.Layout.LayoutComponents.Clear();
        foreach (string name in ComponentManager.ComponentFactories.Keys)
        {
            Add(h, name);
        }

        string first = Path.Combine(h.Folder, "a.lsl"), second = Path.Combine(h.Folder, "b.lsl");
        File.WriteAllBytes(first, h.Session.SnapshotLayout());
        Assert.True(h.Session.OpenLayout(first, quiet: true));
        File.WriteAllBytes(second, h.Session.SnapshotLayout());
        Assert.Equal(File.ReadAllText(first), File.ReadAllText(second));
        Assert.Equal("Century Gothic", h.Session.Layout.Settings.TimerFont.Name);
    }

    [Fact]
    public void UnknownComponentsAreKept()
    {
        using Harness h = Create();
        string path = Path.Combine(h.Folder, "a.lsl");
        string xml = System.Text.Encoding.UTF8.GetString(h.Session.SnapshotLayout())
            .Replace("</Components>", "<Component><Path>Someone.Else.dll</Path><Settings><Secret>42</Secret></Settings></Component></Components>");
        File.WriteAllText(path, xml);
        Assert.True(h.Session.OpenLayout(path, quiet: true));
        h.Text();
        Assert.Contains("<Secret>42</Secret>", System.Text.Encoding.UTF8.GetString(h.Session.SnapshotLayout()));
    }

    [Fact]
    public void SettingsPagesChangeTheComponent()
    {
        using Harness h = Create();
        h.Then(_ =>
        {
            h.Then(_ =>
            {
                Assert.Contains("Show Game Name", h.Text());
                // Going through the original page, down to the settings object.
                while (!CurrentLabel(h).StartsWith("Show Game Name"))
                {
                    h.Press("Down");
                }

                h.Press(" ");
                Assert.DoesNotContain("Test Quest", h.Text().Split('\n')[1]);
                h.Press("Ctrl+S");
            });
            h.Press("Enter", "Ctrl+S");
        });
        h.Press("l");
        Assert.DoesNotContain("Test Quest", h.Text());
        Assert.Contains("Any%", h.Text());
        Assert.True(h.Session.Layout.HasChanged);
    }

    [Fact]
    public void CancelledLayoutChangesAreUndone()
    {
        using Harness h = Create();
        string before = System.Text.Encoding.UTF8.GetString(h.Session.SnapshotLayout());
        h.Then(_ => h.Press("d", "d", "o", "Esc"));
        h.Press("l");
        Assert.Equal(before, System.Text.Encoding.UTF8.GetString(h.Session.SnapshotLayout()));
        Assert.False(h.Session.Layout.HasChanged);
    }

    [Fact]
    public void EverySettingsPageCanBeOpenedAndOperated()
    {
        using Harness h = Create(width: 140, height: 50);
        h.App.Autopilot = null;
        foreach (string name in ComponentManager.ComponentFactories.Keys.Order())
        {
            ILayoutComponent component = Add(h, name);
            if (component.Component.GetSettingsControl(LayoutMode.Vertical) is not System.Windows.Forms.ContainerControl control)
            {
                continue;
            }

            control.PerformLoad();
            var fields = Ui.ControlForm.Build(control);
            Assert.NotEmpty(fields);
            var form = new Ui.FormWindow(name, () => Ui.ControlForm.Build(control)) { PreferredWidth = 100 };
            h.App.Autopilot = window =>
            {
                Assert.Same(form, window);
                h.Picture("40-" + name);
                for (int i = 0; i < form.Fields.Count(x => x.Focusable); i++)
                {
                    if (form.Current is Ui.Toggle or Ui.Choice or Ui.Number)
                    {
                        h.Press("Right", "Left");
                    }

                    h.Press("Down");
                }

                return true;
            };
            h.App.ShowModal(form);
        }
    }

    private static string CurrentLabel(Harness h) => ((Ui.FormWindow)h.App.Windows[^1]).Current.Label;
}
