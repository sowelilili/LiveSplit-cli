using LiveSplit.Compat;
using LiveSplit.Options;
using LiveSplit.Tui.Terminal;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

namespace LiveSplit.Tui.Ui;

public enum Placement { Center, Right, Full, TopLeft }

/// <summary>Something that is stacked on top of the timer.</summary>
public abstract class Window
{
    public App App { get; internal set; }
    public string Title { get; set; } = "";
    public Placement Placement { get; set; } = Placement.Center;
    public bool Dims { get; set; } = true;
    public bool Closed { get; private set; }

    /// <summary>The area inside of the frame, as it was drawn last.</summary>
    public Rectangle Bounds { get; set; }

    /// <summary>Where the frame goes with <see cref="Placement.TopLeft"/>, if there is enough space.</summary>
    public Point Position { get; init; }

    /// <summary>The size without the border.</summary>
    public abstract Size Measure(Size available);
    public abstract void Draw(Canvas canvas);
    public virtual void OnKey(KeyInput key) { }
    public virtual void OnMouse(MouseInput mouse) { }
    public virtual void OnPaste(string text) { }
    public virtual bool HasFrame => true;

    /// <summary>Gets some air around the title and the keys if the look and the screen allow it.</summary>
    public virtual bool Airy => true;

    /// <summary>The content begins with a free line of its own.</summary>
    public virtual bool BeginsFree => false;
    /// <summary>Shown in the bottom border.</summary>
    public virtual string Hint => "";
    public void Close() => Closed = true;
    internal void Reopen() => Closed = false;
}

public sealed record Toast(string Text, Rgb Color, long Until);

/// <summary>The event loop, the window stack, and everything the backend wants from "the UI".</summary>
public sealed class App : IUiHost, IDisposable
{
    private readonly ConcurrentQueue<Action> queue = new();
    private readonly AutoResetEvent wake = new(false);
    private readonly Thread uiThread = Thread.CurrentThread;
    private readonly List<Window> windows = [];
    private readonly List<Toast> toasts = [];
    private readonly Stopwatch clock = Stopwatch.StartNew();
    private bool dirty = true;

    public TerminalDevice Device { get; private set; }
    public Window Main { get; set { field = value; value.App = this; } }
    public bool Focused { get; private set; } = true;
    public bool Quit { get; set; }

    /// <summary>It wasn't the user who ended the program.</summary>
    public bool TerminalLost { get; private set; }

    /// <summary>How long to wait between two frames when nothing happens.</summary>
    public Func<double> FrameInterval { get; set; } = () => 100;

    /// <summary>Called right before drawing.</summary>
    public Action Tick { get; set; }

    /// <summary>Gets every key first, no matter which window is open. Used to capture hotkeys.</summary>
    public Func<KeyInput, bool> KeyFilter { get; set; }

    public IReadOnlyList<Window> Windows => windows;
    public bool IsInDialog => windows.Count > 0;

    /// <summary>For tests and screenshots: decides what happens instead of waiting for input.</summary>
    public Func<Window, bool> Autopilot { get; set; }

    public Size ScreenSize { get; set; } = new(100, 36);

    public void Attach()
    {
        Device = new TerminalDevice(e => Post(() => Handle(e)));
        ScreenSize = new Size(Device.Width, Device.Height);
    }

    public void Invalidate()
    {
        dirty = true;
        wake.Set();
    }

    public void Toast(string text, Rgb? color = null)
    {
        lock (toasts)
        {
            toasts.RemoveAll(x => x.Text == text);
            toasts.Add(new Toast(text, color ?? Theme.Accent, clock.ElapsedMilliseconds + 2500 + (text.Length * 35)));
        }

        Invalidate();
    }

    // ---- Event loop ----

    public void Run() => Loop(() => Quit);

    private void Loop(Func<bool> done)
    {
        double next = 0;
        while (!done())
        {
            bool worked = RunPending(done);
            if (done())
            {
                return;
            }

            double now = clock.Elapsed.TotalMilliseconds;
            if (dirty || worked || now >= next)
            {
                dirty = false;
                next = now + FrameInterval();
                Render();
            }

            double wait = next - clock.Elapsed.TotalMilliseconds;
            if (wait > 0 && queue.IsEmpty && !dirty)
            {
                wake.WaitOne((int)Math.Ceiling(wait));
            }
        }
    }

    /// <summary>Works off everything that was handed to the UI thread, and tells whether there was anything.</summary>
    public bool RunPending(Func<bool> done = null)
    {
        bool worked = false;
        while (done?.Invoke() != true && queue.TryDequeue(out Action action))
        {
            worked = true;
            try
            {
                action();
            }
            catch (Exception ex)
            {
                Log.Error(ex);
                Toast(ex.Message, Theme.Bad);
            }
        }

        return worked;
    }

    private void Render()
    {
        try
        {
            Tick?.Invoke();
            if (Device != null)
            {
                ScreenSize = new Size(Device.Width, Device.Height);
                Device.Present(Compose());
            }
        }
        catch (Exception ex)
        {
            Log.Error(ex);
        }
    }

    public Canvas Compose()
    {
        var canvas = new Canvas(ScreenSize.Width, ScreenSize.Height);
        Main.Bounds = new Rectangle(Point.Empty, ScreenSize);
        Main.Draw(canvas);

        foreach (Window window in windows.ToArray())
        {
            canvas.HideCursor();
            Rectangle bounds = Arrange(window, ScreenSize);
            (int top, int bottom) = Edges(window, ScreenSize);
            window.Bounds = window.HasFrame ? new Rectangle(bounds.X + 1, bounds.Y + top, bounds.Width - 2, Math.Max(0, bounds.Height - top - bottom)) : bounds;
            if (window.Dims)
            {
                canvas.Dim(0.55, Theme.Current.Backdrop);
            }

            Canvas frame = canvas.View(bounds.X, bounds.Y, bounds.Width, bounds.Height);
            frame.Fill(Theme.Panel);
            if (window.HasFrame)
            {
                bool active = window == windows[^1];
                if (Theme.Current.Frameless)
                {
                    CutCorners(frame);
                }
                else
                {
                    frame.Box(0, 0, bounds.Width, bounds.Height, active ? Theme.Accent : Theme.Border, Theme.Panel);
                }

                if (window.Title.Length > 0)
                {
                    string title = TextWidth.Fit(window.Title, bounds.Width - 6);
                    frame.Text(2, top > 1 ? 1 : 0, " " + title + " ", !active ? Theme.Muted : Theme.Current.Frameless ? Theme.Accent : Theme.Text, Theme.Panel, Style.Bold);
                }

                if (window.Hint.Length > 0 && Theme.Current.Frameless)
                {
                    Look.Hints(frame, bounds.Width - 3, bounds.Height - (bottom > 1 ? 2 : 1), bounds.Width - 6, window.Hint);
                }
                else if (window.Hint.Length > 0)
                {
                    string hint = TextWidth.Fit(window.Hint, bounds.Width - 6);
                    frame.Text(bounds.Width - TextWidth.Measure(hint) - 4, bounds.Height - 1, " " + hint + " ", Theme.Muted, Theme.Panel);
                }
            }

            window.Draw(canvas.View(window.Bounds.X, window.Bounds.Y, window.Bounds.Width, window.Bounds.Height));
        }

        DrawToasts(canvas);
        return canvas;
    }

    /// <summary>A surface that only differs from what's below by its tone.</summary>
    private static void CutCorners(Canvas c)
    {
        // The windows were cleared before, so what was below is gone. The backdrop is close enough for a quarter of a cell.
        Rgb below = Theme.Current.Backdrop ?? Rgb.TerminalBackground;
        foreach ((int x, int y, string glyph) in new[] { (0, 0, "▟"), (c.Width - 1, 0, "▙"), (0, c.Height - 1, "▜"), (c.Width - 1, c.Height - 1, "▛") })
        {
            c.Set(x, y, glyph, Theme.Panel, below);
        }
    }

    /// <summary>How many rows at the top and bottom don't belong to the content.</summary>
    private static (int top, int bottom) Edges(Window window, Size screen)
        => !window.HasFrame ? (0, 0) : Theme.Current.Frameless && window.Airy && screen.Height >= 30 ? (window.Title.Length == 0 ? 1 : window.BeginsFree ? 2 : 3, window.Hint.Length > 0 ? 3 : 1) : (1, 1);

    private static Rectangle Arrange(Window window, Size screen)
    {
        int frame = window.HasFrame ? 2 : 0;
        (int top, int bottom) = Edges(window, screen);
        Size size = window.Measure(new Size(screen.Width - frame, screen.Height - top - bottom));
        int w = Math.Min(screen.Width, size.Width + frame), h = Math.Min(screen.Height, size.Height + top + bottom);
        return window.Placement switch
        {
            Placement.Full => new Rectangle(0, 0, screen.Width, screen.Height),
            Placement.Right => new Rectangle(screen.Width - w, 0, w, screen.Height),
            Placement.TopLeft => new Rectangle(Math.Clamp(window.Position.X, 0, screen.Width - w), Math.Clamp(window.Position.Y, 0, screen.Height - h), w, h),
            _ => new Rectangle((screen.Width - w) / 2, (screen.Height - h) / 2, w, h)
        };
    }

    private void DrawToasts(Canvas canvas)
    {
        lock (toasts)
        {
            toasts.RemoveAll(x => x.Until < clock.ElapsedMilliseconds);
            int y = 1;
            foreach (Toast toast in toasts.TakeLast(4))
            {
                List<string> lines = TextWidth.Wrap(toast.Text, Math.Clamp(canvas.Width - 8, 10, 56));
                int width = lines.Max(TextWidth.Measure) + 4;
                int x = canvas.Width - width - 1;
                canvas.Fill(x, y, width, lines.Count, Theme.PanelAlt);
                for (int i = 0; i < lines.Count; i++)
                {
                    canvas.Set(x, y + i, "▌", toast.Color);
                    canvas.Text(x + 2, y + i, lines[i], Theme.Text);
                }

                y += lines.Count + 1;
            }
        }
    }

    public void Handle(InputEvent e)
    {
        dirty = true;
        Window target = windows.Count > 0 ? windows[^1] : Main;
        switch (e)
        {
            case null:
                TerminalLost = !Quit;
                Quit = true;
                windows.ForEach(x => x.Close());
                break;
            case FocusInput focus:
                Focused = focus.Focused;
                break;
            case KeyInput key when KeyFilter?.Invoke(key) == true:
                break;
            case KeyInput { Code: Keys.L, Ctrl: true }:
                Device?.Redraw();
                break;
            case KeyInput key:
                target.OnKey(key);
                break;
            case PasteInput paste:
                target.OnPaste(paste.Text);
                break;
            case MouseInput mouse:
                target.OnMouse(mouse with { X = mouse.X - target.Bounds.X, Y = mouse.Y - target.Bounds.Y });
                break;
        }
    }

    /// <summary>Shows a window on top and returns when it is closed. The timer keeps running below.</summary>
    public T ShowModal<T>(T window) where T : Window
    {
        window.App = this;
        window.Reopen();
        windows.Add(window);
        dirty = true;
        try
        {
            if (Autopilot != null)
            {
                Compose();
                if (Autopilot(window))
                {
                    return window;
                }
            }

            Loop(() => window.Closed || Quit);
            return window;
        }
        finally
        {
            windows.Remove(window);
            dirty = true;
        }
    }

    // ---- Dialogs ----

    public DialogResult Ask(string text, string title, MessageBoxButtons buttons = MessageBoxButtons.OK, MessageBoxIcon icon = MessageBoxIcon.None)
        => ShowModal(new MessageWindow(text, title, buttons, icon)).Result;

    public void Error(string text) => Ask(text, "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
    public bool Confirm(string text, string title) => Ask(text, title, MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes;

    /// <summary>Returns null if it was cancelled.</summary>
    public string Prompt(string title, string label, string initial = "", bool secret = false)
        => ShowModal(new PromptWindow(title, label, initial, secret)).Result;

    /// <summary>Returns -1 if it was cancelled.</summary>
    public int Pick(string title, IReadOnlyList<string> items, int selected = 0)
        => ShowModal(new PickWindow(title, items, selected)).Result;

    /// <summary>Runs something slow in the background while showing that it's happening.</summary>
    public T Wait<T>(string text, Func<T> work)
    {
        var window = new WaitWindow(text);
        T result = default;
        Exception error = null;
        var task = System.Threading.Tasks.Task.Run(() =>
        {
            try
            {
                result = work();
            }
            catch (Exception ex)
            {
                error = ex;
            }

            Post(window.Close);
        });
        ShowModal(window);
        if (!task.IsCompleted)
        {
            throw new OperationCanceledException();
        }

        return error != null ? throw new InvalidOperationException(error.Message, error) : result;
    }

    // ---- IUiHost ----

    public bool IsUiThread => Thread.CurrentThread == uiThread;

    public void Post(Action action)
    {
        queue.Enqueue(action);
        wake.Set();
    }

    public void Send(Action action)
    {
        if (IsUiThread)
        {
            action();
            return;
        }

        using var done = new ManualResetEventSlim();
        Exception error = null;
        Post(() =>
        {
            try
            {
                action();
            }
            catch (Exception ex)
            {
                error = ex;
            }
            finally
            {
                done.Set();
            }
        });
        done.Wait();
        if (error != null)
        {
            throw new InvalidOperationException(error.Message, error);
        }
    }

    public DialogResult ShowMessage(string text, string caption, MessageBoxButtons buttons, MessageBoxIcon icon) => Ask(text, caption, buttons, icon);

    public string PickFile(FileDialog dialog, bool save)
    {
        string folder = Directory.Exists(dialog.InitialDirectory) ? dialog.InitialDirectory : LastFolder;
        string path = ShowModal(new FileWindow(
            dialog.Title is { Length: > 0 } title ? title : save ? "Save As" : "Open File", folder, dialog.Extensions, save, Path.GetFileName(dialog.FileName))).Result;
        if (path != null)
        {
            LastFolder = Path.GetDirectoryName(path);
        }

        return path;
    }

    public string LastFolder { get; set; } = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    public string PickFolder(string initial) => Prompt("Choose Folder", "Path:", initial);
    public Color? PickColor(Color initial) => ShowModal(new ColorWindow(initial)).Result;
    public Font PickFont(Font initial)
    {
        string name = Prompt("Font", "The terminal decides which font is shown, but the layout still carries one for\nother versions of LiveSplit. Name:", initial?.Name ?? "Segoe UI");
        return string.IsNullOrWhiteSpace(name) ? null : new Font(name, initial?.Size ?? 16, initial?.Style ?? 0, initial?.Unit ?? GraphicsUnit.Pixel);
    }

    public DialogResult ShowDialog(Form form)
    {
        var window = new FormWindow(form.Text, () => ControlForm.Build(form)) { HasButtons = false, Tag = form };
        form.PerformLoad();
        form.PerformShown();
        ShowModal(window);
        return form.DialogResult;
    }

    /// <summary>Windows that shouldn't open, as someone else shows what's in them.</summary>
    public Func<Form, bool> Embeds { get; set; }

    public void Show(Form form) => Post(() =>
    {
        if (Embeds?.Invoke(form) != true)
        {
            ShowDialog(form);
        }
    });
    public void Close(Form form) => windows.OfType<FormWindow>().FirstOrDefault(x => x.Tag == form)?.Close();
    public void CopyText(string text)
    {
        Device?.CopyToClipboard(text);
        Toast("Copied to the clipboard.");
    }

    public void CopyImage(System.Drawing.Image image)
    {
        // Terminals can only put text into the clipboard. Desktop tools can do images.
        string tool = ProgramFinder.Find("wl-copy", "xclip");
        if (tool == null)
        {
            return;
        }

        string file = Path.Combine(Path.GetTempPath(), $"livesplit-{Environment.ProcessId}.png");
        image.Save(file);
        try
        {
            var info = new ProcessStartInfo(tool) { RedirectStandardInput = true, UseShellExecute = false };
            foreach (string argument in tool.EndsWith("xclip") ? new[] { "-selection", "clipboard", "-t", "image/png" } : ["--type", "image/png"])
            {
                info.ArgumentList.Add(argument);
            }

            using var process = Process.Start(info);
            process.StandardInput.BaseStream.Write(File.ReadAllBytes(file));
            process.StandardInput.Close();
            Post(() => Toast("The screenshot was copied to the clipboard."));
        }
        finally
        {
            File.Delete(file);
        }
    }

    public void OpenUrl(string url)
    {
        string tool = ProgramFinder.Find("xdg-open", "open", "wslview");
        bool desktop = OperatingSystem.IsMacOS() || Environment.GetEnvironmentVariable("DISPLAY") != null || Environment.GetEnvironmentVariable("WAYLAND_DISPLAY") != null;
        if (tool != null && desktop)
        {
            ProgramFinder.Start(tool, url);
        }
        else
        {
            Post(() =>
            {
                Device?.CopyToClipboard(url);
                Ask($"Open this address in a browser. It was also copied to the clipboard.\n\n{url}", "Open Website");
            });
        }
    }

    public void Dispose() => Device?.Dispose();
}
