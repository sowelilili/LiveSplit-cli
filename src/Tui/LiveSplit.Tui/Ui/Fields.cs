using LiveSplit.Model.Input;
using LiveSplit.Tui.Terminal;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;

namespace LiveSplit.Tui.Ui;

/// <summary>One row of a form.</summary>
public abstract class Field
{
    public string Label { get; init; } = "";
    public string Help { get; init; }
    public bool Enabled { get; init; } = true;
    public int Indent { get; init; }

    /// <summary>Identifies the row when the form is rebuilt.</summary>
    public object Key { get; init; }
    public virtual bool Focusable => Enabled;

    public virtual void Draw(Canvas c, int y, int valueX, bool focused)
    {
        c.Text(2 + (Indent * 2), y, TextWidth.Fit(Label, valueX - 3 - (Indent * 2)), !Enabled ? Theme.Faint : focused ? Theme.Text : Theme.Soft, null, focused ? Style.Bold : 0);
        DrawValue(c, valueX, y, c.Width - valueX - 2, focused);
    }

    protected virtual void DrawValue(Canvas c, int x, int y, int width, bool focused) { }
    protected Rgb ValueColor(bool focused) => !Enabled ? Theme.Faint : focused ? Theme.Accent : Theme.Text;

    /// <summary>Enter, space or a click.</summary>
    public virtual void Activate(FormWindow form) { }
    public virtual void Adjust(FormWindow form, int direction, bool fast) { }

    /// <summary>What to start editing with, or null if the value can't be typed.</summary>
    public virtual string EditText => null;
    public virtual bool Secret => false;
    public virtual void Commit(FormWindow form, string text) { }
}

public sealed class Section : Field
{
    public override bool Focusable => false;
    public override void Draw(Canvas c, int y, int valueX, bool focused)
    {
        int w = c.Text((Theme.Current.Frameless ? 2 : 1) + (Indent * 2), y, Look.Heading(Label), Theme.Accent, null, Style.Bold);
        Look.Rule(c, w + 2 + (Indent * 2), y, c.Width - w - 4 - (Indent * 2));
    }
}

public sealed class Info : Field
{
    public Rgb? Color { get; init; }
    public override bool Focusable => false;
    public Func<string> Value { get; init; }

    /// <summary>The label is a key, so it looks like one.</summary>
    public bool IsKey { get; init; }

    public override void Draw(Canvas c, int y, int valueX, bool focused)
    {
        if (IsKey && Theme.Current.Frameless)
        {
            c.Text(2, y, Label, Theme.Accent, null, Style.Bold);
            c.Text(valueX, y, TextWidth.Fit(Value(), c.Width - valueX - 2), Theme.Muted);
            return;
        }

        if (Value == null)
        {
            c.Text(2 + (Indent * 2), y, TextWidth.Fit(Label, c.Width - 4), Color ?? Theme.Muted);
            return;
        }

        base.Draw(c, y, valueX, false);
        c.Text(valueX, y, TextWidth.Fit(Value(), c.Width - valueX - 2), Color ?? Theme.Muted);
    }
}

public sealed class Toggle : Field
{
    public Func<bool> Get { get; init; }
    public Action<bool> Set { get; init; }
    protected override void DrawValue(Canvas c, int x, int y, int width, bool focused)
    {
        bool on = Get();
        if (Theme.Current.Frameless)
        {
            // The same switch that Tessera draws.
            for (int i = 0; i < 4; i++)
            {
                c.Set(x + i, y, "━", on && Enabled ? Theme.Accent.Over(c[x + i, y].Bg, 0.45) : Theme.Border);
            }

            c.Set(on ? x + 3 : x, y, "●", !Enabled ? Theme.Border : on ? Theme.Accent : Theme.Faint);
            c.Text(x + 6, y, on ? "on" : "off", !Enabled ? Theme.Faint : on ? Theme.Text : Theme.Muted);
            return;
        }

        c.Text(x, y, on ? " ━● " : " ●━ ", !Enabled ? Theme.Faint : on ? Theme.Good : Theme.Muted, Theme.Input);
        c.Text(x + 6, y, on ? "on" : "off", !Enabled ? Theme.Faint : on ? Theme.Text : Theme.Muted);
    }

    public override void Activate(FormWindow form) => Set(!Get());
    public override void Adjust(FormWindow form, int direction, bool fast) => Set(direction > 0);
}

public sealed class Choice : Field
{
    public Func<IReadOnlyList<string>> Options { get; init; }
    public Func<int> Get { get; init; }
    public Action<int> Set { get; init; }

    protected override void DrawValue(Canvas c, int x, int y, int width, bool focused)
    {
        IReadOnlyList<string> options = Options();
        int i = Get();
        string text = i >= 0 && i < options.Count ? options[i] : "—";
        c.Text(x, y, "‹", focused ? Theme.Accent : Theme.Faint);
        string fitted = TextWidth.Fit(text, width - 4);
        c.Text(x + 2, y, fitted, ValueColor(focused));
        c.Text(x + 3 + TextWidth.Measure(fitted), y, "›", focused ? Theme.Accent : Theme.Faint);
    }

    public override void Activate(FormWindow form)
    {
        int picked = form.App.Pick(Label.TrimEnd(':'), Options(), Get());
        if (picked >= 0)
        {
            Set(picked);
        }
    }

    public override void Adjust(FormWindow form, int direction, bool fast)
    {
        int count = Options().Count;
        if (count > 0)
        {
            Set((Math.Max(0, Get()) + direction + count) % count);
        }
    }

    public static Choice Of<T>(string label, Func<T> get, Action<T> set, params (T value, string name)[] options) => new()
    {
        Label = label,
        Options = () => [.. options.Select(x => x.name)],
        Get = () => Array.FindIndex(options, x => EqualityComparer<T>.Default.Equals(x.value, get())),
        Set = i => set(options[i].value)
    };
}

public sealed class TextField : Field
{
    public Func<string> Get { get; init; }
    public Action<string> Set { get; init; }
    public bool IsSecret { get; init; }
    public string Placeholder { get; init; } = "—";
    public override bool Secret => IsSecret;
    protected override void DrawValue(Canvas c, int x, int y, int width, bool focused)
    {
        string text = Get() ?? "";
        text = IsSecret ? new string('•', Math.Min(text.Length, 16)) : text;
        c.Text(x, y, TextWidth.Fit(text.Length == 0 ? Placeholder : text, width), text.Length == 0 ? Theme.Faint : ValueColor(focused));
    }

    public override string EditText => Get() ?? "";
    public override void Commit(FormWindow form, string text) => Set(text);
}

public sealed class Number : Field
{
    public Func<double> Get { get; init; }
    public Action<double> Set { get; init; }
    public double Min { get; init; }
    public double Max { get; init; } = 100;
    public double Step { get; init; } = 1;
    public int Decimals { get; init; }
    public string Unit { get; init; } = "";
    public bool Slider { get; init; }

    private string Format(double v) => v.ToString("F" + Decimals, CultureInfo.CurrentCulture);
    protected override void DrawValue(Canvas c, int x, int y, int width, bool focused)
    {
        double value = Get();
        if (Slider && width > 24)
        {
            int track = Math.Min(20, width - 10), at = (int)Math.Round((value - Min) / Math.Max(1e-9, Max - Min) * (track - 1));
            for (int i = 0; i < track; i++)
            {
                c.Set(x + i, y, i == at ? "●" : "━", !Enabled ? Theme.Faint : i <= at ? (focused ? Theme.Accent : Theme.Muted) : Theme.Border);
            }

            x += track + 2;
        }

        c.Text(x, y, Format(value) + Unit, ValueColor(focused));
    }

    public override void Adjust(FormWindow form, int direction, bool fast) => Set(Math.Clamp(Get() + (direction * Step * (fast ? 10 : 1)), Min, Max));
    public override string EditText => Format(Get());
    public override void Commit(FormWindow form, string text)
    {
        if (double.TryParse(text, NumberStyles.Float, CultureInfo.CurrentCulture, out double v) || double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out v))
        {
            Set(Math.Clamp(v, Min, Max));
        }
        else
        {
            form.App.Toast("That's not a number.", Theme.Bad);
        }
    }
}

public sealed class ColorField : Field
{
    public Func<Color> Get { get; init; }
    public Action<Color> Set { get; init; }

    /// <summary>Used instead of the regular color dialog.</summary>
    public Action Open { get; init; }
    protected override void DrawValue(Canvas c, int x, int y, int width, bool focused)
    {
        Color color = Get();
        for (int i = 0; i < 6; i++)
        {
            Rgb board = (i / 2 % 2) == 0 ? new Rgb(90, 90, 90) : new Rgb(150, 150, 150);
            c.Set(x + i, y, " ", Theme.Text, Enabled ? Rgb.Blend(color, board) : Theme.Input);
        }

        c.Text(x + 8, y, "#" + ColorWindow.ToHex(color), ValueColor(focused));
    }

    public override void Activate(FormWindow form)
    {
        if (Open != null)
        {
            Open();
        }
        else if (form.App.PickColor(Get()) is { } color)
        {
            Set(color);
        }
    }
}

public sealed class ActionField : Field
{
    public Action<FormWindow> Run { get; init; }
    public Func<string> Value { get; init; }
    public bool Dangerous { get; init; }
    public override void Draw(Canvas c, int y, int valueX, bool focused)
    {
        Rgb color = !Enabled ? Theme.Faint : focused ? Theme.Panel : Dangerous ? Theme.Bad : Theme.Text;
        c.Text(2 + (Indent * 2), y, $" {Label} ", color, !Enabled ? Theme.Panel : focused ? (Dangerous ? Theme.Bad : Theme.Accent) : Theme.Input, focused ? Style.Bold : 0);
        if (Value != null)
        {
            c.Text(valueX, y, TextWidth.Fit(Value(), c.Width - valueX - 2), Theme.Muted);
        }
    }

    public override void Activate(FormWindow form) => Run(form);
}

public sealed class HotkeyField : Field
{
    public Func<KeyOrButton> Get { get; init; }
    public Action<KeyOrButton> Set { get; init; }
    protected override void DrawValue(Canvas c, int x, int y, int width, bool focused)
        => c.Text(x, y, TextWidth.Fit(Get()?.ToString() ?? "None", width), Get() == null ? Theme.Faint : ValueColor(focused));

    public override void Activate(FormWindow form)
    {
        HotkeyWindow capture = form.App.ShowModal(new HotkeyWindow(Label));
        if (capture.Done)
        {
            Set(capture.Result);
        }
    }
}

/// <summary>Waits for a key on the keyboard or a button on a gamepad.</summary>
public sealed class HotkeyWindow(string label) : Window
{
    public static CompositeHook GamepadHook { get; set; }
    public KeyOrButton Result { get; private set; }
    public bool Done { get; private set; }
    private bool attached;

    public override Size Measure(Size available) => new(52, 5);
    public override string Hint => "Esc cancels · Delete clears";
    public override void Draw(Canvas c)
    {
        if (!attached)
        {
            attached = true;
            if (GamepadHook != null)
            {
                GamepadHook.AnyGamepadButtonPressed += ButtonPressed;
            }
        }

        c.Text(0, 1, c.Width, $"Press the key for “{label.TrimEnd(':')}”", Align.Center, Theme.Text, null, Style.Bold);
        c.Text(0, 3, c.Width, "Buttons on a gamepad work too, if enabled.", Align.Center, Theme.Muted);
    }

    private void ButtonPressed(object sender, GamepadButton e) => App.Post(() => Finish(new KeyOrButton(e)));

    private void Finish(KeyOrButton result)
    {
        if (!Closed)
        {
            Result = result;
            Done = true;
            Leave();
        }
    }

    private void Leave()
    {
        if (GamepadHook != null)
        {
            GamepadHook.AnyGamepadButtonPressed -= ButtonPressed;
        }

        Close();
    }

    public override void OnKey(KeyInput key)
    {
        if (key.Key == Keys.Escape)
        {
            Leave();
        }
        else if (key.Key is Keys.Delete or Keys.Back)
        {
            Finish(null);
        }
        else if (key.Code != Keys.None)
        {
            Finish(new KeyOrButton(key.Key));
        }
    }
}

/// <summary>A scrollable form, optionally with several pages.</summary>
public class FormWindow : Window
{
    private readonly (string name, Func<List<Field>> build)[] pages;
    private List<Field> fields = [];
    private int page, cursor;
    private ListScroll scroll;
    private LineEditor editor;

    public object Tag { get; init; }
    public bool HasButtons { get; init; } = true;
    public int PreferredWidth { get; init; } = 76;
    public int PreferredHeight { get; init; }

    /// <summary>Whether it was closed with the intent to keep the changes.</summary>
    public bool Accepted { get; private set; }

    /// <summary>Handles keys the form itself has no use for.</summary>
    public Func<KeyInput, bool> ExtraKeys { get; init; }
    public string ExtraHint { get; init; }
    public Action Changed { get; init; }

    public FormWindow(string title, Func<List<Field>> build) : this(title, ("", build)) { }

    public FormWindow(string title, params (string, Func<List<Field>>)[] pages)
    {
        Title = title;
        this.pages = pages;
        Rebuild();
        cursor = Math.Max(0, fields.FindIndex(x => x.Focusable));
    }

    public Field Current => cursor >= 0 && cursor < fields.Count ? fields[cursor] : null;
    public int CurrentIndex { get => cursor; set => cursor = value; }
    public IReadOnlyList<Field> Fields => fields;
    private int Top => pages.Length > 1 ? 2 : 0;
    private int Bottom => 2;

    /// <summary>Without lines, groups need some space between them.</summary>
    private List<Field> Build()
    {
        List<Field> built = pages[page].build();
        for (int i = built.Count - 1; i > 0 && Theme.Current.Frameless; i--)
        {
            if (built[i] is Section && built[i - 1] is not (Section or Info { Label: "", Value: null }))
            {
                built.Insert(i, new Info());
            }
        }

        return built;
    }

    public void Rebuild()
    {
        object key = Current?.Key;
        fields = Build();
        int found = key == null ? -1 : fields.FindIndex(x => Equals(x.Key, key));
        cursor = Math.Clamp(found >= 0 ? found : cursor, 0, Math.Max(0, fields.Count - 1));
        if (Current is { Focusable: false })
        {
            Move(1);
        }
    }

    /// <summary>Nothing can be selected, so the arrow keys scroll.</summary>
    private bool IsText => !fields.Any(x => x.Focusable);

    public override string Hint => editor != null
        ? "Enter accepts · Esc cancels"
        : (ExtraHint != null ? ExtraHint + " · " : "") + (pages.Length > 1 ? "Tab page · " : "") + (HasButtons ? "Ctrl+S OK · Esc cancel" : "Esc close");

    public override Size Measure(Size available)
    {
        int height = PreferredHeight > 0 ? PreferredHeight : Math.Max(6, fields.Count + Top + Bottom);
        return new Size(Math.Min(PreferredWidth, available.Width), Math.Min(height, available.Height));
    }

    public override void Draw(Canvas c)
    {
        if (pages.Length > 1)
        {
            int x = 1;
            for (int i = 0; i < pages.Length; i++)
            {
                bool on = i == page;
                x += c.Text(x, 0, $" {pages[i].name} ", on ? Theme.Panel : Theme.Muted, on ? Theme.Accent : Theme.Panel, on ? Style.Bold : 0) + 1;
            }
        }

        int visible = c.Height - Top - Bottom;
        if (IsText)
        {
            cursor = scroll.Offset = Math.Clamp(cursor, 0, Math.Max(0, fields.Count - visible));
        }
        else
        {
            scroll.Follow(cursor, visible, fields.Count);
        }

        // Show the heading above when moving up to the first field of a section.
        if (!IsText && scroll.Offset > 0 && scroll.Offset == cursor && fields[cursor - 1] is Section)
        {
            scroll.Offset--;
        }

        int valueX = Math.Clamp(fields.Where(x => x is not (Section or Info { Value: null } or ActionField { Value: null })).Select(x => TextWidth.Measure(x.Label) + (x.Indent * 2) + 5).DefaultIfEmpty(20).Max(), 16, Math.Max(16, c.Width * 6 / 10));
        for (int i = 0; i < visible && i + scroll.Offset < fields.Count; i++)
        {
            Field field = fields[i + scroll.Offset];
            bool focused = i + scroll.Offset == cursor && !IsText;
            int y = Top + i;
            if (focused)
            {
                c.Fill(0, y, c.Width - 1, 1, Theme.PanelAlt);
                c.Set(0, y, "▌", Theme.Accent);
            }

            field.Draw(c, y, valueX, focused);
            if (focused && editor != null)
            {
                editor.Draw(c, valueX, y, c.Width - valueX - 2);
            }
        }

        ListScroll.DrawBar(c, c.Width - 1, Top, visible, scroll.Offset, visible, fields.Count);
        bool cut = Current is not (null or ActionField or Info) && TextWidth.Measure(Current.Label) + (Current.Indent * 2) + 3 > valueX;
        if (Current?.Help is { Length: > 0 } help || (cut && (help = Current.Label) != null))
        {
            c.Text(2, c.Height - 1, TextWidth.Fit(help, c.Width - 4), Theme.Muted, null, Style.Italic);
        }
    }

    private void Move(int by)
    {
        int start = cursor;
        for (int i = 0; i < fields.Count; i++)
        {
            cursor += by;
            if (cursor < 0 || cursor >= fields.Count)
            {
                cursor = start;
                return;
            }

            if (fields[cursor].Focusable || IsText)
            {
                return;
            }
        }
    }

    private void Changing(Action action)
    {
        action();
        Rebuild();
        Changed?.Invoke();
    }

    private void Activate()
    {
        if (Current is not { Enabled: true } field)
        {
            return;
        }

        if (field.EditText is { } text)
        {
            editor = new LineEditor(text) { Secret = field.Secret };
        }
        else
        {
            Changing(() => field.Activate(this));
        }
    }

    public void Accept()
    {
        Accepted = true;
        Close();
    }

    public override void OnPaste(string text)
    {
        if (editor == null && Current?.EditText != null)
        {
            editor = new LineEditor();
        }

        editor?.Insert(text.Trim());
    }

    public override void OnKey(KeyInput key)
    {
        if (editor != null)
        {
            if (key.Code is Keys.Enter or Keys.Tab or Keys.Up or Keys.Down)
            {
                string text = editor.Text;
                editor = null;
                Changing(() => Current.Commit(this, text));
                if (key.Code != Keys.Enter)
                {
                    Move(key.Code == Keys.Up || key.Shift ? -1 : 1);
                }
            }
            else if (key.Code == Keys.Escape)
            {
                editor = null;
            }
            else
            {
                editor.OnKey(key);
            }

            return;
        }

        if (ExtraKeys?.Invoke(key) == true)
        {
            Rebuild();
            Changed?.Invoke();
            return;
        }

        switch (key.Code)
        {
            case Keys.S when key.Ctrl && HasButtons: Accept(); break;
            case Keys.Escape: Close(); break;
            case Keys.Up: Move(-1); break;
            case Keys.Down: Move(1); break;
            case Keys.PageUp or Keys.PageDown:
                for (int i = 0; i < Math.Max(1, Bounds.Height - 6); i++)
                {
                    Move(key.Code == Keys.PageUp ? -1 : 1);
                }

                break;
            case Keys.Home: cursor = -1; Move(1); break;
            case Keys.End: cursor = fields.Count; Move(-1); break;
            case Keys.Tab when pages.Length > 1: Page(key.Shift ? -1 : 1); break;
            case Keys.Tab: Move(key.Shift ? -1 : 1); break;
            case Keys.Left or Keys.Right when Current is { Enabled: true } field:
                Changing(() => field.Adjust(this, key.Code == Keys.Left ? -1 : 1, key.Shift || key.Ctrl));
                break;
            case Keys.Enter: Activate(); break;
            case Keys.Space when Current?.EditText == null: Activate(); break;
            default:
                // Typing replaces the value right away.
                if (key.IsText && Current is { Enabled: true, EditText: not null } f)
                {
                    editor = new LineEditor(f.EditText) { Secret = f.Secret };
                    editor.OnKey(key);
                }

                break;
        }
    }

    public void Page(int by)
    {
        page = (page + by + pages.Length) % pages.Length;
        cursor = 0;
        scroll = default;
        fields = Build();
        cursor = Math.Max(0, fields.FindIndex(x => x.Focusable));
    }

    public override void OnMouse(MouseInput m)
    {
        if (m.Action is MouseAction.WheelUp or MouseAction.WheelDown)
        {
            for (int i = 0; i < 3; i++)
            {
                Move(m.Action == MouseAction.WheelUp ? -1 : 1);
            }

            return;
        }

        if (m.Action != MouseAction.Down || editor != null)
        {
            return;
        }

        if (m.Y == 0 && pages.Length > 1)
        {
            int x = 1;
            for (int i = 0; i < pages.Length; i++)
            {
                int w = TextWidth.Measure(pages[i].name) + 2;
                if (m.X >= x && m.X < x + w)
                {
                    Page(i - page);
                }

                x += w + 1;
            }

            return;
        }

        int index = m.Y - Top + scroll.Offset;
        if (m.Y >= Top && m.Y < Bounds.Height - Bottom && index < fields.Count && fields[index].Focusable)
        {
            bool again = index == cursor;
            cursor = index;
            if (again || fields[index] is Toggle or ActionField)
            {
                Activate();
            }
        }
    }
}
