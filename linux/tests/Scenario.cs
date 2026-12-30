using LiveSplit.Model;
using LiveSplit.Model.Input;
using LiveSplit.Options;
using LiveSplit.UI;
using LiveSplit.UI.Components;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Xml;
using static LiveSplitLinux.Tests.Driver;

namespace LiveSplitLinux.Tests;

internal static class Scenario
{
    private static Size initial;
    // What the splits file says, read without LiveSplit.
    private static XmlNode expected;
    private static XmlNode Load(string path) { var x = new XmlDocument(); x.Load(path); return x["Run"]; }
    private static string SplitName(int i) => expected["Segments"].ChildNodes[i]["Name"].InnerText;
    private static int Attempts => int.Parse(expected["AttemptCount"].InnerText);

    private static void CloseDialog()
    {
        if (Dialog.CancelButton != null)
        {
            Dialog.CancelButton.PerformClick();
        }
        else
        {
            Dialog.Close();
        }
    }

    private static Button ButtonWith(string text) => Dialog.DescendantsAndSelf().OfType<Button>().First(b => b.Text == text);

    public static void Run(Driver d, string splits, string layout, string data, string only)
    {
        initial = d.Form.Size;
        expected = Load(splits);
        LiveSplitState State() => d.Form.CurrentState;
        ToolStripMenuItem Item(string name) => Get<ToolStripMenuItem>(d.Form, name);
        string work = Path.GetDirectoryName(splits);

        void Section(string name, Action add)
        {
            if (only.Length == 0 || only == name)
            {
                d.Do("== " + name, () => { });
                add();
            }
        }

        if (File.Exists(Path.Combine(data, "detailed.png")))
        {
            Section("rendering", () => Rendering(d, State, layout, data));
        }

        Section("files", () => Files(d, splits, layout, work, State));
        Section("timer", () => Timing(d, State));
        Section("hotkeys", () => Hotkeys(d, State));
        Section("server", () => Server(d, State));
        Section("menus", () => Menus(d, State, Item));
        Section("editor", () => SplitsEditor(d, State, Item));
        Section("settings", () => SettingsDialogs(d, State, Item));
        Section("components", () => Components(d, State, Item, work));
        Section("media", () => Media(d, State));
        Section("horizontal", () =>
        {
            d.Do("switch to horizontal", () =>
            {
                Item("editLayoutMenuItem").PerformClick();
            });
            d.Do("choose horizontal", () => Dialog.DescendantsAndSelf().OfType<RadioButton>().First(r => r.Text == "Horizontal").PerformClick());
            d.Do("accept", () => ButtonWith("OK").PerformClick());
            d.WaitFor("the window becomes wide", () => d.Form.Width > d.Form.Height);
            d.Shot("horizontal");
            d.Do("restore", () => d.Form.OpenLayoutFromFile(layout, true));
            d.WaitFor("the window becomes tall again", () => d.Form.Size == initial);
        });
        d.Do("nothing is left open", () => d.Check(Dialog == null, "a dialog is still open: " + Dialog?.Text));
    }

    #region Rendering
    /// <summary>Compares windows with the screenshots of the Windows version, pixel by pixel.</summary>
    private static void Rendering(Driver d, Func<LiveSplitState> state, string layout, string photos)
    {
        void Compare(string name, string file, double exact, double close, double mean)
        {
            using Bitmap a = Automation.Capture(d.Form), b = new(Path.Combine(photos, file));
            d.Equal(b.Size, a.Size, name + ": size");
            var differences = new List<int>();
            for (int y = 0; y < a.Height; y++)
            {
                for (int x = 0; x < a.Width; x++)
                {
                    Color p = a.GetPixel(x, y), q = b.GetPixel(x, y);
                    differences.Add(Math.Max(Math.Abs(p.R - q.R), Math.Max(Math.Abs(p.G - q.G), Math.Abs(p.B - q.B))));
                }
            }

            double same = 100.0 * differences.Count(v => v == 0) / differences.Count, near = 100.0 * differences.Count(v => v <= 1) / differences.Count, average = differences.Average();
            Console.WriteLine($"  {name}: {same:F2}% identical, {near:F2}% within 1/255, mean difference {average:F3}");
            d.Check(same >= exact && near >= close && average <= mean, $"{name} differs more from {file} than it used to");
        }

        d.Do("game time", () => state().CurrentTimingMethod = TimingMethod.GameTime);
        d.Do("compare the detailed layout", () => Compare("detailed layout", "detailed.png", 96.5, 99, 0.08));
        d.Do("load the default layout", () => d.Form.LoadDefaultLayout());
        d.Do("give it the size of the photo", () => d.Form.Size = new Size(286, 519));
        // The letters come from substitute fonts here, see RENDERING.md.
        d.Do("compare the default layout", () => Compare("default layout", "default.png", 88, 93, 2.8));
        d.Do("go back", () => { state().CurrentTimingMethod = TimingMethod.RealTime; d.Form.OpenLayoutFromFile(layout, true); });
        d.WaitFor("restored", () => d.Form.Size == initial);
    }
    #endregion

    #region Files
    private static void Files(Driver d, string splits, string layout, string work, Func<LiveSplitState> state)
    {
        d.Do("splits were loaded", () =>
        {
            IRun run = state().Run;
            d.Equal(expected["GameName"].InnerText, run.GameName, "game");
            d.Equal(Attempts, run.AttemptCount, "attempts");
            d.Equal(SplitName(0), run[0].Name, "first split");
            d.Check(run[0].Icon is { Width: > 0 }, "split icon");
            d.Equal(TimeSpan.Parse(expected["Segments"].LastChild.SelectSingleNode("SplitTimes/SplitTime[@name='Personal Best']/GameTime").InnerText), run[^1].PersonalBestSplitTime.GameTime, "PB");
        });
        d.Do("saving splits keeps everything", () =>
        {
            string copy = Path.Combine(work, "copy.lss");
            using (FileStream s = File.Create(copy))
            {
                new LiveSplit.Model.RunSavers.XMLRunSaver().Save(state().Run, s);
            }

            XmlNode a = Load(splits), b = Load(copy);
            d.Equal(a["Segments"].ChildNodes.Count, b["Segments"].ChildNodes.Count, "number of segments");
            d.Equal(a["AttemptHistory"].ChildNodes.Count, b["AttemptHistory"].ChildNodes.Count, "number of attempts");
            for (int i = 0; i < a["Segments"].ChildNodes.Count; i++)
            {
                XmlNode x = a["Segments"].ChildNodes[i], y = b["Segments"].ChildNodes[i];
                d.Equal(x["Name"].InnerText, y["Name"].InnerText, "segment name");
                d.Equal(x["Icon"].InnerText, y["Icon"].InnerText, $"icon data of {x["Name"].InnerText}");
                d.Equal(x["SegmentHistory"].InnerXml, y["SegmentHistory"].InnerXml, $"history of {x["Name"].InnerText}");
                d.Equal(x["SplitTimes"].InnerXml, y["SplitTimes"].InnerXml, $"times of {x["Name"].InnerText}");
            }
        });
        d.Do("saving a layout keeps everything", () =>
        {
            var original = new XmlDocument();
            original.Load(layout);
            using var stream = new MemoryStream();
            new LiveSplit.UI.LayoutSavers.XMLLayoutSaver().Save(state().Layout, stream);
            stream.Position = 0;
            var saved = new XmlDocument();
            saved.Load(stream);
            foreach (XmlNode n in original.SelectNodes("//*[not(*)]"))
            {
                string path = "";
                for (XmlNode p = n; p is XmlElement; p = p.ParentNode)
                {
                    int index = 1;
                    for (XmlNode q = p.PreviousSibling; q != null; q = q.PreviousSibling)
                    {
                        index += q.Name == p.Name ? 1 : 0;
                    }

                    path = $"/{p.Name}[{index}]{path}";
                }

                // Fonts and images are byte for byte what Windows wrote.
                XmlNode other = saved.SelectSingleNode(path);
                if (n.Name is not ("X" or "Y" or "Version"))
                {
                    d.Equal(n.InnerText, other?.InnerText, path);
                }
            }
        });
        d.Do("take a screenshot", () => Automation.Capture(d.Form).Save(Path.Combine(work, "shot.png")));
        d.Do("the clipboard works", () =>
        {
            // Wayland only lets windows with input focus copy, which a headless compositor never gives.
            if (Automation.VideoDriver == "wayland")
            {
                return;
            }

            Clipboard.SetText("1:23.45 − ok");
            d.Equal("1:23.45 − ok", Clipboard.GetText(), "clipboard");
        });
    }
    #endregion

    #region Timer and hotkeys
    private static void Timing(Driver d, Func<LiveSplitState> state)
    {
        ITimerModel Model() => Get<ITimerModel>(d.Form, "Model");
        d.Do("start", () => Model().Start());
        d.Do("running", () => d.Equal(TimerPhase.Running, state().CurrentPhase, "phase"));
        d.WaitFor("time passes", () => state().CurrentTime.RealTime > TimeSpan.FromSeconds(0.5));
        d.Do("split", () => Model().Split());
        d.Do("next split", () => d.Equal(1, state().CurrentSplitIndex, "split index"));
        d.Shot("running");
        d.WaitFor("double tap protection ends", () => state().CurrentTime.RealTime > TimeSpan.FromSeconds(1.2));
        d.Do("skip", () => Model().SkipSplit());
        d.Do("undo", () => Model().UndoSplit());
        d.Do("undo again", () => d.Equal(1, state().CurrentSplitIndex, "split index after undo"));
        d.Do("pause", () => Model().Pause());
        d.Do("paused", () => d.Equal(TimerPhase.Paused, state().CurrentPhase, "phase"));
        d.Shot("paused");
        d.WaitFor("wait", () => state().PauseTime != null);
        d.Do("resume", () => { Thread.Sleep(320); Model().Pause(); });
        d.Do("resumed", () => d.Equal(TimerPhase.Running, state().CurrentPhase, "phase"));
        d.Do("finish the run", () =>
        {
            state().Settings.HotkeyProfiles[state().CurrentHotkeyProfile].DoubleTapPrevention = false;
            while (state().CurrentPhase == TimerPhase.Running)
            {
                Model().Split();
            }
        });
        d.Do("ended", () => d.Equal(TimerPhase.Ended, state().CurrentPhase, "phase"));
        d.Shot("ended");
        d.Do("reset through the menu", () => Get<ToolStripMenuItem>(d.Form, "resetMenuItem").PerformClick());
        d.WaitFor("asked about updating the best times", () => Dialog?.Text == "Update Times?");
        d.Shot("question");
        d.Do("no", () => ButtonWith("No").PerformClick());
        d.WaitFor("reset", () => state().CurrentPhase == TimerPhase.NotRunning && Dialog == null);
        d.Do("one more attempt", () => d.Equal(Attempts + 1, state().Run.AttemptCount, "attempts"));
    }

    private static void Hotkeys(Driver d, Func<LiveSplitState> state)
    {
        void Press(Keys k) => Input.GlobalKeyboard.Simulate(k);
        d.Do("global hotkeys on", () =>
        {
            HotkeyProfile p = state().Settings.HotkeyProfiles[state().CurrentHotkeyProfile];
            p.GlobalHotkeysEnabled = true;
            p.DoubleTapPrevention = false;
            p.SplitKey = new KeyOrButton(Keys.NumPad1);
            p.ResetKey = new KeyOrButton(Keys.Control | Keys.R);
            d.Form.GetType().GetMethod("RefreshHotkeyHooks", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).Invoke(d.Form, null);
        });
        d.Do("start hotkey", () => Press(Keys.NumPad1));
        d.WaitFor("the hotkey started the timer", () => state().CurrentPhase == TimerPhase.Running);
        d.Do("another key", () => Press(Keys.NumPad5));
        d.Do("nothing happens", () => d.Equal(0, state().CurrentSplitIndex, "split index"));
        d.Do("reset hotkey with a modifier", () => Press(Keys.Control | Keys.R));
        d.WaitFor("the hotkey reset the timer", () => state().CurrentPhase == TimerPhase.NotRunning);
        d.Do("source", () => Console.WriteLine("  keyboard source: " + Input.GlobalKeyboard.Active));
    }
    #endregion

    #region Server
    private static string Outcome(Task<string> t) => !t.IsCompleted ? "no answer" : t.IsFaulted ? t.Exception.ToString() : t.Result;

    private static int FreePort()
    {
        var probe = new TcpListener(System.Net.IPAddress.Loopback, 0);
        probe.Start();
        int port = ((System.Net.IPEndPoint)probe.LocalEndpoint).Port;
        probe.Stop();
        return port;
    }

    private static void Server(Driver d, Func<LiveSplitState> state)
    {
        Task<string> talk = null;
        int port = FreePort();
        d.Do("start the TCP server", () => { state().Settings.ServerPort = port; Get<ToolStripMenuItem>(d.Form, "tcpServerMenuItem").PerformClick(); });
        d.Do("talk over TCP", () => talk = Task.Run(() =>
        {
            using var c = new TcpClient("127.0.0.1", port);
            using var w = new StreamWriter(c.GetStream()) { AutoFlush = true };
            using var r = new StreamReader(c.GetStream());
            string Ask(string q) { w.WriteLine(q); return r.ReadLine(); }
            w.Write("ping\r\ninitgametime\r\n");
            string all = r.ReadLine();
            w.WriteLine("starttimer");
            all += "|" + Ask("getcurrenttimerphase");
            w.WriteLine("setgametime 1:02.5");
            w.WriteLine("pausegametime");
            all += "|" + Ask("getcurrentgametime")[..8] + "|" + Ask("getcurrentsplitname");
            w.WriteLine("split");
            all += "|" + Ask("getsplitindex") + "|" + Ask("getlastsplitname");
            w.WriteLine("reset");
            return all + "|" + Ask("getcurrenttimerphase");
        }));
        d.WaitFor("TCP conversation finished", () => talk.IsCompleted);
        d.Do("answers", () => d.Equal($"pong|Running|00:01:02|{SplitName(0)}|1|{SplitName(0)}|NotRunning", Outcome(talk), "TCP answers"));
        d.Do("stop it", () => Get<ToolStripMenuItem>(d.Form, "tcpServerMenuItem").PerformClick());
        d.Do("start the WebSocket server", () => Get<ToolStripMenuItem>(d.Form, "webSocketMenuItem").PerformClick());
        d.Do("talk over WebSocket", () => talk = Task.Run(async () =>
        {
            using var c = new ClientWebSocket();
            await c.ConnectAsync(new Uri($"ws://127.0.0.1:{port}/livesplit"), CancellationToken.None);
            async Task<string> Ask(string q)
            {
                await c.SendAsync(Encoding.UTF8.GetBytes(q), WebSocketMessageType.Text, true, CancellationToken.None);
                var b = new byte[4096];
                WebSocketReceiveResult r = await c.ReceiveAsync(b, CancellationToken.None);
                return Encoding.UTF8.GetString(b, 0, r.Count);
            }

            return await Ask("ping") + "|" + await Ask("getgamename") + "|" + await Ask("getattemptcount");
        }));
        d.WaitFor("WebSocket conversation finished", () => talk.IsCompleted);
        d.Do("answers", () => d.Check(Outcome(talk).StartsWith($"pong|{expected["GameName"].InnerText}|"), "WebSocket answers: " + Outcome(talk)));
        d.Do("stop it", () => Get<ToolStripMenuItem>(d.Form, "webSocketMenuItem").PerformClick());
        d.Do("talk through the pipe", () => talk = Task.Run(() =>
        {
            using var p = new NamedPipeClientStream(".", "LiveSplit", PipeDirection.InOut);
            p.Connect(2000);
            var w = new StreamWriter(p) { AutoFlush = true };
            w.WriteLine("getcategoryname");
            return new StreamReader(p).ReadLine();
        }));
        d.WaitFor("pipe conversation finished", () => talk.IsCompleted);
        d.Do("answer", () => d.Equal(expected["CategoryName"].InnerText, Outcome(talk), "pipe answer"));
    }
    #endregion

    #region Dialogs
    private static void Menus(Driver d, Func<LiveSplitState> state, Func<string, ToolStripMenuItem> item)
    {
        ContextMenuStrip Menu() => Get<ContextMenuStrip>(d.Form, "RightClickMenu");
        d.Do("right click", () => Click(d.Form, 100, 300, MouseButtons.Right));
        d.WaitFor("the menu opens", () => Menu().Visible);
        d.Shot("menu");
        d.Do("hover over a submenu", () =>
        {
            ToolStripItem sub = item("comparisonMenuItem");
            Menu().Host.MouseMoved(new Point(40, sub.Bounds0.Y + 8));
        });
        d.WaitFor("the submenu opens", () => item("comparisonMenuItem").DropDown.Visible);
        d.Shot("submenu");
        d.Do("choose Game Time", () =>
        {
            ToolStripDropDown m = item("comparisonMenuItem").DropDown;
            var p = new Point(40, m.Items["GameTime"].Bounds0.Y + 8);
            m.Host.MouseMoved(p);
            m.Host.MouseButton(p, MouseButtons.Left, true, 1);
            m.Host.MouseButton(p, MouseButtons.Left, false, 1);
        });
        d.WaitFor("the timing method changed", () => state().CurrentTimingMethod == TimingMethod.GameTime && !Menu().Visible);
        d.Do("back", () => state().CurrentTimingMethod = TimingMethod.RealTime);
        foreach ((string menu, string name) in new[] { ("aboutMenuItem", "about"), ("shareMenuItem", "share") })
        {
            d.Do("open " + name, () => item(menu).PerformClick());
            d.WaitFor(name + " opened", () => Dialog != null);
            d.Shot(name);
            d.Do("close it", CloseDialog);
            d.WaitFor(name + " closed", () => Dialog == null);
        }
    }

    private static void SplitsEditor(Driver d, Func<LiveSplitState> state, Func<string, ToolStripMenuItem> item)
    {
        DataGridView Grid() => Find<DataGridView>(Dialog, "runGrid");
        void ClickCell(int c, int r, int clicks = 1)
        {
            Rectangle b = Grid().GetCellDisplayRectangle(c, r, false);
            Click(Grid(), b.X + 5, b.Y + 8, MouseButtons.Left, clicks);
        }

        int count = 0;
        d.Do("open the splits editor", () => { count = state().Run.Count; item("editSplitsMenuItem").PerformClick(); });
        d.WaitFor("it opens", () => Dialog != null);
        d.Shot("splits-editor");
        d.Do("rename a split", () => { ClickCell(1, 1); ClickCell(1, 1); });
        d.Do("type", () => Type("Renamed"));
        d.Do("the cell editor is over the cell", () => d.Equal(Grid().GetCellDisplayRectangle(1, 1, false).Y + 1, Grid().EditingControl?.Top ?? -1, "editor position"));
        d.Shot("splits-editor-editing");
        d.Do("commit", () => Key(Keys.Enter));
        d.Do("the name changed", () => d.Equal("Renamed", state().Run[1].Name, "name"));
        d.Do("edit a time", () => ClickCell(2, 0));
        d.Do("start typing", () => Type("31.5"));
        d.Do("commit", () => Key(Keys.Enter));
        d.Do("the time changed", () => d.Equal(TimeSpan.FromSeconds(31.5), state().Run[0].PersonalBestSplitTime.RealTime, "split time"));
        d.Do("insert a segment", () => { ClickCell(1, 3); ButtonWith("Insert Above").PerformClick(); });
        d.Do("one more", () => d.Equal(count + 1, state().Run.Count, "segments"));
        d.Do("change the attempts", () => { TextBox t = Find<TextBox>(Dialog, "tbxAttempts"); t.Focus(); t.SelectAll(); });
        d.Do("type a number", () => Type("77"));
        d.Do("leave the field", () => Find<TextBox>(Dialog, "tbxTimeOffset").Focus());
        d.Do("attempts changed", () => d.Equal(77, state().Run.AttemptCount, "attempts"));
        d.Do("game time tab", () => Find<TabControl>(Dialog, "tabControl").SelectedIndex = 1);
        d.Do("metadata tab", () => Find<TabControl>(Dialog, "tabControl").SelectedIndex = 2);
        d.Shot("splits-editor-info");
        d.Do("back", () => Find<TabControl>(Dialog, "tabControl").SelectedIndex = 0);
        d.Do("history", () => Find<Button>(Dialog, "btnToggleHistory").PerformClick());
        d.Shot("splits-editor-history");
        d.Do("cancel", CloseDialog);
        d.WaitFor("closed", () => Dialog == null);
        d.Do("everything is undone", () =>
        {
            d.Equal(SplitName(1), state().Run[1].Name, "name after cancelling");
            d.Equal(count, state().Run.Count, "segments after cancelling");
        });
    }

    private static void SettingsDialogs(Driver d, Func<LiveSplitState> state, Func<string, ToolStripMenuItem> item)
    {
        d.Do("open the settings", () => item("settingsMenuItem").PerformClick());
        d.WaitFor("they open", () => Dialog != null);
        d.Shot("settings");
        d.Do("focus the pause hotkey", () => Click(Find<TextBox>(Dialog, "txtPause")));
        d.Do("press a key", () => Input.GlobalKeyboard.Simulate(Keys.F9));
        d.Do("press it in the window too", () => Key(Keys.F9));
        d.WaitFor("the hotkey is shown", () => Find<TextBox>(Dialog, "txtPause").Text == "F9");
        d.Do("choose comparisons", () => ButtonWith("Choose Active Comparisons...").PerformClick());
        d.WaitFor("list opens", () => Dialog.Text.Contains("Comparisons"));
        d.Shot("comparisons");
        d.Do("close", CloseDialog);
        d.Do("cancel", CloseDialog);
        d.WaitFor("closed", () => Dialog == null);

        d.Do("open the layout editor", () => item("editLayoutMenuItem").PerformClick());
        d.WaitFor("it opens", () => Dialog != null);
        d.Shot("layout-editor");
        d.Do("open the layout settings", () => ButtonWith("Layout Settings").PerformClick());
        d.WaitFor("they open", () => Dialog.Text.Contains("Settings"));
        TabControl Tabs() => Dialog.DescendantsAndSelf().OfType<TabControl>().First(t => t.Name == "tabControl");
        for (int i = 0; i < 13; i++)
        {
            int tab = i;
            d.Do("tab " + i, () => Tabs().SelectedIndex = tab);
            d.Shot($"layout-settings-{i:00}");
        }

        d.Do("first tab", () => Tabs().SelectedIndex = 0);
        d.Do("open the font dialog", () => Dialog.DescendantsAndSelf().OfType<Button>().First(b => b.Text == "Choose..." && b.Visible).PerformClick());
        d.WaitFor("it opens", () => Dialog is CustomFontDialog.FontDialog);
        d.Shot("font");
        d.Do("close it", CloseDialog);
        d.Do("open the colour picker", () => Find<Button>(Dialog, "btnTextColor").PerformClick());
        d.WaitFor("it opens", () => Dialog.GetType().Name == "ColorPickerDialog");
        d.Shot("color");
        d.Do("close it", CloseDialog);
        d.Do("toggle shadows", () => Click(Find<CheckBox>(Dialog, "chkDropShadows"), 5));
        d.Do("applied live", () => d.Check(state().LayoutSettings.DropShadows, "drop shadows"));
        d.Do("cancel", CloseDialog);
        d.WaitFor("layout settings closed", () => Dialog?.Text.Contains("Editor") == true || Dialog is LiveSplit.View.LayoutEditorDialog);
        d.Do("cancel", CloseDialog);
        d.WaitFor("closed", () => Dialog == null);
        d.Do("reverted", () => d.Check(!state().LayoutSettings.DropShadows, "drop shadows were not reverted"));
    }
    #endregion

    #region Media
    /// <summary>Needs a directory with test.mp3, test.wav, test.ogg and test.mp4, see linux/test.sh.</summary>
    private static void Media(Driver d, Func<LiveSplitState> state)
    {
        string dir = Environment.GetEnvironmentVariable("LIVESPLIT_TEST_MEDIA");
        if (string.IsNullOrEmpty(dir))
        {
            return;
        }

        foreach (string file in new[] { "test.mp3", "test.wav", "test.ogg" })
        {
            NAudio.Wave.WaveOut player = null;
            d.Do("play " + file, () =>
            {
                var reader = new NAudio.Wave.AudioFileReader(Path.Combine(dir, file));
                d.Check(Math.Abs(reader.TotalTime.TotalSeconds - 1) < 0.15, $"length of {file}: {reader.TotalTime}");
                d.Check(reader.Samples.Max() > 0.05f, "silence in " + file);
                player = new NAudio.Wave.WaveOut();
                player.Init(reader);
                player.Play();
                d.Equal(NAudio.Wave.PlaybackState.Playing, player.PlaybackState, file);
            });
            d.WaitFor(file + " ends", () => player.PlaybackState == NAudio.Wave.PlaybackState.Stopped);
        }

        AxAXVLC.AxVLCPlugin2 vlc = null;
        d.Do("play a video", () =>
        {
            vlc = new AxAXVLC.AxVLCPlugin2 { Bounds = new Rectangle(0, 0, 320, 180) };
            d.Form.Controls.Add(vlc);
            vlc.playlist.add(Path.Combine(dir, "test.mp4"));
            vlc.playlist.play();
        });
        d.WaitFor("frames arrive", () => Get<Bitmap>(vlc, "frame") != null && vlc.input.time > 300, 8000);
        d.Shot("video");
        d.Do("seek", () => vlc.input.time = 1500);
        d.WaitFor("it moved", () => vlc.input.time >= 1400);
        d.Do("remove it", () => vlc.Dispose());
    }
    #endregion

    #region Components
    private static void Components(Driver d, Func<LiveSplitState> state, Func<string, ToolStripMenuItem> item, string work)
    {
        d.Do("all components are available", () =>
        {
            var wanted = "BlankSpace ComparisonTime Counter CurrentComparison Delta DetailedTimer Graph HotkeyIndicator ManualGameTime PossibleTimeSave PreviousSegment RunPrediction Sound Splits Subsplits SumOfBest Text TheRun Timer Title TotalPlaytime Video WorldRecord"
                .Split(' ').Select(n => $"LiveSplit.{n}.dll").ToHashSet();
            d.Check(wanted.SetEquals(ComponentManager.ComponentFactories.Keys), "components: " + string.Join(", ", wanted.Except(ComponentManager.ComponentFactories.Keys)));
        });
        foreach (LayoutMode mode in new[] { LayoutMode.Vertical, LayoutMode.Horizontal })
        {
            d.Do($"a {mode} layout with every component", () =>
            {
                ILayout l = state().Layout;
                l.Mode = mode;
                l.LayoutComponents.Clear();
                foreach (KeyValuePair<string, IComponentFactory> f in ComponentManager.ComponentFactories.OrderBy(f => f.Key))
                {
                    ILayoutComponent c = ComponentManager.LoadLayoutComponent(f.Key, state());
                    if (mode == LayoutMode.Vertical)
                    {
                        // Settings have to survive being written and read again.
                        var x = new XmlDocument();
                        XmlNode before = c.Component.GetSettings(x);
                        c.Component.SetSettings(before);
                        d.Equal(before.OuterXml, c.Component.GetSettings(x).OuterXml, "settings of " + f.Key);
                    }

                    l.LayoutComponents.Add(c);
                }

                (l.VerticalWidth, l.VerticalHeight, l.HorizontalWidth, l.HorizontalHeight) = (300, 1000, 1800, 60);
                d.Form.GetType().GetMethod("SetLayout", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).Invoke(d.Form, [l]);
            });
            d.Do("start", () => Get<ITimerModel>(d.Form, "Model").Start());
            d.WaitFor("a moment", () => state().CurrentTime.RealTime > TimeSpan.FromSeconds(0.4));
            d.Do("none of them crashed", () => d.Equal(23, state().Layout.LayoutComponents.Count, "components left"));
            d.Shot("all-" + mode.ToString().ToLowerInvariant());
            d.Do("stop", () => Get<ITimerModel>(d.Form, "Model").Reset(false));
        }

        d.Do("settings of every component", () => item("editLayoutMenuItem").PerformClick());
        d.Do("open them", () => ButtonWith("Layout Settings").PerformClick());
        TabControl Tabs() => Dialog.DescendantsAndSelf().OfType<TabControl>().First(t => t.Name == "tabControl");
        for (int i = 0; i < 24; i++)
        {
            int tab = i;
            d.Do("tab " + i, () => { if (tab < Tabs().TabCount) Tabs().SelectedIndex = tab; });
            d.Shot($"component-settings-{i:00}");
        }

        d.Do("close", CloseDialog);
        d.Do("close", CloseDialog);
        d.WaitFor("closed", () => Dialog == null);
        d.Do("restore the layout", () => d.Form.OpenLayoutFromFile(Path.Combine(work, "test.lsl"), true));
        d.WaitFor("restored", () => d.Form.Size == initial);
    }
    #endregion
}
