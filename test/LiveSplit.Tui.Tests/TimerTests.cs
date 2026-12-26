using LiveSplit.Model;
using LiveSplit.Model.Comparisons;
using LiveSplit.Options;
using LiveSplit.Tui.Terminal;
using LiveSplit.Tui.Ui;
using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Xunit;

namespace LiveSplit.Tui.Tests;

public class TimerTests
{
    private static Harness Create() => new(TestData.Save(TestData.CreateRun()));

    [Fact]
    public void ARunFromStartToFinish()
    {
        using Harness h = Create();
        h.Press(" ");
        Assert.Equal(TimerPhase.Running, h.State.CurrentPhase);
        for (int i = 0; i < 4; i++)
        {
            h.Elapse(50);
            h.Model.Split();
        }

        Assert.Equal(TimerPhase.Ended, h.State.CurrentPhase);
        h.Then("y");
        Thread.Sleep(1000); // Finished runs aren't reset by accident.
        h.Session.Reset();
        Assert.Equal(["Update Times?"], h.OpenedWindows);
        Assert.Equal(200, h.State.Run[^1].PersonalBestSplitTime.RealTime.Value.TotalSeconds, 0);
        Assert.Equal(4, h.State.Run.AttemptHistory.Count);
    }

    [Fact]
    public void HotkeysOfTheProfileWork()
    {
        using Harness h = Create();
        // The terminal can't tell the numpad apart, so 1 has to do as well.
        h.Press("1");
        Assert.Equal(TimerPhase.Running, h.State.CurrentPhase);
        h.Press("6");
        Assert.NotEqual(Run.PersonalBestComparisonName, h.State.CurrentComparison);
        h.Press("4");
        Assert.Equal(Run.PersonalBestComparisonName, h.State.CurrentComparison);
        Thread.Sleep(400);
        h.Press("3");
        Assert.Equal(TimerPhase.NotRunning, h.State.CurrentPhase);
    }

    [Fact]
    public void WindowsStayWhereTheyAre()
    {
        using Harness h = Create();
        void Check(Window window)
        {
            Rectangle before = window.Bounds;
            for (int i = 0; i < 50; i++)
            {
                h.Text();
            }

            Assert.Equal(before, window.Bounds);
        }

        h.Then(menu =>
        {
            Check(menu);
            h.Then(submenu => { Check(submenu); h.Press("Esc"); });
            h.Press("Down", "Enter");
            Check(menu);
        });
        h.Press("m");
        foreach (string key in new[] { ",", "l", "e", "?", "o" })
        {
            h.Then(Check);
            h.Press(key);
        }
    }

    [Fact]
    public void HotkeysCanBeChanged()
    {
        using Harness h = Create();
        h.Then(_ =>
        {
            while (((FormWindow)h.App.Windows[^1]).Current is not HotkeyField)
            {
                h.Press("Down");
            }

            h.Then("x").Press("Enter", "Ctrl+S");
        });
        h.Press(",");
        h.Press("x");
        Assert.Equal(TimerPhase.Running, h.State.CurrentPhase);
        Assert.Contains("<SplitKey>X</SplitKey>", File.ReadAllText(Path.Combine(h.Folder, "settings.cfg")));
    }

    [Fact]
    public void CancelledSettingsAreUndone()
    {
        using Harness h = Create();
        h.Then("Tab", "Down", "Down", " ", "Esc");
        h.Press(",");
        Assert.False(h.State.Settings.ComparisonGeneratorStates[AverageSegmentsComparisonGenerator.ComparisonName] == false);
        Assert.Same(h.State.Settings, h.Session.Settings);
    }

    [Fact]
    public void EditedSplitsAreSavedAndReadAgain()
    {
        using Harness h = Create();
        string path = h.State.Run.FilePath;
        h.Then(_ =>
        {
            // Rename the first segment, then give the second one another time.
            h.Type("Intro");
            h.Press("Enter", "Right", "Right");
            h.Type("1:10");
            h.Press("Enter", "Ctrl+N");
            h.Type("New");
            h.Press("Enter", "Ctrl+S");
        });
        h.Press("e");
        Assert.Equal(["Intro", "Castle", "Dark World", "New", "Final Fight"], h.State.Run.Select(x => x.Name));
        Assert.Equal(130, h.State.Run[1].PersonalBestSplitTime.RealTime.Value.TotalSeconds);
        Assert.Equal(250, h.State.Run[^1].PersonalBestSplitTime.RealTime.Value.TotalSeconds);
        Assert.True(h.Session.SaveSplits(true));
        Assert.False(h.State.Run.HasChanged);

        foreach (Func<Stream, IRun> read in new Func<Stream, IRun>[] { s => h.Session.ReadRun(s, path), s => SplitsReader.ReadLss(s, path, new StandardComparisonGeneratorsFactory()) })
        {
            using FileStream stream = File.OpenRead(path);
            IRun run = read(stream);
            Assert.Equal(h.State.Run.Select(x => x.Name), run.Select(x => x.Name));
            Assert.Equal(h.State.Run.Select(x => x.PersonalBestSplitTime.RealTime), run.Select(x => x.PersonalBestSplitTime.RealTime));
            Assert.Equal(h.State.Run.Select(x => x.SegmentHistory.Count), run.Select(x => x.SegmentHistory.Count));
            Assert.Equal(h.State.Run.AttemptHistory.Count, run.AttemptHistory.Count);
        }
    }

    [Fact]
    public void CancelledEditsAreUndone()
    {
        using Harness h = Create();
        h.Then(_ =>
        {
            h.Type("Changed");
            h.Press("Enter", "Ctrl+D");
            h.Then("y").Press("Esc");
        });
        h.Press("e");
        Assert.Equal(TestData.Names, h.State.Run.Select(x => x.Name));
        Assert.False(h.State.Run.HasChanged);
    }

    [Fact]
    public void PastingNamesCreatesSegments()
    {
        using var h = new Harness();
        h.Then(_ =>
        {
            h.App.Handle(new PasteInput("One\nTwo\n\nThree\n"));
            h.Press("Ctrl+S");
        });
        h.Press("e");
        Assert.Equal(["One", "Two", "Three"], h.State.Run.Select(x => x.Name));
        Assert.False(h.Session.InTimerOnlyMode);
        Assert.Contains("Three", h.Text());
    }

    [Fact]
    public void SavingWhileRunningKeepsTheAttemptGoing()
    {
        using Harness h = Create();
        h.Model.Start();
        h.Elapse(50);
        h.Model.Split();
        h.Then("n");
        Assert.True(h.Session.SaveSplits(true));
        Assert.Equal(TimerPhase.Running, h.State.CurrentPhase);
        Assert.Equal(1, h.State.CurrentSplitIndex);
        using FileStream stream = File.OpenRead(h.State.Run.FilePath);
        IRun saved = h.Session.ReadRun(stream, "");
        Assert.Equal(4, saved.AttemptHistory.Count);
        Assert.Equal(50, saved[0].BestSegmentTime.RealTime.Value.TotalSeconds, 0);
    }

    [Fact]
    public void IconsSurviveBothReaders()
    {
        IRun run = TestData.CreateRun();
        var icon = new Bitmap(3, 2);
        icon.SetPixel(1, 1, Color.FromArgb(255, 10, 20, 30));
        run[1].Icon = icon;
        run.GameIcon = icon;
        using var h = new Harness(TestData.Save(run));
        using FileStream stream = File.OpenRead(h.State.Run.FilePath);
        foreach (IRun read in new[] { h.State.Run, SplitsReader.ReadLss(stream, "", new StandardComparisonGeneratorsFactory()) })
        {
            Assert.Null(read[0].Icon);
            Assert.Equal(Color.FromArgb(255, 10, 20, 30), ((Bitmap)read[1].Icon).GetPixel(1, 1));
            Assert.Equal(new Size(3, 2), read.GameIcon.Size);
        }
    }

    [Fact]
    public void TheServerControlsTheTimer()
    {
        using Harness h = Create();
        using (var probe = new TcpListener(System.Net.IPAddress.Loopback, 0))
        {
            probe.Start();
            h.Session.Settings.ServerPort = ((System.Net.IPEndPoint)probe.LocalEndpoint).Port;
        }

        h.Session.ToggleServer(ServerStateType.TCP);
        using var client = new TcpClient("127.0.0.1", h.Session.Settings.ServerPort) { ReceiveTimeout = 5000 };
        using var reader = new StreamReader(client.GetStream());
        client.GetStream().Write(Encoding.ASCII.GetBytes("starttimer\ngetcurrentsplitname\r\n"));
        Assert.Equal("Prologue", reader.ReadLine());
        Assert.Equal(TimerPhase.Running, h.State.CurrentPhase);
        h.Session.ToggleServer(ServerStateType.TCP);
    }

    [Fact]
    public void ExcelExportWorks()
    {
        using Harness h = Create();
        using var stream = new MemoryStream();
        new Model.RunSavers.ExcelRunSaver().Save(h.State.Run, stream);
        Assert.Equal((byte)'P', stream.ToArray()[0]);
    }

    [Fact]
    public void ScreenshotsAreImages()
    {
        using Harness h = Create();
        var image = Image.FromBytes(Rendering.ScreenshotRenderer.Render(h.App.Compose()).EncodedBytes);
        Assert.True(image.IsDecodable);
        Assert.Equal(1400, image.Width);
    }
}

public class EditingTests
{
    private static readonly Func<double, TimeSpan?> S = x => TimeSpan.FromSeconds(x);

    private static RunEditing Create() => new(new LiveSplitState(TestData.CreateRun(), null, null, null, null));

    [Fact]
    public void ChangingASegmentMovesEverythingAfterIt()
    {
        RunEditing e = Create();
        e.SetSegmentTime(1, S(70));
        Assert.Equal([S(60), S(130), S(190), S(250)], Enumerable.Range(0, 4).Select(e.SplitTime));
        Assert.Equal(S(70), e.SegmentTime(1));
    }

    [Fact]
    public void ChangingASplitOnlyChangesTheSegmentsAround()
    {
        RunEditing e = Create();
        e.SetSplitTime(1, S(110));
        Assert.Equal([S(60), S(50), S(70), S(60)], Enumerable.Range(0, 4).Select(e.SegmentTime));
        Assert.Equal(S(50), e.BestSegment(1));
    }

    [Fact]
    public void RemovedSegmentsBecomePartOfTheNext()
    {
        RunEditing e = Create();
        e.Remove(1);
        Assert.Equal(["Prologue", "Dark World", "Final Fight"], e.Run.Select(x => x.Name));
        Assert.Equal(S(120), e.SegmentTime(1));
        Assert.Equal(S(110), e.BestSegment(1));
        Assert.Equal(S(122), e.Run[1].SegmentHistory[1].RealTime);
    }

    [Fact]
    public void SwappedSegmentsKeepTheirLength()
    {
        RunEditing e = Create();
        e.SetSegmentTime(1, S(70));
        e.SwapWithNext(1);
        Assert.Equal(["Prologue", "Dark World", "Castle", "Final Fight"], e.Run.Select(x => x.Name));
        Assert.Equal([S(60), S(60), S(70), S(60)], Enumerable.Range(0, 4).Select(e.SegmentTime));
    }

    [Fact]
    public void ComparisonsCanBeImportedRenamedAndRemoved()
    {
        RunEditing e = Create();
        Run other = TestData.CreateRun();
        other.RemoveAt(1);
        e.ImportComparison(other, "Rival");
        Assert.Equal(TimeSpan.FromMinutes(4), e.Run[^1].Comparisons["Rival"].RealTime);
        Assert.Null(e.Run[1].Comparisons["Rival"].RealTime);
        Assert.NotNull(e.CheckComparisonName("Rival"));
        e.RenameComparison("Rival", "Friend");
        Assert.Contains("Friend", e.Run.Comparisons);
        Assert.Equal(TimeSpan.FromMinutes(1), e.Run[0].Comparisons["Friend"].RealTime);
        e.RemoveComparison("Friend");
        Assert.DoesNotContain("Friend", e.Run.Comparisons);
    }
}

public class InputTests
{
    private static InputEvent[] Parse(string text, bool flush = true) => [.. new InputParser().Feed(Encoding.UTF8.GetBytes(text), flush)];

    [Theory]
    [InlineData("a", Keys.A, "a")]
    [InlineData("A", Keys.A | Keys.Shift, "A")]
    [InlineData("é", Keys.None, "é")]
    [InlineData("\x1b", Keys.Escape, null)]
    [InlineData("\x1b[A", Keys.Up, null)]
    [InlineData("\x1b[1;5C", Keys.Right | Keys.Control, null)]
    [InlineData("\x1bx", Keys.X | Keys.Alt, null)]
    [InlineData("\x13", Keys.S | Keys.Control, null)]
    [InlineData("\x1b[15~", Keys.F5, null)]
    [InlineData("\x1bOP", Keys.F1, null)]
    [InlineData("\x1b[57400;;49u", Keys.NumPad1, "1")]
    [InlineData("\x1b[57400;129u", Keys.NumPad1, null)]
    [InlineData("\x1b[97;5u", Keys.A | Keys.Control, null)]
    [InlineData("\x1b[97;2;65u", Keys.A | Keys.Shift, "A")]
    [InlineData("\x1b[27u", Keys.Escape, null)]
    public void KeysAreUnderstood(string bytes, Keys key, string text) => Assert.Equal(new KeyInput(key, text), Assert.Single(Parse(bytes)));

    [Fact]
    public void SequencesMayArriveInPieces()
    {
        var parser = new InputParser();
        Assert.Empty(parser.Feed("\x1b["u8));
        Assert.Equal(new KeyInput(Keys.Down), Assert.Single(parser.Feed("B"u8)));
        Assert.Empty(parser.Feed([0xC3]));
        Assert.Equal("ä", ((KeyInput)Assert.Single(parser.Feed([0xA4]))).Text);
    }

    [Fact]
    public void MouseFocusAndPaste()
    {
        InputEvent[] events = Parse("\x1b[<0;5;7M\x1b[<65;1;1M\x1b[O\x1b[200~a\rb\x1b[201~x");
        Assert.Equal(new MouseInput(4, 6, MouseAction.Down, MouseButtons.Left), events[0]);
        Assert.Equal(MouseAction.WheelDown, ((MouseInput)events[1]).Action);
        Assert.Equal(new FocusInput(false), events[2]);
        Assert.Equal(new PasteInput("a\nb"), events[3]);
        Assert.Equal("x", ((KeyInput)events[4]).Text);
    }

    [Fact]
    public void FramesOnlyContainWhatChanged()
    {
        var canvas = new Canvas(20, 5);
        canvas.Text(0, 0, "Hello", new Rgb(255, 255, 255));
        Cell[] before = canvas.Cells.ToArray();
        Assert.Empty(FrameWriter.Write(canvas, before, 20, true));
        canvas.Text(4, 0, "p", new Rgb(255, 0, 0));
        Assert.Equal("\x1b[1;5H\x1b[0m\x1b[38;2;255;0;0mp\x1b[0m\x1b[?25l", FrameWriter.Write(canvas, before, 20, true));
    }

    [Theory]
    [InlineData("日本語", 6)]
    [InlineData("ab́c", 3)]
    [InlineData("🎮", 2)]
    [InlineData("a\tb\x1b[31m", 6)]
    public void WidthOfText(string text, int width) => Assert.Equal(width, TextWidth.Measure(text));
}
