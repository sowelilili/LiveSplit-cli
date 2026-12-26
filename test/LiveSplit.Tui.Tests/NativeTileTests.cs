using LiveSplit.Model;
using LiveSplit.TimeFormatters;
using LiveSplit.Tui.Ui;
using LiveSplit.UI.Components;
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Xunit;

namespace LiveSplit.Tui.Tests;

/// <summary>The small components of the native look: that they say more than before, and only what's true.</summary>
public class NativeTileTests
{
    private static readonly bool available = IsAvailable();

    private static bool IsAvailable()
    {
        using INativeView view = NativeLook.Create(out _);
        return view != null;
    }

    private static Harness Create(string splits, int width, int height, params string[] components)
    {
        var h = new Harness(splits, width: width, height: height);
        h.Session.Layout.LayoutComponents.Clear();
        foreach (string name in components)
        {
            Add(h, name);
        }

        Assert.True(h.Screen.UseTheme(true, out string problem), problem);
        h.Screen.Native.SetStep(1);
        return h;
    }

    private static Harness Create(IRun run, int width, int height, params string[] components) => Create(TestData.Save(run), width, height, components);

    private static object Add(Harness h, string name)
    {
        ILayoutComponent component = ComponentManager.LoadLayoutComponent($"LiveSplit.{name}.dll", h.State);
        h.Session.Layout.LayoutComponents.Add(component);
        return component.Component;
    }

    private static IComponent The(Harness h, int index = 0) => h.Session.Layout.LayoutComponents[index].Component;

    /// <summary>Settings are on a page of their own, which only exists at runtime.</summary>
    private static void Set(IComponent component, string name, object value)
    {
        object settings = component.GetSettingsControl(UI.LayoutMode.Vertical);
        PropertyInfo property = settings.GetType().GetProperties(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance).First(p => p.Name == name && p.CanWrite);
        property.SetValue(settings, property.PropertyType.IsEnum && value is string s ? Enum.Parse(property.PropertyType, s) : value);
    }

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

    private static readonly string[] All = ["PreviousSegment", "PossibleTimeSave", "SumOfBest", "Delta", "ComparisonTime", "CurrentComparison", "TotalPlaytime", "Counter", "Text", "Text", "WorldRecord", "HotkeyIndicator", "TheRun", "ManualGameTime"];

    [Theory]
    [InlineData(60, 20)]
    [InlineData(80, 40)]
    [InlineData(120, 40)]
    [InlineData(200, 60)]
    public void EveryTileCanBeShown(int width, int height)
    {
        if (!available)
        {
            return;
        }

        string splits = Environment.GetEnvironmentVariable("LIVESPLIT_SPLITS") is { Length: > 0 } file ? file : TestData.Save(TestData.CreateRun());
        using Harness h = Create(splits, width, height, [.. width == 120 ? new[] { "Splits" } : [], .. All]);
        int first = width == 120 ? 1 : 0;
        Set(The(h, first), "ShowPossibleTimeSave", true);
        Set(The(h, first + 8), "Text1", "Blindfolded, no major glitches, played on the original hardware from 1996");
        Set(The(h, first + 9), "Text1", "Runner");
        Set(The(h, first + 9), "Text2", "Someone");
        GiveRecord(The(h, first + 10), 930.5, "Somebody Else");
        Settled(h);
        h.Picture($"tiles-{width}x{height}-1-ready");
        h.Model.Start();
        TimeSpan Target(int i) => h.State.Run[i].Comparisons["Personal Best"].RealTime.Value - (i == 0 ? TimeSpan.Zero : h.State.Run[i - 1].Comparisons["Personal Best"].RealTime.Value);
        Split(h, Target(0).TotalSeconds - 1.1);
        Split(h, Target(1).TotalSeconds + 2.3);
        Split(h, h.State.Run[2].BestSegmentTime.RealTime.Value.TotalSeconds - 0.4);
        h.Elapse(20);
        ((dynamic)The(h, first + 7)).Counter.SetCount(37);
        Settled(h);
        h.Picture($"tiles-{width}x{height}-2-ahead");
        h.Press("1", ":", "2");
        h.Elapse(Target(3).TotalSeconds);
        Assert.DoesNotContain("reference", Settled(h));
        h.Picture($"tiles-{width}x{height}-3-behind");
        while (h.State.CurrentPhase == TimerPhase.Running)
        {
            Split(h, 60);
        }

        Assert.DoesNotContain("reference", Settled(h));
        h.Picture($"tiles-{width}x{height}-4-ended");
    }

    /// <summary>Clicks on the first place where this text is.</summary>
    private static void Click(Harness h, string text)
    {
        string[] lines = Settled(h).Split('\n');
        int y = Array.FindIndex(lines, l => l.Contains(text));
        Assert.True(y >= 0, text);
        h.App.Handle(new Terminal.MouseInput(lines[y].IndexOf(text, StringComparison.Ordinal), y, Terminal.MouseAction.Down, System.Windows.Forms.MouseButtons.Left));
    }

    [Fact]
    public void TheArrowsOfTheComparisonLeadWhereTheySay()
    {
        if (!available)
        {
            return;
        }

        using Harness h = Create(TestData.CreateRun(), 60, 12, "CurrentComparison");
        string text = Settled(h);
        Assert.Contains("Personal Best", text);
        Assert.Contains("1 of", text);
        List<string> all = [.. h.State.Run.Comparisons];
        Click(h, "→");
        Assert.Equal(all[1], h.State.CurrentComparison);
        Click(h, "←");
        Assert.Equal(all[0], h.State.CurrentComparison);
        Click(h, "←");
        Assert.Equal(all[^1], h.State.CurrentComparison);
        h.Press("Right");
        Assert.Equal(all[0], h.State.CurrentComparison);
    }

    [Fact]
    public void GameTimesAreTypedIntoTheLayout()
    {
        if (!available)
        {
            return;
        }

        using Harness h = Create(TestData.CreateRun(), 80, 20, "ManualGameTime", "Timer");
        Assert.Contains("asks for a time in every split", Settled(h));
        h.Model.Start();
        h.App.RunPending();
        Assert.Empty(h.OpenedWindows);
        Assert.Contains("type the segment time", Settled(h));
        h.Press("1", ":", "0", "9", "\x7f", "2");
        Assert.Contains("1:02", h.Text());
        h.Press("Enter");
        Assert.Equal(1, h.State.CurrentSplitIndex);
        Assert.Equal(TimeSpan.FromSeconds(62), h.State.Run[0].SplitTime.GameTime);

        // It adds them up, and says so if it can't.
        h.Press("3", "0", "+", "5", "Enter");
        Assert.Equal(TimeSpan.FromSeconds(97), h.State.Run[1].SplitTime.GameTime);
        h.Press("1", ":", ":", "+", "Enter");
        Assert.Equal(2, h.State.CurrentSplitIndex);
        Assert.Contains("isn't a time", Settled(h));
        h.Press("Esc");
        Assert.DoesNotContain("isn't a time", Settled(h));

        // Every other key still does what it always does.
        h.Press("u");
        Assert.Equal(1, h.State.CurrentSplitIndex);

        // In the classic look, the component needs its window.
        h.Press("n");
        h.Then("5", "0", "Enter");
        h.App.RunPending();
        Assert.Equal(["Enter Game Time"], h.OpenedWindows);
    }

    [Fact]
    public void TheValuesAreWhatTheySay()
    {
        if (!available)
        {
            return;
        }

        using Harness h = Create(TestData.CreateRun(), 100, 40, "PreviousSegment", "PossibleTimeSave", "SumOfBest", "ComparisonTime", "Delta", "TotalPlaytime");
        Set(The(h), "ShowPossibleTimeSave", true);
        Set(The(h, 4), "OverrideText", true);
        Set(The(h, 4), "CustomText", "My Own Name");
        string text = Settled(h);
        Assert.Contains("20.00 in the whole run", text);
        Assert.Contains("PB is 20.0 slower", text);
        Assert.Contains("My Own Name", text);
        h.Model.Start();
        Settled(h);
        Split(h, 50);
        h.Elapse(10);
        text = Settled(h);
        Assert.Contains("5.0 was possible", text);
        Assert.Contains("Prologue", text);
        Assert.Contains("of 15.00", text);
        Assert.Contains("  −5.0", text);
        Assert.Contains(" left", text);
        h.Picture("tiles-values");
    }

    [Fact]
    public void ACounterIsLargeAndLightsUp()
    {
        if (!available)
        {
            return;
        }

        using Harness h = Create(TestData.CreateRun(), 60, 12, "Counter");
        dynamic counter = ((dynamic)The(h)).Counter;
        Settled(h);
        h.Screen.Native.SetStep(0.05f);
        h.Text();
        Assert.False(h.Screen.Native.Moving);
        counter.SetCount(12);
        h.Text();
        h.Text();
        Assert.True(h.Screen.Native.Moving);
        h.Screen.Native.SetStep(1);
        Settled(h);
        Assert.False(h.Screen.Native.Moving);
        Assert.DoesNotContain("12", h.Text());
        counter.SetCount(int.MaxValue);
        Set(The(h), "CounterText", "Deaths and other mishaps so far:");
        Assert.Contains("2147483647", Settled(h));
    }

    [Fact]
    public void TheWorldRecordNamesItsHolders()
    {
        if (!available)
        {
            return;
        }

        using Harness h = Create(TestData.CreateRun(), 60, 12, "WorldRecord");
        Assert.Contains("World record", Settled(h));
        GiveRecord(The(h), 230, "Alice");
        string text = Settled(h);
        Assert.Contains("3:50", text);
        Assert.Contains("by Alice", text);
        Assert.Contains("PB is 10.0 slower", text);
        GiveRecord(The(h), 230, "Alice Wonderland-Montgomery", "Bob", "Carol of the Bells and Whistles");
        Assert.Contains("3-way tie", Settled(h));
        GiveRecord(The(h), 250, "Alice");
        Assert.Contains("★ yours", Settled(h));
    }

    [Theory]
    [InlineData(120, 60)]
    [InlineData(200, 60)]
    public void TallTerminalsAreUsed(int width, int height)
    {
        if (!available)
        {
            return;
        }

        using Harness h = Create(TestData.CreateRun(), width, height, "Title", "Splits", "Timer", "Graph");
        Assert.Contains("Finished runs", Settled(h));
        h.Model.Start();
        Split(h, 58);
        h.Elapse(5);
        string text = Settled(h);
        Assert.Contains("Castle in earlier runs", text);
        // How long the segment took and should take, below the names.
        Assert.Contains("0:58.0", text);
        Assert.Contains("★ 0:55.0", text);
        h.Picture($"tall-{width}");

        // The insights show the same, so there's no need for it then.
        h.Screen.ShowInsights = true;
        Assert.DoesNotContain("in earlier runs", Settled(h));
    }

    /// <summary>The foreground of the first character of a text.</summary>
    private static System.Drawing.Color ColorOf(Harness h, string text)
    {
        string[] lines = Settled(h).Split('\n');
        int y = Array.FindIndex(lines, l => l.Contains(text));
        Assert.True(y >= 0, text);
        return h.App.Compose()[lines[y].IndexOf(text, StringComparison.Ordinal), y].Fg.ToColor();
    }

    [Fact]
    public void ColorsThatWereChosenAreKept()
    {
        if (!available)
        {
            return;
        }

        using Harness h = Create(TestData.CreateRun(), 120, 40, "Title", "Splits", "Timer", "Text", "SumOfBest", "DetailedTimer");
        System.Drawing.Color Rgb(int r, int g, int b) => System.Drawing.Color.FromArgb(r, g, b);
        static bool IsBlue(System.Drawing.Color c) => c.B > c.R + 40 && c.B > c.G + 40;
        Set(The(h, 3), "Text1", "Left");
        Set(The(h, 3), "Text2", "Right");
        Assert.False(IsBlue(ColorOf(h, "Right")));
        h.Picture("colors-0-before");
        System.Drawing.Color blue = Rgb(70, 70, 255);
        Set(The(h, 3), "OverrideTimeColor", true);
        Set(The(h, 3), "TimeColor", blue);
        Set(The(h), "OverrideTitleColor", true);
        Set(The(h), "TitleColor", blue);
        Set(The(h, 1), "CurrentSplitTopColor", Rgb(20, 110, 60));
        Set(The(h, 1), "OverrideTextColor", true);
        Set(The(h, 1), "AfterNamesColor", blue);
        Set(The(h, 4), "BackgroundColor", Rgb(120, 0, 200));
        h.State.LayoutSettings.AheadGainingTimeColor = h.State.LayoutSettings.AheadLosingTimeColor = blue;
        System.Threading.Thread.Sleep(300);
        h.Model.Start();
        Split(h, 58);
        h.Elapse(3);
        Assert.True(IsBlue(ColorOf(h, "Right")));
        Assert.False(IsBlue(ColorOf(h, "Left")));
        Assert.True(IsBlue(ColorOf(h, "Test Quest")));
        Assert.True(IsBlue(ColorOf(h, "Final Fight")));
        Assert.True(IsBlue(ColorOf(h, "−")));
        h.Picture("colors-1-after");

        // White is what everything has if nobody chose anything.
        Set(The(h, 3), "TimeColor", Rgb(255, 255, 255));
        Assert.False(IsBlue(ColorOf(h, "Right")));
    }

    [Theory]
    [InlineData(100, 6)]
    [InlineData(120, 8)]
    [InlineData(160, 8)]
    [InlineData(200, 12)]
    [InlineData(220, 18)]
    [InlineData(60, 4)]
    public void HorizontalLayoutsAreAStrip(int width, int height)
    {
        if (!available)
        {
            return;
        }

        string splits = Environment.GetEnvironmentVariable("LIVESPLIT_SPLITS") is { Length: > 0 } file ? file : TestData.Save(TestData.CreateRun());
        using Harness h = Create(splits, width, height, "Title", "Splits", "Timer", "PreviousSegment", "RunPrediction", "SumOfBest", "PossibleTimeSave", "Graph");
        h.Session.Layout.Mode = UI.LayoutMode.Horizontal;
        Settled(h);
        h.Picture($"strip-{width}x{height}-1-ready");
        h.Model.Start();
        for (int i = 0; h.State.CurrentPhase == TimerPhase.Running; i++)
        {
            h.Elapse(20);
            string text = Settled(h);
            Assert.DoesNotContain("reference", text);
            // The current split and the timer are always there.
            Assert.Contains(h.State.CurrentSplit.Name[..6], text);
            if (i is 0 or 2)
            {
                h.Picture($"strip-{width}x{height}-{2 + i}");
            }

            Split(h, i == 1 ? 110 : 45);
        }

        Settled(h);
        h.Picture($"strip-{width}x{height}-5-ended");
        if (width >= 160)
        {
            string[] lines = h.Text().Split('\n');
            Assert.Contains(lines, l => l.Contains(h.State.Run[^2].Name[..6]) && l.Contains(h.State.Run[^1].Name));
            Assert.Contains(lines, l => l.Contains("Sum of best"));
        }
    }

    [Fact]
    public void EveryCommandCanBeSearched()
    {
        if (!available)
        {
            return;
        }

        using Harness h = Create(TestData.CreateRun(), 100, 34, "Splits", "Timer");
        h.Then(_ => { Assert.Contains("Control › Start", h.Text()); h.Type("insi"); h.Picture("commands"); h.Press("Enter"); });
        h.Press("Ctrl+K");
        Assert.True(h.Screen.ShowInsights);
        h.Then(_ => { h.Type("against best seg"); h.Press("Enter"); });
        h.Press("Ctrl+K");
        Assert.Equal("Best Segments", h.State.CurrentComparison);
        h.Press("n");
        h.Press("Ctrl+K");
        Assert.Equal(2, h.OpenedWindows.Count);
    }

    /// <summary>As if it had been loaded, as tests don't ask anyone.</summary>
    private static void GiveRecord(IComponent component, double seconds, params string[] holders)
    {
        static object Make(Type type, params (string name, object value)[] values)
        {
            object o = Activator.CreateInstance(type, true);
            foreach ((string name, object value) in values)
            {
                for (Type t = type; t != null; t = t.BaseType)
                {
                    if (t.GetProperty(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly)?.GetSetMethod(true) is { } set)
                    {
                        set.Invoke(o, [value]);
                        break;
                    }
                }
            }

            return o;
        }

        Assembly library = typeof(SpeedrunComSharp.Player).Assembly;
        var ties = new List<SpeedrunComSharp.Record>();
        foreach (string holder in holders)
        {
            object player = Make(typeof(SpeedrunComSharp.Player), ("GuestName", holder), ("IsUser", false));
            object times = Make(typeof(SpeedrunComSharp.RunTimes), ("Primary", (TimeSpan?)TimeSpan.FromSeconds(seconds)), ("RealTime", (TimeSpan?)TimeSpan.FromSeconds(seconds)));
            ties.Add((SpeedrunComSharp.Record)Make(typeof(SpeedrunComSharp.Record), ("Times", times), ("Players", new List<SpeedrunComSharp.Player> { (SpeedrunComSharp.Player)player }.AsReadOnly())));
        }

        BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
        component.Update(null, (LiveSplitState)component.GetType().GetProperty("State", flags).GetValue(component), 100, 20, UI.LayoutMode.Vertical);
        // Without a game there's nothing to look up, so this is over at once.
        System.Threading.SpinWait.SpinUntil(() => component.GetType().GetProperty("IsLoading", flags).GetValue(component) is false, 5000);
        component.GetType().GetProperty("AllTies", flags).GetSetMethod(true).Invoke(component, [ties.AsReadOnly()]);
        component.GetType().GetProperty("WorldRecord", flags).GetSetMethod(true).Invoke(component, [ties[0]]);
    }
}
