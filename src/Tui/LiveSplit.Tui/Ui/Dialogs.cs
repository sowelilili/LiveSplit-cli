using LiveSplit.Tui.Terminal;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace LiveSplit.Tui.Ui;

public sealed class MessageWindow : Window
{
    private readonly string text;
    private readonly (string label, char key, DialogResult result)[] buttons;
    private readonly MessageBoxIcon icon;
    private int selected, scroll;
    private List<string> lines = [];
    public DialogResult Result { get; private set; }

    public MessageWindow(string text, string title, MessageBoxButtons buttons, MessageBoxIcon icon)
    {
        this.text = text.Trim();
        this.icon = icon;
        Title = title;
        this.buttons = buttons switch
        {
            MessageBoxButtons.OKCancel => [("OK", 'o', DialogResult.OK), ("Cancel", 'c', DialogResult.Cancel)],
            MessageBoxButtons.YesNo => [("Yes", 'y', DialogResult.Yes), ("No", 'n', DialogResult.No)],
            MessageBoxButtons.YesNoCancel => [("Yes", 'y', DialogResult.Yes), ("No", 'n', DialogResult.No), ("Cancel", 'c', DialogResult.Cancel)],
            MessageBoxButtons.RetryCancel => [("Retry", 'r', DialogResult.Retry), ("Cancel", 'c', DialogResult.Cancel)],
            MessageBoxButtons.AbortRetryIgnore => [("Abort", 'a', DialogResult.Abort), ("Retry", 'r', DialogResult.Retry), ("Ignore", 'i', DialogResult.Ignore)],
            _ => [("OK", 'o', DialogResult.OK)]
        };
        Result = this.buttons[^1].result;
    }

    public override bool BeginsFree => true;
    public override Size Measure(Size available)
    {
        lines = TextWidth.Wrap(text, Math.Min(available.Width - 8, 64));
        int width = Math.Max(lines.Max(TextWidth.Measure) + 7, buttons.Sum(x => x.label.Length + 6) + 4);
        return new Size(Math.Max(width, TextWidth.Measure(Title) + 6), Math.Min(available.Height, lines.Count + 4));
    }

    public override void Draw(Canvas c)
    {
        (string glyph, Rgb color) = icon switch
        {
            MessageBoxIcon.Error => ("✖", Theme.Bad),
            MessageBoxIcon.Warning => ("▲", Theme.Warning),
            MessageBoxIcon.Question => ("?", Theme.Accent),
            MessageBoxIcon.Information => ("i", Theme.Accent),
            _ => ("", Theme.Accent)
        };
        c.Text(2, 1, glyph, color, null, Style.Bold);
        int visible = c.Height - 4;
        scroll = Math.Clamp(scroll, 0, Math.Max(0, lines.Count - visible));
        for (int i = 0; i < Math.Min(visible, lines.Count); i++)
        {
            c.Text(glyph.Length > 0 ? 5 : 3, 1 + i, lines[i + scroll], Theme.Text);
        }

        int x = c.Width - buttons.Sum(b => b.label.Length + 6) - 1;
        for (int i = 0; i < buttons.Length; i++)
        {
            bool on = i == selected;
            c.Text(x, c.Height - 2, $"  {buttons[i].label}  ", on ? Theme.Panel : Theme.Text, on ? Theme.Accent : Theme.Input, on ? Style.Bold : 0);
            x += buttons[i].label.Length + 6;
        }
    }

    private void Finish(DialogResult result)
    {
        Result = result;
        Close();
    }

    public override void OnKey(KeyInput key)
    {
        switch (key.Code)
        {
            case Keys.Left or Keys.Up when lines.Count <= Bounds.Height - 4 || key.Code == Keys.Left:
                selected = (selected + buttons.Length - 1) % buttons.Length;
                break;
            case Keys.Right or Keys.Tab:
                selected = (selected + 1) % buttons.Length;
                break;
            case Keys.Up or Keys.PageUp:
                scroll -= key.Code == Keys.Up ? 1 : 10;
                break;
            case Keys.Down or Keys.PageDown:
                scroll += key.Code == Keys.Down ? 1 : 10;
                break;
            case Keys.Enter or Keys.Space:
                Finish(buttons[selected].result);
                break;
            case Keys.Escape:
                Finish(buttons[^1].result);
                break;
            default:
                foreach (var b in buttons.Where(x => key.Text?.ToLowerInvariant() == x.key.ToString()))
                {
                    Finish(b.result);
                }

                break;
        }
    }

    public override void OnMouse(MouseInput m)
    {
        if (m.Action is MouseAction.WheelUp or MouseAction.WheelDown)
        {
            scroll += m.Action == MouseAction.WheelUp ? -2 : 2;
        }

        if (m.Action != MouseAction.Down || m.Y != Bounds.Height - 2)
        {
            return;
        }

        int x = Bounds.Width - buttons.Sum(b => b.label.Length + 6) - 1;
        foreach (var b in buttons)
        {
            if (m.X >= x && m.X < x + b.label.Length + 4)
            {
                Finish(b.result);
            }

            x += b.label.Length + 6;
        }
    }
}

public sealed class WaitWindow(string text) : Window
{
    public override Size Measure(Size available) => new(TextWidth.Measure(text) + 8, 3);
    public override void Draw(Canvas c)
    {
        string[] frames = ["⠋", "⠙", "⠹", "⠸", "⠼", "⠴", "⠦", "⠧", "⠇", "⠏"];
        c.Text(2, 1, frames[Environment.TickCount64 / 80 % frames.Length], Theme.Accent);
        c.Text(5, 1, text, Theme.Text);
    }

    public override string Hint => "Esc cancels";
    public override void OnKey(KeyInput key)
    {
        if (key.Code == Keys.Escape)
        {
            Close();
        }
    }
}

public sealed class PromptWindow : Window
{
    private readonly string[] label;
    private readonly LineEditor editor;
    public string Result { get; private set; }

    public PromptWindow(string title, string label, string initial, bool secret)
    {
        Title = title;
        this.label = label.Split('\n');
        editor = new LineEditor(initial) { Secret = secret };
    }

    public override string Hint => "Enter accepts · Esc cancels";
    public override bool BeginsFree => true;
    public override Size Measure(Size available) => new(Math.Min(available.Width, Math.Max(64, label.Max(TextWidth.Measure) + 4)), label.Length + 4);
    public override void Draw(Canvas c)
    {
        for (int i = 0; i < label.Length; i++)
        {
            c.Text(2, 1 + i, label[i], Theme.Muted);
        }

        editor.Draw(c, 2, label.Length + 2, c.Width - 4);
    }

    public override void OnPaste(string text) => editor.Insert(text.Trim());
    public override void OnKey(KeyInput key)
    {
        if (key.Code == Keys.Enter)
        {
            Result = editor.Text;
            Close();
        }
        else if (key.Code == Keys.Escape)
        {
            Close();
        }
        else
        {
            editor.OnKey(key);
        }
    }
}

/// <summary>Keeps the selected row of a list in view.</summary>
public struct ListScroll
{
    public int Offset;
    public void Follow(int selected, int visible, int count)
    {
        visible = Math.Max(1, visible);
        Offset = Math.Clamp(Offset, selected - visible + 1, Math.Max(0, selected));
        Offset = Math.Clamp(Offset, 0, Math.Max(0, count - visible));
    }

    public static void DrawBar(Canvas c, int x, int y, int height, int offset, int visible, int count)
    {
        if (count <= visible)
        {
            return;
        }

        int size = Math.Max(1, height * visible / count), position = (height - size) * offset / Math.Max(1, count - visible);
        for (int i = 0; i < height; i++)
        {
            if (Theme.Current.Frameless)
            {
                if (i >= position && i < position + size)
                {
                    c.Set(x, y + i, "▐", Theme.Faint);
                }

                continue;
            }

            c.Set(x, y + i, i >= position && i < position + size ? "┃" : "│", i >= position && i < position + size ? Theme.Muted : Theme.Border);
        }
    }
}

/// <summary>A list to choose from. Typing filters it.</summary>
public sealed class PickWindow : Window
{
    private readonly IReadOnlyList<string> items;
    private readonly LineEditor filter = new();
    private List<int> shown;
    private int cursor;
    private ListScroll scroll;
    public int Result { get; private set; } = -1;

    public PickWindow(string title, IReadOnlyList<string> items, int selected)
    {
        Title = title;
        this.items = items;
        shown = [.. Enumerable.Range(0, items.Count)];
        cursor = Math.Max(0, selected);
    }

    public override string Hint => "Type to filter";
    public override Size Measure(Size available)
        => new(Math.Clamp(items.Count == 0 ? 0 : items.Max(TextWidth.Measure) + 6, 36, Math.Min(90, available.Width)), Math.Min(available.Height, Math.Clamp(items.Count, 3, 22) + 2));

    public override void Draw(Canvas c)
    {
        c.Text(1, 0, "›", Theme.Accent);
        filter.Draw(c, 3, 0, c.Width - 4);
        int visible = c.Height - 2;
        scroll.Follow(cursor, visible, shown.Count);
        for (int i = 0; i < visible && i + scroll.Offset < shown.Count; i++)
        {
            bool on = i + scroll.Offset == cursor;
            if (on)
            {
                c.Fill(0, i + 2, c.Width - 1, 1, Theme.Selection);
            }

            c.Text(2, i + 2, TextWidth.Fit(items[shown[i + scroll.Offset]], c.Width - 4), on ? Theme.Text : Theme.Muted, null, on ? Style.Bold : 0);
        }

        if (shown.Count == 0)
        {
            c.Text(2, 2, "Nothing found.", Theme.Faint);
        }

        ListScroll.DrawBar(c, c.Width - 1, 2, visible, scroll.Offset, visible, shown.Count);
    }

    private void Filter()
    {
        string[] words = filter.Text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        shown = [.. Enumerable.Range(0, items.Count).Where(i => words.All(w => items[i].Contains(w, StringComparison.CurrentCultureIgnoreCase)))];
        cursor = 0;
    }

    public override void OnPaste(string text)
    {
        filter.Insert(text);
        Filter();
    }

    public override void OnKey(KeyInput key)
    {
        int page = Math.Max(1, Bounds.Height - 3);
        switch (key.Code)
        {
            case Keys.Escape:
                Close();
                return;
            case Keys.Enter when shown.Count > 0:
                Result = shown[cursor];
                Close();
                return;
            case Keys.Up: cursor--; break;
            case Keys.Down: cursor++; break;
            case Keys.PageUp: cursor -= page; break;
            case Keys.PageDown: cursor += page; break;
            default:
                if (filter.OnKey(key))
                {
                    Filter();
                }

                break;
        }

        cursor = Math.Clamp(cursor, 0, Math.Max(0, shown.Count - 1));
    }

    public override void OnMouse(MouseInput m)
    {
        if (m.Action is MouseAction.WheelUp or MouseAction.WheelDown)
        {
            cursor = Math.Clamp(cursor + (m.Action == MouseAction.WheelUp ? -3 : 3), 0, Math.Max(0, shown.Count - 1));
        }
        else if (m.Action == MouseAction.Down && m.Y >= 2 && m.Y - 2 + scroll.Offset < shown.Count)
        {
            Result = shown[m.Y - 2 + scroll.Offset];
            Close();
        }
    }
}

public sealed class FileWindow : Window
{
    private sealed record Entry(string Name, string Path, bool IsFolder);
    private readonly string[] extensions;
    private readonly bool save;
    private readonly LineEditor name;
    private string folder;
    private List<Entry> all = [], shown = [];
    private int cursor;
    private bool showAll;
    private ListScroll scroll;
    public string Result { get; private set; }

    public FileWindow(string title, string folder, string[] extensions, bool save, string fileName)
    {
        Title = title;
        this.extensions = extensions;
        this.save = save;
        this.folder = Directory.Exists(folder) ? Path.GetFullPath(folder) : Environment.CurrentDirectory;
        name = new LineEditor(save ? fileName : "");
        Read();
    }

    public override string Hint => $"Tab completes · Ctrl+A {(showAll ? "matching" : "all")} files · Esc cancels";
    public override Size Measure(Size available) => new(Math.Min(84, available.Width), Math.Min(26, available.Height));

    private void Read()
    {
        try
        {
            var options = new EnumerationOptions { IgnoreInaccessible = true, AttributesToSkip = FileAttributes.Hidden | FileAttributes.System };
            all = [
                .. new DirectoryInfo(folder).EnumerateDirectories("*", options).OrderBy(x => x.Name, StringComparer.CurrentCultureIgnoreCase).Select(x => new Entry(x.Name + "/", x.FullName, true)),
                .. new DirectoryInfo(folder).EnumerateFiles("*", options)
                    .Where(x => showAll || extensions.Length == 0 || extensions.Contains(x.Extension, StringComparer.OrdinalIgnoreCase))
                    .OrderBy(x => x.Name, StringComparer.CurrentCultureIgnoreCase).Select(x => new Entry(x.Name, x.FullName, false))];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            all = [];
        }

        if (Path.GetDirectoryName(folder) is { } parent)
        {
            all.Insert(0, new Entry("../", parent, true));
        }

        cursor = Math.Min(1, all.Count - 1);
        Filter();
    }

    private void Filter()
    {
        string text = save ? "" : name.Text;
        shown = text.Contains('/') || text.StartsWith('~') ? all : [.. all.Where(x => text.Length == 0 || x.Name.Contains(text, StringComparison.CurrentCultureIgnoreCase))];
        cursor = Math.Clamp(cursor, 0, Math.Max(0, shown.Count - 1));
    }

    public override void Draw(Canvas c)
    {
        string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        string shownFolder = home.Length > 1 && folder.StartsWith(home) ? "~" + folder[home.Length..] : folder;
        c.Text(2, 0, TextWidth.Fit(shownFolder, c.Width - 4), Theme.Accent, null, Style.Bold);
        int visible = c.Height - 4;
        scroll.Follow(cursor, visible, shown.Count);
        for (int i = 0; i < visible && i + scroll.Offset < shown.Count; i++)
        {
            Entry e = shown[i + scroll.Offset];
            bool on = i + scroll.Offset == cursor;
            if (on)
            {
                c.Fill(0, i + 1, c.Width - 1, 1, Theme.Selection);
            }

            c.Text(2, i + 1, TextWidth.Fit(e.Name, c.Width - 4), on ? Theme.Text : e.IsFolder ? Theme.Muted : Theme.Text, null, on ? Style.Bold : 0);
        }

        ListScroll.DrawBar(c, c.Width - 1, 1, visible, scroll.Offset, visible, shown.Count);
        c.Text(2, c.Height - 2, save ? "Name:" : "Filter or path:", Theme.Muted);
        name.Draw(c, save ? 8 : 18, c.Height - 2, c.Width - (save ? 10 : 20));
    }

    public override void OnPaste(string text)
    {
        name.Set(text.Trim().Trim('\'', '"'));
        Filter();
    }

    private void Enter(string path)
    {
        folder = path;
        if (!save)
        {
            name.Set("");
        }

        Read();
    }

    private void Accept(string path)
    {
        if (save)
        {
            if (extensions.Length > 0 && !extensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase))
            {
                path += extensions[0];
            }

            if (File.Exists(path) && !App.Confirm($"{Path.GetFileName(path)} already exists.\nDo you want to replace it?", "Confirm Save As"))
            {
                return;
            }
        }

        Result = path;
        Close();
    }

    private string Typed()
    {
        string text = name.Text.StartsWith('~') ? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) + name.Text[1..] : name.Text;
        return Path.GetFullPath(Path.Combine(folder, text));
    }

    public override void OnKey(KeyInput key)
    {
        int page = Math.Max(1, Bounds.Height - 5);
        switch (key.Code)
        {
            case Keys.Escape:
                Close();
                return;
            case Keys.A when key.Ctrl:
                showAll = !showAll;
                Read();
                return;
            case Keys.Up: cursor--; break;
            case Keys.Down: cursor++; break;
            case Keys.PageUp: cursor -= page; break;
            case Keys.PageDown: cursor += page; break;
            case Keys.Back when name.Text.Length == 0 && Path.GetDirectoryName(folder) is { } parent:
                Enter(parent);
                return;
            case Keys.Tab when shown.Count > 0:
                Entry e = shown[cursor];
                if (e.IsFolder)
                {
                    Enter(e.Path);
                }
                else
                {
                    name.Set(e.Name);
                }

                return;
            case Keys.Enter:
                bool typedPath = name.Text.Contains('/') || name.Text.StartsWith('~');
                if (typedPath || (save && name.Text.Length > 0 && !(shown.Count > 0 && shown[cursor].IsFolder && moved)))
                {
                    string path = Typed();
                    if (Directory.Exists(path))
                    {
                        Enter(path);
                    }
                    else if (save || File.Exists(path))
                    {
                        Accept(path);
                    }
                    else
                    {
                        App.Toast("That file doesn't exist.", Theme.Bad);
                    }
                }
                else if (shown.Count > 0)
                {
                    if (shown[cursor].IsFolder)
                    {
                        Enter(shown[cursor].Path);
                    }
                    else
                    {
                        Accept(shown[cursor].Path);
                    }
                }

                moved = false;
                return;
            default:
                if (name.OnKey(key))
                {
                    moved = false;
                    Filter();
                }

                return;
        }

        moved = true;
        cursor = Math.Clamp(cursor, 0, Math.Max(0, shown.Count - 1));
    }

    private bool moved;

    public override void OnMouse(MouseInput m)
    {
        if (m.Action is MouseAction.WheelUp or MouseAction.WheelDown)
        {
            cursor = Math.Clamp(cursor + (m.Action == MouseAction.WheelUp ? -3 : 3), 0, Math.Max(0, shown.Count - 1));
        }
        else if (m.Action == MouseAction.Down && m.Y >= 1 && m.Y - 1 + scroll.Offset < shown.Count && m.Y < Bounds.Height - 3)
        {
            int index = m.Y - 1 + scroll.Offset;
            if (index == cursor || shown[index].IsFolder)
            {
                cursor = index;
                Entry e = shown[index];
                if (e.IsFolder)
                {
                    Enter(e.Path);
                }
                else
                {
                    Accept(e.Path);
                }
            }
            else
            {
                cursor = index;
                if (save)
                {
                    name.Set(shown[index].Name);
                }
            }
        }
    }
}

public sealed class ColorWindow : Window
{
    private readonly double[] hsva = new double[4];
    private readonly Color initial;
    private int row;
    private LineEditor hex;
    public Color? Result { get; private set; }

    public ColorWindow(Color initial)
    {
        Title = "Color";
        this.initial = initial;
        Load(initial);
    }

    private void Load(Color c)
    {
        UI.ColorExtensions.ToHSV(c, out hsva[0], out hsva[1], out hsva[2]);
        hsva[3] = c.A / 255.0;
    }

    private Color Current
    {
        get
        {
            Color c = UI.ColorExtensions.FromHSV(hsva[0], hsva[1], hsva[2]);
            return Color.FromArgb((int)Math.Round(hsva[3] * 255), c.R, c.G, c.B);
        }
    }

    public override string Hint => "←→ adjust · # hex · Enter accepts";
    public override bool BeginsFree => true;
    public override Size Measure(Size available) => new(Math.Min(60, available.Width), 13);

    public override void Draw(Canvas c)
    {
        string[] names = ["Hue", "Saturation", "Brightness", "Opacity"];
        int left = 14, width = c.Width - left - 8;
        for (int i = 0; i < 4; i++)
        {
            int y = 1 + (i * 2);
            c.Text(2, y, names[i], row == i ? Theme.Text : Theme.Muted, null, row == i ? Style.Bold : 0);
            for (int x = 0; x < width; x++)
            {
                double t = (double)x / (width - 1);
                Color s = i switch
                {
                    0 => UI.ColorExtensions.FromHSV(t * 359, 1, 1),
                    1 => UI.ColorExtensions.FromHSV(hsva[0], t, hsva[2]),
                    2 => UI.ColorExtensions.FromHSV(hsva[0], hsva[1], t),
                    _ => Color.FromArgb((int)(t * 255), Current)
                };
                // A checkerboard shows through where the color is translucent.
                Rgb board = (x / 2 % 2) == 0 ? new Rgb(90, 90, 90) : new Rgb(150, 150, 150);
                c.Set(left + x, y, " ", Theme.Text, i == 3 ? Rgb.Blend(s, board) : (Rgb)s);
            }

            int at = (int)Math.Round((i == 0 ? hsva[0] / 359 : hsva[i]) * (width - 1));
            Rgb under = c[left + Math.Clamp(at, 0, width - 1), y].Bg;
            c.Set(left + Math.Clamp(at, 0, width - 1), y, "┃", under.Luminance > 0.5 ? new Rgb(0, 0, 0) : new Rgb(255, 255, 255), null, Style.Bold);
            c.Text(c.Width - 6, y, i == 0 ? $"{hsva[0]:0}°" : $"{hsva[i] * 100:0}%", Theme.Muted);
        }

        c.Text(2, 9, "Hex", Theme.Muted);
        if (hex != null)
        {
            hex.Draw(c, left, 9, 10);
        }
        else
        {
            c.Text(left, 9, "#" + ToHex(Current), Theme.Text);
        }

        for (int x = 0; x < 24; x++)
        {
            Rgb board = (x / 2 % 2) == 0 ? new Rgb(90, 90, 90) : new Rgb(150, 150, 150);
            Rgb color = Rgb.Blend(x < 12 ? initial : Current, board);
            c.Set(left + x, 11, " ", Theme.Text, color);
        }

        c.Text(2, 11, "Old / New", Theme.Muted);
    }

    public static string ToHex(Color c) => c.A == 255 ? $"{c.R:X2}{c.G:X2}{c.B:X2}" : $"{c.R:X2}{c.G:X2}{c.B:X2}{c.A:X2}";

    public static Color? FromHex(string s)
    {
        s = s.Trim().TrimStart('#');
        if (s.Length == 3)
        {
            s = string.Concat(s.Select(x => new string(x, 2)));
        }

        if (s.Length is not (6 or 8) || !uint.TryParse(s, System.Globalization.NumberStyles.HexNumber, null, out uint v))
        {
            return null;
        }

        return s.Length == 6
            ? Color.FromArgb(unchecked((int)(0xFF000000 | v)))
            : Color.FromArgb((int)(v & 255), (int)(v >> 24), (int)(v >> 16) & 255, (int)(v >> 8) & 255);
    }

    public override void OnPaste(string text)
    {
        if (FromHex(text) is { } color)
        {
            Load(color);
        }
    }

    public override void OnKey(KeyInput key)
    {
        if (hex != null)
        {
            if (key.Code == Keys.Enter && FromHex(hex.Text) is { } color)
            {
                Load(color);
                hex = null;
            }
            else if (key.Code == Keys.Escape)
            {
                hex = null;
            }
            else
            {
                hex.OnKey(key);
            }

            return;
        }

        double step = (row == 0 ? 359 : 1) * (key.Shift || key.Ctrl ? 0.1 : 0.01);
        switch (key.Code)
        {
            case Keys.Up: row = (row + 3) % 4; break;
            case Keys.Down or Keys.Tab: row = (row + 1) % 4; break;
            case Keys.Left: Adjust(-step); break;
            case Keys.Right: Adjust(step); break;
            case Keys.Escape: Close(); break;
            case Keys.Enter:
                Result = Current;
                Close();
                break;
            default:
                if (key.Text is "#" or "h")
                {
                    hex = new LineEditor(ToHex(Current));
                }

                break;
        }
    }

    private void Adjust(double by) => hsva[row] = Math.Clamp(hsva[row] + by, 0, row == 0 ? 359 : 1);

    public override void OnMouse(MouseInput m)
    {
        int left = 14, width = Bounds.Width - left - 8, i = (m.Y - 1) / 2;
        if (m.Action is MouseAction.Down or MouseAction.Drag && i is >= 0 and < 4 && m.Y % 2 == 1 && m.X >= left)
        {
            row = i;
            hsva[i] = Math.Clamp((double)(m.X - left) / (width - 1), 0, 1) * (i == 0 ? 359 : 1);
        }
    }
}

public sealed record MenuItem(string Text, Action Action = null, Func<IEnumerable<MenuItem>> Children = null, string Shortcut = null, bool Enabled = true, bool? Checked = null)
{
    public static readonly MenuItem Separator = new("-");
    public bool IsSeparator => Text == "-" && Action == null && Children == null;
}

/// <summary>What the right click menu of LiveSplit is.</summary>
public sealed class MenuWindow : Window
{
    private readonly List<MenuItem> items;
    private int cursor;
    private ListScroll scroll;
    private MenuWindow child;
    private readonly bool isChild;
    public MenuItem Chosen { get; private set; }

    public MenuWindow(string title, IEnumerable<MenuItem> items, Point at, bool isChild = false)
    {
        Title = title;
        this.items = [.. items];
        this.isChild = isChild;
        Placement = Placement.TopLeft;
        Position = at;
        Dims = !isChild;
        cursor = this.items.FindIndex(x => !x.IsSeparator && x.Enabled);
    }

    public override Size Measure(Size available)
        => new(Math.Min(available.Width, Math.Max(TextWidth.Measure(Title) + 6, items.Max(x => TextWidth.Measure(x.Text) + (x.Shortcut?.Length ?? 0) + 8))), Math.Min(items.Count, available.Height));

    public override void Draw(Canvas c)
    {
        scroll.Follow(Math.Max(0, cursor), c.Height, items.Count);
        for (int i = 0; i < c.Height; i++)
        {
            MenuItem item = items[i + scroll.Offset];
            if (item.IsSeparator)
            {
                Look.Rule(c, 0, i, c.Width);
                continue;
            }

            bool on = i + scroll.Offset == cursor;
            if (on)
            {
                c.Fill(0, i, c.Width, 1, Theme.Selection);
            }

            Rgb color = !item.Enabled ? Theme.Faint : on ? Theme.Text : Theme.MenuText;
            if (item.Checked != null)
            {
                c.Text(1, i, item.Checked == true ? "●" : "○", item.Checked == true ? Theme.Accent : Theme.Faint);
            }

            c.Text(3, i, TextWidth.Fit(item.Text, c.Width - 5), color);
            string right = item.Children != null ? "›" : item.Shortcut ?? "";
            c.Text(c.Width - right.Length - 1, i, right, on && Theme.Current.Frameless ? Theme.Accent : Theme.Faint);
        }

        if (Theme.Current.Frameless)
        {
            ListScroll.DrawBar(c, c.Width - 1, 0, c.Height, scroll.Offset, c.Height, items.Count);
        }
    }

    private void Move(int by)
    {
        for (int i = 0; i < items.Count; i++)
        {
            cursor = (cursor + by + items.Count) % items.Count;
            if (!items[cursor].IsSeparator && items[cursor].Enabled)
            {
                return;
            }
        }
    }

    private void Choose()
    {
        if (cursor < 0 || !items[cursor].Enabled)
        {
            return;
        }

        MenuItem item = items[cursor];
        if (item.Children == null)
        {
            Chosen = item;
            Close();
            return;
        }

        child = App.ShowModal(new MenuWindow(item.Text.TrimEnd('.'), item.Children(), new Point(Bounds.Right - 3, Bounds.Y - 1 + cursor - scroll.Offset), true));
        if (child.Chosen != null || child.dismissed)
        {
            Chosen = child.Chosen;
            dismissed = child.dismissed;
            Close();
        }
    }

    private bool dismissed;

    /// <summary>There are more entries than rows often enough.</summary>
    public override bool Airy => false;

    public override void OnKey(KeyInput key)
    {
        switch (key.Code)
        {
            case Keys.Up: Move(-1); break;
            case Keys.Down or Keys.Tab: Move(1); break;
            case Keys.Home: cursor = -1; Move(1); break;
            case Keys.End: cursor = 0; Move(-1); break;
            case Keys.Enter or Keys.Space: Choose(); break;
            case Keys.Right when cursor >= 0 && items[cursor].Children != null: Choose(); break;
            case Keys.Left when isChild: Close(); break;
            case Keys.Escape: Close(); break;
            default:
                // Jump to entries by their first letter.
                if (key.IsText)
                {
                    for (int i = 1; i <= items.Count; i++)
                    {
                        int index = (cursor + i) % items.Count;
                        if (!items[index].IsSeparator && items[index].Enabled && items[index].Text.StartsWith(key.Text, StringComparison.CurrentCultureIgnoreCase))
                        {
                            cursor = index;
                            break;
                        }
                    }
                }

                break;
        }
    }

    public override void OnMouse(MouseInput m)
    {
        bool inside = m.X >= 0 && m.Y >= 0 && m.X < Bounds.Width && m.Y < Bounds.Height;
        if (m.Action is MouseAction.WheelUp or MouseAction.WheelDown)
        {
            Move(m.Action == MouseAction.WheelUp ? -1 : 1);
        }
        else if (m.Action == MouseAction.Down)
        {
            if (!inside)
            {
                dismissed = !isChild || m.X > Bounds.Width || m.Y < -1 || m.Y > Bounds.Height;
                Close();
            }
            else if (!items[m.Y + scroll.Offset].IsSeparator)
            {
                cursor = m.Y + scroll.Offset;
                Choose();
            }
        }
    }

    /// <summary>Opens the menu and runs whatever is picked after it's gone.</summary>
    public static void Show(App app, string title, IEnumerable<MenuItem> items, Point at)
        => app.ShowModal(new MenuWindow(title, items, at)).Chosen?.Action?.Invoke();
}
