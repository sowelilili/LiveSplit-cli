using LiveSplit.Model;
using LiveSplit.Options;
using LiveSplit.Tui.Rendering;
using LiveSplit.Tui.Terminal;
using LiveSplit.Tui.Ui;
using LiveSplit.UI;
using LiveSplit.UI.Components;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using System.Xml;

namespace LiveSplit.Tui.Screens;

/// <summary>Docks next to the timer, so every change can be seen right away.</summary>
public sealed class LayoutEditor : Window
{
    private const int EditorWidth = 48, SettingsWidth = 62;
    private readonly Session session;
    private readonly TimerScreen timer;
    private int cursor;
    private ListScroll scroll;
    public bool Accepted { get; private set; }

    private ILayout Layout => session.Layout;
    private IList<ILayoutComponent> Components => Layout.LayoutComponents;

    private LayoutEditor(Session session, TimerScreen timer)
    {
        this.session = session;
        this.timer = timer;
        Title = "Layout Editor";
        Placement = Placement.Right;
        Dims = false;
    }

    public static void Open(App app, Session session, TimerScreen timer)
    {
        byte[] snapshot = session.SnapshotLayout();
        bool changed = session.Layout.HasChanged;
        LayoutEditor editor = app.ShowModal(new LayoutEditor(session, timer));
        timer.LayoutView.Highlighted = null;
        if (!editor.Accepted)
        {
            session.RestoreLayout(snapshot, changed);
        }
    }

    public override Size Measure(Size available) => new(Math.Min(EditorWidth, available.Width), available.Height);
    public override string Hint => "Ctrl+S OK · Esc cancel";

    public override void Draw(Canvas c)
    {
        cursor = Math.Clamp(cursor, 0, Math.Max(0, Components.Count - 1));
        timer.LayoutView.Highlighted = cursor < Components.Count ? Components[cursor] : null;
        int visible = Math.Max(3, c.Height - 13);
        c.Text(Theme.Current.Frameless ? 2 : 1, 0, Look.Heading("Components"), Theme.Accent, null, Style.Bold);
        c.Text(0, 0, c.Width - 1, Layout.Mode == LayoutMode.Vertical ? "vertical" : "horizontal", Align.Right, Theme.Muted);
        scroll.Follow(cursor, visible, Components.Count);
        for (int i = 0; i < visible && i + scroll.Offset < Components.Count; i++)
        {
            bool on = i + scroll.Offset == cursor;
            ILayoutComponent component = Components[i + scroll.Offset];
            if (on)
            {
                c.Fill(0, i + 1, c.Width - 1, 1, Theme.Selection);
            }

            bool line = component.Component is SeparatorComponent, missing = component.Component is MissingComponent;
            c.Text(2, i + 1, TextWidth.Fit(NameOf(component), c.Width - 14), on ? Theme.Text : line || missing ? Theme.Faint : Theme.Soft, null, on ? Style.Bold : 0);
            if (missing)
            {
                c.Text(0, i + 1, c.Width - 2, "Windows only", Align.Right, Theme.Warning);
            }
        }

        ListScroll.DrawBar(c, c.Width - 1, 1, visible, scroll.Offset, visible, Components.Count);
        Look.Rule(c, 0, visible + 1, c.Width);
        (string key, string text)[] keys =
        [
            ("Enter", "settings of the component"), ("A", "add a component"), ("D", "remove it"), ("C", "duplicate it"), ("Alt+↑↓", "move it (or [ and ])"),
            ("L", "colors and other layout settings"), ("O", "switch the orientation"), ("+ −", "make the layout wider or narrower")
        ];
        for (int i = 0; i < keys.Length && visible + 2 + i < c.Height; i++)
        {
            if (Theme.Current.Frameless)
            {
                Look.Key(c, 10 - TextWidth.Measure(keys[i].key), visible + 2 + i, keys[i].key, keys[i].text);
                continue;
            }

            c.Text(2, visible + 2 + i, keys[i].key, Theme.Accent);
            c.Text(11, visible + 2 + i, keys[i].text, Theme.Muted);
        }
    }

    private static string NameOf(ILayoutComponent component)
    {
        try
        {
            return component.Component.ComponentName;
        }
        catch (Exception)
        {
            return component.Path;
        }
    }

    private void Changed() => Layout.HasChanged = true;

    private void Move(int by)
    {
        int to = cursor + by;
        if (to >= 0 && to < Components.Count)
        {
            (Components[cursor], Components[to]) = (Components[to], Components[cursor]);
            cursor = to;
            Changed();
        }
    }

    public override void OnKey(KeyInput key)
    {
        switch (key.Key)
        {
            case Keys.S | Keys.Control:
                Accepted = true;
                Close();
                break;
            case Keys.Escape: Close(); break;
            case Keys.Up: cursor--; break;
            case Keys.Down: cursor++; break;
            case Keys.Home: cursor = 0; break;
            case Keys.End: cursor = Components.Count - 1; break;
            case Keys.Up | Keys.Alt or Keys.Up | Keys.Shift or Keys.OemOpenBrackets: Move(-1); break;
            case Keys.Down | Keys.Alt or Keys.Down | Keys.Shift or Keys.OemCloseBrackets: Move(1); break;
            case Keys.A or Keys.Insert: Add(); break;
            case Keys.D or Keys.Delete when Components.Count > 1:
                Session.Dispose(Components[cursor].Component);
                Components.RemoveAt(cursor);
                Changed();
                break;
            case Keys.C when Components.Count > 0: Duplicate(); break;
            case Keys.Enter when Components.Count > 0: EditComponent(Components[cursor]); break;
            case Keys.L: EditLayoutSettings(); break;
            case Keys.O:
                Layout.Mode = Layout.Mode == LayoutMode.Vertical ? LayoutMode.Horizontal : LayoutMode.Vertical;
                if (Layout.HorizontalHeight <= 0)
                {
                    (Layout.HorizontalWidth, Layout.HorizontalHeight) = (900, 60);
                }

                Changed();
                break;
            case Keys.Oemplus or Keys.Oemplus | Keys.Shift or Keys.Add: timer.Resize(1); break;
            case Keys.OemMinus or Keys.Subtract: timer.Resize(-1); break;
        }
    }

    public override void OnMouse(MouseInput m)
    {
        if (m.Action is MouseAction.WheelUp or MouseAction.WheelDown)
        {
            cursor += m.Action == MouseAction.WheelUp ? -1 : 1;
        }
        else if (m.Action == MouseAction.Down)
        {
            // Components can also be picked in the layout itself.
            var hit = timer.LayoutView.Areas.FirstOrDefault(x => x.area.Contains(m.X + Bounds.X, m.Y + Bounds.Y));
            int index = hit.component != null ? Components.IndexOf(hit.component) : m.X >= 0 && m.Y >= 1 && m.Y < Bounds.Height - 12 ? m.Y - 1 + scroll.Offset : -1;
            if (index >= 0 && index < Components.Count)
            {
                bool again = index == cursor;
                cursor = index;
                if (again)
                {
                    EditComponent(Components[index]);
                }
            }
        }
    }

    private void Insert(ILayoutComponent component)
    {
        cursor = Math.Min(cursor + 1, Components.Count);
        Components.Insert(cursor, component);
        Changed();
    }

    private void Add()
    {
        IEnumerable<MenuItem> InCategory(ComponentCategory category) => ComponentManager.ComponentFactories
            .Where(x => x.Value.Category == category).OrderBy(x => x.Value.ComponentName)
            .Select(x => new MenuItem(x.Value.ComponentName, () =>
            {
                try
                {
                    Insert(new LayoutComponent(x.Key, x.Value.Create(session.State)));
                }
                catch (Exception ex)
                {
                    Log.Error(ex);
                    App.Error($"The component could not be loaded.\n\n{ex.Message}");
                }
            }));

        var items = new List<MenuItem> { new("Separator", () => Insert(new LayoutComponent("", new SeparatorComponent()))) };
        foreach (ComponentCategory category in Enum.GetValues<ComponentCategory>())
        {
            if (InCategory(category).Any())
            {
                items.Add(new(category.ToString(), Children: () => InCategory(category)));
            }
        }

        MenuWindow.Show(App, "Add Component", items, new Point(Bounds.X - 2, 2 + cursor - scroll.Offset));
    }

    private void Duplicate()
    {
        ILayoutComponent original = Components[cursor];
        if (original.Component is SeparatorComponent)
        {
            Insert(new LayoutComponent("", new SeparatorComponent()));
            return;
        }

        ILayoutComponent copy = ComponentManager.LoadLayoutComponent(original.Path, session.State);
        copy.Component.SetSettings(original.Component.GetSettings(new XmlDocument()));
        Insert(copy);
    }

    private void EditComponent(ILayoutComponent component)
    {
        if (component.Component is SeparatorComponent || component.Component.GetSettingsControl(Layout.Mode) is not ContainerControl control)
        {
            App.Toast("There are no settings for this component.");
            return;
        }

        XmlNode backup = component.Component.GetSettings(new XmlDocument()).CloneNode(true);
        control.PerformLoad();
        FormWindow form = App.ShowModal(new FormWindow(NameOf(component), () => ControlForm.Build(control))
        {
            Placement = Placement.Right,
            Dims = false,
            PreferredWidth = SettingsWidth,
            Changed = Changed
        });
        if (!form.Accepted)
        {
            component.Component.SetSettings(backup);
        }
    }

    private void EditLayoutSettings()
    {
        LayoutSettings s = Layout.Settings;
        var backup = (LayoutSettings)s.Clone();
        Field C(string label, Func<Color> get, Action<Color> set) => new ColorField { Label = label, Get = get, Set = set };
        FormWindow form = App.ShowModal(new FormWindow("Layout Settings", () =>
        [
            new Section { Label = "Colors" },
            .. Theme.Current.Frameless ? new Field[] { new Info { Label = "What isn't changed here comes from your palette." } } : [],
            C("Text", () => s.TextColor, v => s.TextColor = v),
            C("Separators", () => s.SeparatorsColor, v => s.SeparatorsColor = v),
            C("Personal best", () => s.PersonalBestColor, v => s.PersonalBestColor = v),
            C("Ahead (gaining time)", () => s.AheadGainingTimeColor, v => s.AheadGainingTimeColor = v),
            C("Ahead (losing time)", () => s.AheadLosingTimeColor, v => s.AheadLosingTimeColor = v),
            C("Behind (gaining time)", () => s.BehindGainingTimeColor, v => s.BehindGainingTimeColor = v),
            C("Behind (losing time)", () => s.BehindLosingTimeColor, v => s.BehindLosingTimeColor = v),
            new ColorField { Label = "Best segment", Enabled = !s.UseRainbowColor, Get = () => s.BestSegmentColor, Set = v => s.BestSegmentColor = v },
            new Toggle { Label = "Rainbow best segments", Get = () => s.UseRainbowColor, Set = v => s.UseRainbowColor = v },
            C("Not running", () => s.NotRunningColor, v => s.NotRunningColor = v),
            C("Paused", () => s.PausedColor, v => s.PausedColor = v),
            new Section { Label = "Background" },
            Choice.Of("Type", () => s.BackgroundType, v => s.BackgroundType = v, (BackgroundType.SolidColor, "Solid Color"), (BackgroundType.HorizontalGradient, "Horizontal Gradient"), (BackgroundType.VerticalGradient, "Vertical Gradient"), (BackgroundType.Image, "Image")),
            new ColorField { Label = "Color", Enabled = s.BackgroundType != BackgroundType.Image, Help = "Fully transparent shows the background of the terminal.", Get = () => s.BackgroundColor, Set = v => s.BackgroundColor = v },
            new ColorField { Label = "Second color", Enabled = s.BackgroundType is BackgroundType.HorizontalGradient or BackgroundType.VerticalGradient, Get = () => s.BackgroundColor2, Set = v => s.BackgroundColor2 = v },
            new ActionField
            {
                Label = "Choose Image…",
                Enabled = s.BackgroundType == BackgroundType.Image,
                Value = () => s.BackgroundImage == null ? "none" : $"{s.BackgroundImage.Width}×{s.BackgroundImage.Height}",
                Run = _ =>
                {
                    using var dialog = new OpenFileDialog { Title = "Background Image", Filter = "Image Files|*.png;*.jpg;*.jpeg;*.gif;*.bmp" };
                    if (dialog.ShowDialog() == DialogResult.OK)
                    {
                        s.BackgroundImage = Image.FromFile(dialog.FileName);
                    }
                }
            },
            new Number { Label = "Image opacity", Enabled = s.BackgroundType == BackgroundType.Image, Slider = true, Unit = "%", Step = 5, Get = () => s.ImageOpacity * 100, Set = v => s.ImageOpacity = (float)v / 100 },
            new Section { Label = "Behavior" },
            new Toggle { Label = "Highlight best segments", Get = () => s.ShowBestSegments, Set = v => s.ShowBestSegments = v },
            new Section { Label = "Only used on Windows" },
            C("Shadows", () => s.ShadowsColor, v => s.ShadowsColor = v),
            C("Text outline", () => s.TextOutlineColor, v => s.TextOutlineColor = v),
            C("Thin separators", () => s.ThinSeparatorsColor, v => s.ThinSeparatorsColor = v),
            new Toggle { Label = "Drop shadows", Get = () => s.DropShadows, Set = v => s.DropShadows = v },
            new Toggle { Label = "Always on top", Get = () => s.AlwaysOnTop, Set = v => s.AlwaysOnTop = v },
            new Number { Label = "Window opacity", Slider = true, Unit = "%", Step = 5, Get = () => s.Opacity * 100, Set = v => s.Opacity = (float)v / 100 }
        ])
        { Placement = Placement.Right, Dims = false, PreferredWidth = SettingsWidth, Changed = Changed });
        if (!form.Accepted)
        {
            s.Assign(backup);
        }
    }
}
