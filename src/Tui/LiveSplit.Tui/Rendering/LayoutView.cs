using LiveSplit.Model;
using LiveSplit.Options;
using LiveSplit.Tui.Terminal;
using LiveSplit.UI;
using LiveSplit.UI.Components;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;

namespace LiveSplit.Tui.Rendering;

/// <summary>
/// Shows a layout. The components are the original ones: they are updated and asked to draw as always, but onto a surface
/// that measures text in cells. Afterwards the labels hold exactly what LiveSplit would show, with the right colors.
/// </summary>
public sealed class LayoutView
{
    /// <summary>How many pixels of a layout correspond to a column.</summary>
    public const float PixelsPerColumn = 6;
    private const float Unit = Graphics.CellWidth;

    /// <summary>Everything is drawn anyway, but lists only update their rows if they are asked what has changed.</summary>
    private sealed class NoInvalidator : IInvalidator
    {
        public Matrix Transform { get; set; } = new();
        public void Invalidate(float x, float y, float width, float height) { }
    }

    internal static readonly IInvalidator Ignore = new NoInvalidator();

    internal sealed record Block(ILayoutComponent Component, int Rows, int MinRows, Action<Canvas> Draw)
    {
        public int Columns { get; init; }
    }

    public static int PreferredColumns(ILayout layout) => Math.Clamp((int)Math.Round(layout.VerticalWidth / PixelsPerColumn), 34, 160);

    /// <summary>Which rows belong to which component. For clicking on them in the layout editor.</summary>
    public List<(ILayoutComponent component, Rectangle area)> Areas { get; } = [];

    /// <summary>Marks a component while it is being edited.</summary>
    public ILayoutComponent Highlighted { get; set; }

    public int MeasureRows(ILayout layout, LiveSplitState state, int columns) => Blocks(layout, state, columns).Sum(x => x.Rows);

    public void Draw(Canvas canvas, ILayout layout, LiveSplitState state)
    {
        Areas.Clear();
        DrawBackground(canvas, layout.Settings);
        if (layout.Mode == LayoutMode.Horizontal)
        {
            DrawHorizontal(canvas, layout, state);
            return;
        }

        List<Block> blocks = Blocks(layout, state, canvas.Width);
        int[] rows = Distribute(blocks, canvas.Height);
        int y = 0;
        for (int i = 0; i < blocks.Count; i++)
        {
            if (rows[i] > 0)
            {
                Draw(canvas.View(0, y, canvas.Width, rows[i]), blocks[i], new Rectangle(0, y, canvas.Width, rows[i]), canvas);
                y += rows[i];
            }
        }
    }

    private void Draw(Canvas view, Block block, Rectangle area, Canvas canvas)
    {
        try
        {
            block.Draw(view);
        }
        catch (Exception ex)
        {
            view.Text(1, 0, TextWidth.Fit($"{block.Component.Component.ComponentName}: {ex.Message}", view.Width - 2), Ui.Theme.Bad);
        }

        area.Offset(canvas.Bounds.Location);
        Areas.Add((block.Component, area));
        if (block.Component == Highlighted)
        {
            for (int j = 0; j < view.Height; j++)
            {
                view.Set(0, j, "▌", Ui.Theme.Accent);
                view.Set(view.Width - 1, j, "▐", Ui.Theme.Accent);
            }
        }
    }

    /// <summary>Everything gets the space it asks for, unless the terminal is too small. Then the lists and the graph give way first.</summary>
    private static int[] Distribute(List<Block> blocks, int available)
    {
        int[] rows = [.. blocks.Select(x => x.Rows)];
        int excess = rows.Sum() - available;
        while (excess > 0)
        {
            int largest = -1;
            for (int i = 0; i < rows.Length; i++)
            {
                if (rows[i] > blocks[i].MinRows && (largest < 0 || rows[i] - blocks[i].MinRows > rows[largest] - blocks[largest].MinRows))
                {
                    largest = i;
                }
            }

            if (largest < 0)
            {
                break;
            }

            rows[largest]--;
            excess--;
        }

        return rows;
    }

    private static void DrawBackground(Canvas canvas, LayoutSettings settings)
    {
        switch (settings.BackgroundType)
        {
            case BackgroundType.Image when settings.BackgroundImage != null:
                ImageView.DrawBackground(canvas, settings.BackgroundImage, settings.ImageOpacity);
                break;
            case BackgroundType.HorizontalGradient:
                canvas.Paint(new LinearGradientBrush(new PointF(0, 0), new PointF(1, 0), settings.BackgroundColor, settings.BackgroundColor2), 0, 0, canvas.Width, canvas.Height);
                break;
            case BackgroundType.VerticalGradient:
                canvas.Paint(new LinearGradientBrush(new PointF(0, 0), new PointF(0, 1), settings.BackgroundColor, settings.BackgroundColor2), 0, 0, canvas.Width, canvas.Height);
                break;
            default:
                canvas.Paint(new SolidBrush(settings.BackgroundColor), 0, 0, canvas.Width, canvas.Height);
                break;
        }
    }

    private static List<Block> Blocks(ILayout layout, LiveSplitState state, int columns)
        => [.. layout.LayoutComponents.Select(x => CreateBlock(x, state, columns, layout.Mode)).Where(x => x != null)];

    /// <summary>Lets the component do its work, and returns what it drew.</summary>
    internal static RasterSink Run(IComponent component, LiveSplitState state, int columns, int rows, LayoutMode mode = LayoutMode.Vertical)
    {
        float width = columns * Unit;
        component.Update(Ignore, state, width, component.VerticalHeight, mode);
        var sink = new RasterSink(columns, rows, width, Math.Max(1, component.VerticalHeight));
        component.DrawVertical(new Graphics(sink), state, width, new Region());
        return sink;
    }

    private static void Paint(Canvas canvas, IEnumerable<Brush> backgrounds)
    {
        foreach (Brush brush in backgrounds)
        {
            canvas.Paint(brush, 0, 0, canvas.Width, canvas.Height);
        }
    }

    private static Color ColorOf(SimpleLabel label) => label.Brush.ColorAt(0, 0.4f);

    /// <summary>The longest variant of a text that fits, the way SimpleLabel chooses it.</summary>
    internal static string TextOf(SimpleLabel label, int columns)
    {
        string text = label.Text ?? "";
        if (TextWidth.Measure(text) <= columns)
        {
            return text;
        }

        return label.AlternateText?.OrderByDescending(x => x.Length).FirstOrDefault(x => TextWidth.Measure(x) <= columns) ?? TextWidth.Fit(label.AlternateText?.MinBy(x => x.Length) ?? text, columns);
    }

    internal static Block CreateBlock(ILayoutComponent layoutComponent, LiveSplitState state, int columns, LayoutMode mode)
    {
        IComponent component = layoutComponent.Component;
        try
        {
            string type = component.GetType().Name;
            object inner = Peek.Raw(component, "InternalComponent");
            switch (component)
            {
                case SeparatorComponent:
                    return new Block(layoutComponent, 1, 0, c => c.HLine(0, 0, c.Width, Rgb.Blend(state.LayoutSettings.SeparatorsColor, Rgb.TerminalBackground)));
                case LogicComponent or ControlComponent:
                    component.Update(Ignore, state, columns * Unit, 0, mode);
                    return null;
            }

            switch (type)
            {
                case "BlankSpace":
                    int space = (int)Math.Round(component.VerticalHeight / 25);
                    return new Block(layoutComponent, Math.Max(component.VerticalHeight > 8 ? 1 : 0, space), 0, c => Paint(c, Run(component, state, c.Width, c.Height).Backgrounds));
                case "HotkeyIndicator":
                    return new Block(layoutComponent, 1, 0, c =>
                    {
                        Run(component, state, c.Width, 1);
                        c.HLine(0, 0, c.Width, Peek.Get<Color>(component, "CurrentColor"), "━");
                    });
                case "Title":
                    return Title(layoutComponent, state, columns);
                case "Timer":
                    return Timer(layoutComponent, state, columns);
                case "DetailedTimer":
                    return DetailedTimer(layoutComponent, state, columns);
                case "GraphCompositeComponent":
                    int height = Math.Clamp((int)Math.Round(component.VerticalHeight / 20), 3, 30);
                    return new Block(layoutComponent, height, 2, c => Run(component, state, c.Width, c.Height).DrawTo(c, false));
                case "SplitsComponent":
                    return Splits(layoutComponent, state, columns, mode);
            }

            if (inner is InfoTextComponent info)
            {
                return Info(layoutComponent, info.NameLabel, info.ValueLabel, () => info.DisplayTwoRows, state, columns);
            }

            if (Peek.Raw(component, "CounterNameLabel") is SimpleLabel name)
            {
                return Info(layoutComponent, name, Peek.Get<SimpleLabel>(component, "CounterValueLabel"), () => false, state, columns);
            }

            int rows = Math.Max(1, (int)Math.Round(component.VerticalHeight / 22));
            return new Block(layoutComponent, rows, 1, c => Run(component, state, c.Width, c.Height).DrawTo(c, true));
        }
        catch (Exception ex)
        {
            return new Block(layoutComponent, 1, 0, c => c.Text(1, 0, TextWidth.Fit($"{component.ComponentName}: {ex.Message}", c.Width - 2), Ui.Theme.Bad));
        }
    }

    private static Block Info(ILayoutComponent component, SimpleLabel name, SimpleLabel value, Func<bool> twoRows, LiveSplitState state, int columns)
    {
        RasterSink sink = Run(component.Component, state, columns, 1);
        bool two = twoRows();
        return new Block(component, two ? 2 : 1, 1, c =>
        {
            Paint(c, sink.Backgrounds);
            int width = c.Width - 2;
            if (name.HorizontalAlignment == StringAlignment.Center && (string.IsNullOrEmpty(name.Text) || string.IsNullOrEmpty(value.Text)))
            {
                SimpleLabel only = string.IsNullOrEmpty(name.Text) ? value : name;
                c.Text(1, (c.Height - 1) / 2, width, TextOf(only, width), Align.Center, ColorOf(only));
                return;
            }

            if (c.Height > 1)
            {
                c.Text(1, 0, TextOf(name, width), ColorOf(name));
                c.Text(1, 1, width, value.Text, Align.Right, ColorOf(value));
                return;
            }

            string right = TextWidth.Fit(value.Text, width);
            int used = TextWidth.Measure(right);
            c.Text(1, 0, TextOf(name, width - used - 1), ColorOf(name));
            c.Text(1, 0, width, right, Align.Right, ColorOf(value), null, Style.Bold);
        });
    }

    private static Block Title(ILayoutComponent component, LiveSplitState state, int columns)
    {
        RasterSink sink = Run(component.Component, state, columns, 2);
        var game = Peek.Get<SimpleLabel>(component.Component, "GameNameLabel");
        var category = Peek.Get<SimpleLabel>(component.Component, "CategoryNameLabel");
        var count = Peek.Get<SimpleLabel>(component.Component, "AttemptCountLabel");
        object settings = Peek.Raw(component.Component, "Settings");
        bool showCount = Peek.Get<bool>(settings, "ShowCount");
        Image icon = Peek.Get<bool>(settings, "DisplayGameIcon") ? state.Run.GameIcon : null;
        if (icon is { IsDecodable: false })
        {
            icon = null;
        }

        string alignment = Peek.Raw(settings, "TextAlignment")?.ToString();
        bool centered = alignment == "Center" || (alignment == "Auto" && icon == null);
        bool two = !string.IsNullOrEmpty(game.Text) && !string.IsNullOrEmpty(category.Text);
        int rows = icon != null ? 4 : two ? 2 : 1;
        return new Block(component, rows, two ? 2 : 1, c =>
        {
            Paint(c, sink.Backgrounds);
            int left = 1;
            if (icon != null && c.Height >= 2)
            {
                int iconColumns = Math.Min(c.Height * 2, c.Width / 3);
                ImageView.Draw(c, icon, 1, 0, iconColumns, c.Height);
                left += iconColumns + 1;
            }

            int width = c.Width - left - 1, top = (c.Height - (two ? 2 : 1)) / 2;
            string attempts = showCount ? count.Text : "";
            int reserved = attempts.Length == 0 ? 0 : attempts.Length + 1;
            void Line(SimpleLabel label, int y, int reserve, Style style)
            {
                string text = TextOf(label, width - reserve);
                int size = TextWidth.Measure(text), x = left;
                if (centered)
                {
                    x = Math.Min(left + ((width - size) / 2), left + width - reserve - size);
                }

                c.Text(x, y, text, ColorOf(label), null, style);
            }

            int bottom = two ? top + 1 : top;
            if (!string.IsNullOrEmpty(game.Text))
            {
                Line(game, top, two ? 0 : reserved, Style.Bold);
            }

            if (!string.IsNullOrEmpty(category.Text))
            {
                Line(category, bottom, reserved, 0);
            }

            c.Text(left, bottom, width, attempts, Align.Right, ColorOf(count));
        });
    }

    // ---- Timers ----

    private static int TimerRows(float pixels) => Math.Clamp((int)Math.Round(pixels / 13), 1, 20);

    /// <summary>Draws a time as large as it fits, right aligned like the original.</summary>
    private static int DrawTime(Canvas c, string big, string small, Brush bigBrush, Brush smallBrush, float decimalsSize, bool center, int left = 0)
    {
        for (int height = (c.Height * 2) - (c.Height > 2 ? 2 : 0); height >= 5; height--)
        {
            int smallHeight = Math.Clamp((int)Math.Round(height * decimalsSize / 50), 5, height);
            int width = BigText.Measure(big, height) + BigText.Measure(small, smallHeight);
            if (width > c.Width - 2 - left)
            {
                continue;
            }

            int x = center ? (c.Width - width) / 2 : c.Width - width;
            int bottom = c.Height + (height / 2) + (height % 2);
            BigText.Draw(c, x, bottom, big, height, bigBrush);
            BigText.Draw(c, x + BigText.Measure(big, height), bottom, small, smallHeight, smallBrush);
            return width + 1;
        }

        string text = big + small;
        c.Text(1, (c.Height - 1) / 2, c.Width - 2, text, center ? Align.Center : Align.Right, bigBrush.ColorAt(0, 0.3f), null, Style.Bold);
        return text.Length + 1;
    }

    private static int DrawTimer(Canvas c, IComponent timer, int left = 0)
    {
        object settings = Peek.Raw(timer, "Settings");
        var big = Peek.Get<SimpleLabel>(timer, "BigTextLabel");
        var small = Peek.Get<SimpleLabel>(timer, "SmallTextLabel");
        return DrawTime(c, big.Text, small.Text, big.Brush, small.Brush, Peek.Get(settings, "DecimalsSize", 35f), Peek.Get<bool>(settings, "CenterTimer"), left);
    }

    private static Block Timer(ILayoutComponent component, LiveSplitState state, int columns)
        => new(component, TimerRows(component.Component.VerticalHeight), 1, c =>
        {
            Paint(c, Run(component.Component, state, c.Width, c.Height).Backgrounds);
            DrawTimer(c, component.Component);
        });

    private static Block DetailedTimer(ILayoutComponent component, LiveSplitState state, int columns)
    {
        IComponent timer = component.Component;
        return new Block(component, Math.Max(4, TimerRows(timer.VerticalHeight)), 2, c =>
        {
            RasterSink sink = Run(timer, state, c.Width, c.Height);
            Paint(c, sink.Backgrounds.Take(1));
            object settings = Peek.Raw(timer, "Settings");
            var main = Peek.Get<IComponent>(timer, "InternalComponent");
            var segment = Peek.Get<IComponent>(timer, "SegmentTimer");
            float ratio = Peek.Get(settings, "SegmentTimerSizeRatio", 40f);
            int below = Math.Clamp((int)Math.Round(c.Height * ratio / 100), 1, Math.Max(1, c.Height - 1)), above = c.Height - below;

            bool running = state.CurrentSplitIndex >= 0;
            Image icon = running && Peek.Get<bool>(settings, "DisplayIcon") ? state.Run[Math.Min(state.CurrentSplitIndex, state.Run.Count - 1)].Icon : null;
            int left = 1;
            if (icon is { IsDecodable: true })
            {
                int size = Math.Min(c.Height, 4);
                ImageView.Draw(c, icon, 1, (c.Height - size) / 2, size * 2, size);
                left += (size * 2) + 1;
            }

            int usedAbove = DrawTimer(c.View(0, 0, c.Width, above), main, 0);
            int usedBelow = DrawTimer(c.View(0, above, c.Width, below), segment, 10);
            if (!running)
            {
                return;
            }

            if (Peek.Get<bool>(settings, "ShowSplitName"))
            {
                var name = Peek.Get<SimpleLabel>(timer, "SplitName");
                int space = c.Width - usedAbove - left;
                if (space > 3)
                {
                    c.Text(left, (above - 1) / 2, TextWidth.Fit(name.Text, space), ColorOf(name), null, Style.Bold);
                }
            }

            var lines = new List<(SimpleLabel label, SimpleLabel time)>();
            if (!Peek.Get<bool>(timer, "HideComparison1"))
            {
                lines.Add((Peek.Get<SimpleLabel>(timer, "LabelSegment"), Peek.Get<SimpleLabel>(timer, "SegmentTime")));
            }

            if (!Peek.Get<bool>(timer, "HideComparison2"))
            {
                lines.Add((Peek.Get<SimpleLabel>(timer, "LabelBest"), Peek.Get<SimpleLabel>(timer, "BestSegmentTime")));
            }

            int labelWidth = lines.Count == 0 ? 0 : lines.Max(x => TextWidth.Measure(x.label.Text)) + 1;
            for (int i = 0; i < Math.Min(lines.Count, below); i++)
            {
                int y = above + ((below - Math.Min(lines.Count, below)) / 2) + i;
                if (left + labelWidth + TextWidth.Measure(lines[i].time.Text) < c.Width - usedBelow)
                {
                    c.Text(left, y, lines[i].label.Text, ColorOf(lines[i].label));
                    c.Text(left + labelWidth, y, lines[i].time.Text, ColorOf(lines[i].time));
                }
            }
        });
    }

    // ---- Splits ----

    private static Block Splits(ILayoutComponent component, LiveSplitState state, int columns, LayoutMode mode)
    {
        RasterSink sink = Run(component.Component, state, columns, 1, mode);
        // The first pass measures, the second one knows the widths.
        component.Component.Update(Ignore, state, columns * Unit, 0, mode);
        var children = ((IEnumerable)Peek.Raw(component.Component, "Components")).Cast<IComponent>().Where(x => x is not ThinSeparatorComponent).ToList();
        object settings = Peek.Raw(component.Component, "Settings");
        bool twoRows = Peek.Get<bool>(settings, "Display2Rows");
        int RowsOf(IComponent x) => x is SeparatorComponent separator ? (separator.DisplayedSize > 1 ? 1 : 0) : x.GetType().Name == "LabelsComponent" ? 1 : twoRows ? 2 : 1;
        bool IsSplit(IComponent x) => x.GetType().Name == "SplitComponent";

        return new Block(component, children.Sum(RowsOf), Math.Min(3, children.Count) * (twoRows ? 2 : 1), c =>
        {
            Paint(c, sink.Backgrounds.Take(1));
            List<IComponent> shown = [.. children.Where(x => RowsOf(x) > 0)];

            // If there isn't enough space, keep what's around the current split.
            while (shown.Sum(RowsOf) > c.Height && shown.Count(IsSplit) > 1)
            {
                int current = shown.FindIndex(x => IsSplit(x) && Peek.Raw(x, "Split") == state.CurrentSplit && state.CurrentSplit != null);
                int first = shown.FindIndex(IsSplit), last = shown.FindLastIndex(IsSplit);
                bool pinned = Peek.Get<bool>(settings, "AlwaysShowLastSplit") && last > first + 1;
                int end = pinned ? shown.FindLastIndex(last - 1, IsSplit) : last;
                shown.RemoveAt(current >= 0 && current - first >= Math.Max(1, end - current) ? first : end > first && end != current ? end : first);
            }

            int y = 0;
            bool anyIcon = shown.Any(x => Peek.Get<bool>(x, "DisplayIcon") && Peek.Get<ISegment>(x, "Split")?.Icon != null);
            foreach (IComponent child in shown)
            {
                int rows = RowsOf(child);
                Canvas row = c.View(0, y, c.Width, rows);
                y += rows;
                if (child is SeparatorComponent)
                {
                    row.HLine(0, 0, c.Width, Rgb.Blend(state.LayoutSettings.SeparatorsColor, Rgb.TerminalBackground));
                    continue;
                }

                DrawSplit(row, child, state, settings, anyIcon);
            }
        });
    }

    private static int[] ColumnWidths(IComponent row, IList<SimpleLabel> labels, int available)
    {
        // Widths are in pixels and generous. Shrink them to what's needed if the names would suffer.
        var widths = ((IEnumerable)Peek.Raw(row, "ColumnWidths"))?.Cast<(int, float, float width)>().Select(x => (int)Math.Ceiling(x.width / Unit)).ToArray() ?? [];
        int[] result = [.. labels.Select((_, i) => i < widths.Length ? Math.Max(1, widths[i]) : 9)];
        while (result.Length > 0 && result.Sum() + result.Length > available * 2 / 3 && result.Max() > 7)
        {
            result[Array.IndexOf(result, result.Max())]--;
        }

        return result;
    }

    private static void DrawSplit(Canvas c, IComponent row, LiveSplitState state, object settings, bool iconSpace)
    {
        var sink = new RasterSink(c.Width, 1, c.Width * Unit, Math.Max(1, row.VerticalHeight));
        row.DrawVertical(new Graphics(sink), state, c.Width * Unit, new Region());
        Paint(c, sink.Backgrounds);

        IList<SimpleLabel> labels = Peek.Get<IList<SimpleLabel>>(row, "LabelsList") ?? [];
        bool isColumnHeader = row.GetType().Name == "LabelsComponent";
        var split = Peek.Get<ISegment>(row, "Split");
        if (split == null && !isColumnHeader)
        {
            return;
        }

        int bottom = c.Height - 1, right = c.Width - 1, nameEnd = right;
        bool active = Peek.Get<bool>(row, "IsActive");
        Style style = active ? Style.Bold : 0;

        if (Peek.Get<bool>(row, "Header"))
        {
            // The heading of a section in the Subsplits component.
            foreach (string label in new[] { "TimeLabel", "DeltaLabel" })
            {
                var time = Peek.Get<SimpleLabel>(row, label);
                if (!string.IsNullOrEmpty(time?.Text))
                {
                    int width = Math.Max(8, TextWidth.Measure(time.Text));
                    c.Text(right - width, bottom, width, time.Text, Align.Right, ColorOf(time));
                    right -= width + 1;
                }
            }

            nameEnd = right;
            style = Style.Bold;
        }
        else
        {
            int[] widths = ColumnWidths(row, labels, c.Width);
            for (int i = labels.Count - 1; i >= 0; i--)
            {
                SimpleLabel label = labels[i];
                string text = TextWidth.Fit(label.Text ?? "", Math.Max(widths[i], 1));
                int size = TextWidth.Measure(text);
                if (size > 0)
                {
                    c.Text(right - size, bottom, text, ColorOf(label), null, style);
                    nameEnd = right - size - 1;
                }

                right -= widths[i] + 1;
            }
        }

        if (isColumnHeader)
        {
            return;
        }

        int left = 1 + (Peek.Get<bool>(row, "Indent") ? 2 : 0);
        if (iconSpace && Peek.Get<bool>(row, "DisplayIcon"))
        {
            int size = c.Height * 2;
            if (split.Icon != null)
            {
                ImageView.Draw(c, split.Icon, left, 0, size, c.Height);
            }

            left += size + 1;
        }

        var name = Peek.Get<SimpleLabel>(row, "NameLabel");
        int space = (c.Height > 1 ? c.Width - 1 : nameEnd) - left;
        c.Text(left, 0, TextOf(name, space), ColorOf(name), null, style);
        if (Peek.Get<bool>(row, "IsHighlight"))
        {
            c.Set(0, 0, "›", Ui.Theme.Text);
        }
    }

    // ---- Horizontal layouts ----

    private void DrawHorizontal(Canvas canvas, ILayout layout, LiveSplitState state)
    {
        int height = Math.Min(canvas.Height, HorizontalRows(layout));
        var parts = new List<(ILayoutComponent component, int width, Action<Canvas> draw)>();
        foreach (ILayoutComponent component in layout.LayoutComponents)
        {
            if (component.Component is SeparatorComponent)
            {
                parts.Add((component, 1, c =>
                {
                    for (int i = 0; i < c.Height; i++)
                    {
                        c.Set(0, i, "│", Rgb.Blend(state.LayoutSettings.SeparatorsColor, Rgb.TerminalBackground));
                    }
                }));
                continue;
            }

            int width = component.Component.GetType().Name switch
            {
                "Timer" or "DetailedTimer" => Math.Clamp((int)(component.Component.HorizontalWidth / PixelsPerColumn), 24, 60),
                "GraphCompositeComponent" => Math.Clamp((int)(component.Component.HorizontalWidth / PixelsPerColumn), 12, 60),
                "Title" => 26,
                "BlankSpace" => Math.Clamp((int)(component.Component.HorizontalWidth / PixelsPerColumn), 1, 40),
                "SplitsComponent" => -1,
                _ => 18
            };
            Block block = CreateBlock(component, state, Math.Max(16, width), LayoutMode.Horizontal);
            if (block == null)
            {
                continue;
            }

            if (width < 0)
            {
                List<IComponent> splits = [.. ((IEnumerable)Peek.Raw(component.Component, "Components")).Cast<IComponent>().Where(x => x.GetType().Name == "SplitComponent" && Peek.Raw(x, "Split") != null)];
                object settings = Peek.Raw(component.Component, "Settings");
                parts.Add((component, splits.Count * 17, c =>
                {
                    int each = Math.Max(10, Math.Min(17, c.Width / Math.Max(1, splits.Count)));
                    for (int i = 0; i < splits.Count; i++)
                    {
                        DrawSplit(c.View(i * each, 0, each - 1, c.Height), splits[i], state, settings, false);
                    }
                }));
                continue;
            }

            parts.Add((component, width, c =>
            {
                Canvas view = block.Rows >= c.Height || block.Component.Component.GetType().Name is "Timer" or "DetailedTimer" or "GraphCompositeComponent" ? c : c.View(0, (c.Height - block.Rows) / 2, c.Width, block.Rows);
                if (Peek.Raw(component.Component, "InternalComponent") is InfoTextComponent info && c.Height > 1)
                {
                    c.Text(0, 0, c.Width, TextOf(info.NameLabel, c.Width), Align.Center, ColorOf(info.NameLabel));
                    c.Text(0, 1, c.Width, info.ValueLabel.Text, Align.Center, ColorOf(info.ValueLabel), null, Style.Bold);
                    return;
                }

                block.Draw(view);
            }));
        }

        int total = parts.Sum(x => x.width), x = 0;
        foreach ((ILayoutComponent component, int width, Action<Canvas> draw) in parts)
        {
            int columns = total <= canvas.Width ? width : width == 1 ? 1 : Math.Max(1, width * (canvas.Width - parts.Count) / total);
            if (x >= canvas.Width)
            {
                break;
            }

            Draw(canvas.View(x, 0, columns, height), new Block(component, height, 1, draw), new Rectangle(x, 0, columns, height), canvas);
            x += columns;
        }
    }

    public static int HorizontalRows(ILayout layout) => Math.Clamp((int)Math.Round(layout.HorizontalHeight / 13.0), 2, 12);
}
