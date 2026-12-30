using System.Collections;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Drawing;
using System.Linq;

namespace System.Windows.Forms.Layout
{
    public abstract class LayoutEngine
    {
        public virtual bool Layout(object container, LayoutEventArgs e) => false;
        internal virtual Size GetPreferredSize(Control c, Size proposed) => c.Size;
    }

    /// <summary>Docking and anchoring.</summary>
    internal sealed class DefaultLayout : LayoutEngine
    {
        public static readonly DefaultLayout Instance = new();

        public override bool Layout(object container, LayoutEventArgs e)
        {
            var c = (Control)container;
            Rectangle area = c.DisplayRectangle;
            Rectangle rest = area;
            // Docked controls are laid out back to front.
            for (int i = c.Controls.Count - 1; i >= 0; i--)
            {
                Control k = c.Controls[i];
                if (!k.OwnVisible || k.Dock == DockStyle.None) continue;
                Size size = k.AutoSize ? k.AutoSizeResult(k.Dock is DockStyle.Top or DockStyle.Bottom ? new Size(rest.Width, 0) : new Size(0, rest.Height)) : k.Size;
                switch (k.Dock)
                {
                    case DockStyle.Top: k.LayoutBounds(new Rectangle(rest.X, rest.Y, rest.Width, size.Height)); rest.Y += k.Height; rest.Height -= k.Height; break;
                    case DockStyle.Bottom: k.LayoutBounds(new Rectangle(rest.X, rest.Bottom - size.Height, rest.Width, size.Height)); rest.Height -= k.Height; break;
                    case DockStyle.Left: k.LayoutBounds(new Rectangle(rest.X, rest.Y, size.Width, rest.Height)); rest.X += k.Width; rest.Width -= k.Width; break;
                    case DockStyle.Right: k.LayoutBounds(new Rectangle(rest.Right - size.Width, rest.Y, size.Width, rest.Height)); rest.Width -= k.Width; break;
                    case DockStyle.Fill: k.LayoutBounds(new Rectangle(rest.X, rest.Y, Math.Max(0, rest.Width), Math.Max(0, rest.Height))); break;
                }
            }
            foreach (Control k in c.Controls)
            {
                if (k.Dock != DockStyle.None || k.AnchorParent.IsEmpty) continue;
                int dw = area.Width - k.AnchorParent.Width, dh = area.Height - k.AnchorParent.Height;
                Rectangle b = k.AnchorBase;
                (b.X, b.Width) = Stretch(b.X, b.Width, dw, (k.Anchor & AnchorStyles.Left) != 0, (k.Anchor & AnchorStyles.Right) != 0);
                (b.Y, b.Height) = Stretch(b.Y, b.Height, dh, (k.Anchor & AnchorStyles.Top) != 0, (k.Anchor & AnchorStyles.Bottom) != 0);
                k.LayoutBounds(b);
            }
            return c.AutoSize;
        }

        private static (int pos, int size) Stretch(int pos, int size, int delta, bool near, bool far)
            => (near, far) switch { (true, true) => (pos, size + delta), (false, true) => (pos + delta, size), (true, false) => (pos, size), _ => (pos + (delta / 2), size) };

        internal override Size GetPreferredSize(Control c, Size proposed)
        {
            int w = 0, h = 0, dockW = 0, dockH = 0;
            Rectangle area = c.DisplayRectangle;
            foreach (Control k in c.Controls)
            {
                if (!k.OwnVisible) continue;
                Size p = k.AutoSize ? k.AutoSizeResult(Size.Empty) : k.Size;
                switch (k.Dock)
                {
                    case DockStyle.None: w = Math.Max(w, k.Right - area.X + k.Margin.Right); h = Math.Max(h, k.Bottom - area.Y + k.Margin.Bottom); break;
                    case DockStyle.Top or DockStyle.Bottom: dockH += p.Height; w = Math.Max(w, p.Width); break;
                    case DockStyle.Left or DockStyle.Right: dockW += p.Width; h = Math.Max(h, p.Height); break;
                    default: w = Math.Max(w, p.Width); h = Math.Max(h, p.Height); break;
                }
            }
            Size chrome = new(c.Width - area.Width, c.Height - area.Height);
            return new Size(w + dockW + chrome.Width, h + dockH + chrome.Height);
        }
    }

    internal sealed class FlowLayout : LayoutEngine
    {
        public static readonly FlowLayout Instance = new();
        public override bool Layout(object container, LayoutEventArgs e) { Arrange((FlowLayoutPanel)container, ((Control)container).DisplayRectangle.Size, true); return ((Control)container).AutoSize; }
        internal override Size GetPreferredSize(Control c, Size proposed)
        {
            Size s = Arrange((FlowLayoutPanel)c, proposed.Width > 0 ? new Size(proposed.Width - c.Padding.Horizontal, int.MaxValue) : new Size(int.MaxValue, int.MaxValue), false);
            return new Size(s.Width + c.Padding.Horizontal, s.Height + c.Padding.Vertical);
        }
        private static Size Arrange(FlowLayoutPanel p, Size area, bool apply)
        {
            bool horizontal = p.FlowDirection is FlowDirection.LeftToRight or FlowDirection.RightToLeft;
            bool reverse = p.FlowDirection is FlowDirection.RightToLeft or FlowDirection.BottomUp;
            int limit = p.WrapContents ? (horizontal ? area.Width : area.Height) : int.MaxValue;
            Rectangle d = p.DisplayRectangle;
            int main = 0, cross = 0, line = 0, maxMain = 0;
            var row = new List<(Control c, int main, Size s)>();
            void Flush()
            {
                if (apply)
                    foreach ((Control c, int m, Size s) in row)
                    {
                        int along = horizontal ? s.Width : s.Height;
                        int pos = reverse ? (horizontal ? d.Width : d.Height) - m - along - (horizontal ? c.Margin.Right - c.Margin.Left : c.Margin.Bottom - c.Margin.Top) : m;
                        c.LayoutBounds(horizontal ? new Rectangle(d.X + pos, d.Y + cross + c.Margin.Top, s.Width, s.Height) : new Rectangle(d.X + cross + c.Margin.Left, d.Y + pos, s.Width, s.Height));
                    }
                row.Clear();
                cross += line; main = 0; line = 0;
            }
            foreach (Control c in p.Controls)
            {
                if (!c.OwnVisible) continue;
                Size s = c.AutoSize ? c.AutoSizeResult(Size.Empty) : c.Size;
                int m = horizontal ? s.Width + c.Margin.Horizontal : s.Height + c.Margin.Vertical;
                int x = horizontal ? s.Height + c.Margin.Vertical : s.Width + c.Margin.Horizontal;
                if (row.Count > 0 && main + m > limit) Flush();
                row.Add((c, main + (horizontal ? c.Margin.Left : c.Margin.Top), s));
                main += m;
                line = Math.Max(line, x);
                maxMain = Math.Max(maxMain, main);
            }
            Flush();
            return horizontal ? new Size(maxMain, cross) : new Size(cross, maxMain);
        }
    }

    internal sealed class TableLayout : LayoutEngine
    {
        public static readonly TableLayout Instance = new();

        private sealed class Cell { public Control C; public int Col, Row, ColSpan, RowSpan; }

        private static List<Cell> Assign(TableLayoutPanel t, out int cols, out int rows)
        {
            cols = Math.Max(1, t.ColumnCount);
            rows = Math.Max(1, t.RowCount);
            var cells = new List<Cell>();
            var used = new HashSet<(int, int)>();
            var flowing = new List<Cell>();
            // Narrow controls come first when several ask for the same cell.
            foreach (Control c in t.Controls.OrderBy(c => t.Info(c).ColumnSpan))
            {
                TableLayoutPanel.CellInfo i = t.Info(c);
                var cell = new Cell { C = c, Col = i.Column, Row = i.Row, ColSpan = Math.Max(1, i.ColumnSpan), RowSpan = Math.Max(1, i.RowSpan) };
                cells.Add(cell);
                if (cell.Col < 0 || cell.Row < 0) { if (c.OwnVisible) flowing.Add(cell); continue; }
                cols = Math.Max(cols, cell.Col + 1);
                // A cell that is already taken pushes the control on to the next free one.
                while (c.OwnVisible && used.Contains((cell.Col, cell.Row)))
                {
                    if (++cell.Col >= cols) { cell.Col = 0; cell.Row++; }
                }
                rows = Math.Max(rows, cell.Row + 1);
                if (c.OwnVisible) for (int x = 0; x < cell.ColSpan; x++) for (int y = 0; y < cell.RowSpan; y++) used.Add((cell.Col + x, cell.Row + y));
            }
            int n = 0;
            foreach (Cell cell in flowing.OrderBy(f => t.Controls.IndexOf(f.C)))
            {
                while (used.Contains((n % cols, n / cols))) n++;
                cell.Col = n % cols; cell.Row = n / cols;
                for (int x = 0; x < cell.ColSpan; x++) used.Add((cell.Col + x, cell.Row));
                rows = Math.Max(rows, cell.Row + 1);
                n++;
            }
            cells.RemoveAll(c => !c.C.OwnVisible);
            foreach (Cell c in cells) { c.ColSpan = Math.Min(c.ColSpan, cols - c.Col); c.RowSpan = Math.Min(c.RowSpan, rows - c.Row); }
            return cells;
        }

        private static (SizeType type, float value) Style(IList<TableLayoutStyle> styles, int i) => i < styles.Count ? (styles[i].SizeType, styles[i].Length) : (SizeType.AutoSize, 0);

        /// <summary>Content size of a child without margins, given the width it is going to get (0 = unconstrained).</summary>
        private static Size Measure(Control c, int width)
        {
            return c.AutoSize ? c.AutoSizeResult(new Size(width, 0)) : c.Constrain(c.DesignSize);
        }

        private static int[] Resolve(IList<TableLayoutStyle> styles, int count, int available, Func<int, int> autoSize, Func<int, int> percentMinimum)
        {
            var sizes = new int[count];
            float totalPercent = 0;
            int fixedSize = 0;
            for (int i = 0; i < count; i++)
            {
                (SizeType type, float value) = Style(styles, i);
                if (type == SizeType.Absolute) sizes[i] = (int)value;
                else if (type == SizeType.AutoSize) sizes[i] = autoSize(i);
                else totalPercent += value;
                fixedSize += sizes[i];
            }
            if (totalPercent > 0)
            {
                int rest;
                if (available > 0) rest = Math.Max(0, available - fixedSize);
                else
                {
                    // Unconstrained: large enough that every percentage gets what its content needs.
                    float need = 0;
                    for (int i = 0; i < count; i++)
                    {
                        (SizeType type, float value) = Style(styles, i);
                        if (type == SizeType.Percent && value > 0) need = Math.Max(need, percentMinimum(i) * totalPercent / value);
                    }
                    rest = (int)MathF.Ceiling(need);
                }
                int left = rest, last = -1;
                for (int i = 0; i < count; i++)
                {
                    (SizeType type, float value) = Style(styles, i);
                    if (type != SizeType.Percent) continue;
                    sizes[i] = (int)(rest * value / totalPercent);
                    left -= sizes[i];
                    last = i;
                }
                if (last >= 0) sizes[last] += left;
            }
            else if (available > fixedSize && count > 0)
            {
                // Without percentages the last row or column absorbs the remaining space.
                sizes[count - 1] += available - fixedSize;
            }
            // Too little room: the last ones give way.
            for (int i = count - 1, over = available > 0 ? sizes.Sum() - available : 0; i >= 0 && over > 0; i--)
            {
                int cut = Math.Min(sizes[i], over);
                sizes[i] -= cut;
                over -= cut;
            }
            return sizes;
        }

        private static void Compute(TableLayoutPanel t, Size available, out List<Cell> cells, out int[] widths, out int[] heights)
        {
            cells = Assign(t, out int cols, out int rows);
            List<Cell> all = cells;
            int ColumnContent(int i) => all.Where(c => c.Col == i && c.ColSpan == 1).Select(c => Measure(c.C, 0).Width + c.C.Margin.Horizontal).DefaultIfEmpty(0).Max();
            widths = Resolve(t.ColumnStyles.List, cols, available.Width, ColumnContent, ColumnContent);
            if (available.Width <= 0)
            {
                foreach (Cell c in cells.Where(c => c.ColSpan > 1))
                {
                    int need = Measure(c.C, 0).Width + c.C.Margin.Horizontal, have = 0;
                    for (int i = 0; i < c.ColSpan; i++) have += widths[c.Col + i];
                    if (need > have) widths[c.Col + c.ColSpan - 1] += need - have;
                }
            }
            int[] w = widths;
            int CellWidth(Cell c) { int s = 0; for (int i = 0; i < c.ColSpan; i++) s += w[c.Col + i]; return Math.Max(1, s - c.C.Margin.Horizontal); }
            int RowContent(int i) => all.Where(c => c.Row == i && c.RowSpan == 1).Select(c => Measure(c.C, CellWidth(c)).Height + c.C.Margin.Vertical).DefaultIfEmpty(0).Max();
            heights = Resolve(t.RowStyles.List, rows, available.Height, RowContent, RowContent);
        }

        internal override Size GetPreferredSize(Control c, Size proposed)
        {
            var t = (TableLayoutPanel)c;
            Compute(t, new Size(proposed.Width > 0 ? Math.Max(1, proposed.Width - t.Padding.Horizontal) : 0, 0), out _, out int[] w, out int[] h);
            return new Size(w.Sum() + t.Padding.Horizontal, h.Sum() + t.Padding.Vertical);
        }

        public override bool Layout(object container, LayoutEventArgs e)
        {
            var t = (TableLayoutPanel)container;
            Rectangle d = t.DisplayRectangle;
            Compute(t, new Size(Math.Max(1, d.Width), t.AutoScroll ? 0 : Math.Max(1, d.Height)), out List<Cell> cells, out int[] widths, out int[] heights);
            t.Widths = widths; t.Heights = heights;
            int[] xs = Offsets(widths), ys = Offsets(heights);
            foreach (Cell c in cells)
            {
                Padding m = c.C.Margin;
                var cell = new Rectangle(d.X + xs[c.Col] + m.Left, d.Y + ys[c.Row] + m.Top, xs[c.Col + c.ColSpan] - xs[c.Col] - m.Horizontal, ys[c.Row + c.RowSpan] - ys[c.Row] - m.Vertical);
                cell.Width = Math.Max(0, cell.Width);
                cell.Height = Math.Max(0, cell.Height);
                if (c.C.Dock == DockStyle.Fill) { c.C.LayoutBounds(cell); continue; }
                Size s = Measure(c.C, cell.Width);
                AnchorStyles a = c.C.Dock switch
                {
                    DockStyle.Top => AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right, DockStyle.Bottom => AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right,
                    DockStyle.Left => AnchorStyles.Left | AnchorStyles.Top | AnchorStyles.Bottom, DockStyle.Right => AnchorStyles.Right | AnchorStyles.Top | AnchorStyles.Bottom, _ => c.C.Anchor
                };
                (int x, int width) = Place(cell.X, cell.Width, s.Width, (a & AnchorStyles.Left) != 0, (a & AnchorStyles.Right) != 0);
                (int y, int height) = Place(cell.Y, cell.Height, s.Height, (a & AnchorStyles.Top) != 0, (a & AnchorStyles.Bottom) != 0);
                c.C.LayoutBounds(new Rectangle(x, y, width, height));
            }
            return t.AutoSize;
        }

        private static int[] Offsets(int[] sizes) { var o = new int[sizes.Length + 1]; for (int i = 0; i < sizes.Length; i++) o[i + 1] = o[i] + sizes[i]; return o; }
        private static (int, int) Place(int start, int space, int size, bool near, bool far)
        {
            if (near && far) return (start, space);
            size = Math.Min(size, space);
            return near ? (start, size) : far ? (start + space - size, size) : (start + ((space - size) / 2), size);
        }
    }
}

namespace System.Windows.Forms
{
    using System.Windows.Forms.Layout;

    public class FlowLayoutPanel : Panel
    {
        public FlowDirection FlowDirection { get; set { field = value; PerformLayout(); } }
        public bool WrapContents { get; set { field = value; PerformLayout(); } } = true;
        public override LayoutEngine LayoutEngine => FlowLayout.Instance;
        public void SetFlowBreak(Control c, bool v) { }
    }

    public abstract class TableLayoutStyle
    {
        internal TableLayoutPanel Owner;
        public SizeType SizeType { get; set { field = value; Owner?.PerformLayout(); } }
        internal float Length { get; set { field = value; Owner?.PerformLayout(); } }
    }
    public class ColumnStyle : TableLayoutStyle
    {
        public ColumnStyle() { }
        public ColumnStyle(SizeType type, float width = 0) { SizeType = type; Width = width; }
        public float Width { get => Length; set => Length = value; }
    }
    public class RowStyle : TableLayoutStyle
    {
        public RowStyle() { }
        public RowStyle(SizeType type, float height = 0) { SizeType = type; Height = height; }
        public float Height { get => Length; set => Length = value; }
    }
    public class TableLayoutStyleCollection<T>(TableLayoutPanel owner) : Collection<T> where T : TableLayoutStyle
    {
        internal IList<TableLayoutStyle> List => new Wrapper(this);
        private sealed class Wrapper(Collection<T> c) : ReadOnlyCollection<TableLayoutStyle>([.. c]);
        protected override void InsertItem(int i, T item) { item.Owner = owner; base.InsertItem(i, item); owner.PerformLayout(); }
        protected override void RemoveItem(int i) { base.RemoveItem(i); owner.PerformLayout(); }
        protected override void ClearItems() { base.ClearItems(); owner.PerformLayout(); }
    }
    public class TableLayoutColumnStyleCollection(TableLayoutPanel o) : TableLayoutStyleCollection<ColumnStyle>(o);
    public class TableLayoutRowStyleCollection(TableLayoutPanel o) : TableLayoutStyleCollection<RowStyle>(o);
    public enum TableLayoutPanelCellBorderStyle { None, Single, Inset }
    public enum TableLayoutPanelGrowStyle { FixedSize, AddRows, AddColumns }
    public struct TableLayoutPanelCellPosition(int column, int row) { public int Column { get; set; } = column; public int Row { get; set; } = row; }

    public class TableLayoutControlCollection(TableLayoutPanel owner) : Control.ControlCollection(owner)
    {
        public void Add(Control c, int column, int row)
        {
            TableLayoutPanel.CellInfo i = owner.Info(c);
            i.Column = column; i.Row = row;
            base.Add(c);
            owner.PerformLayout();
        }
    }

    public class TableLayoutPanel : Panel
    {
        internal sealed class CellInfo { public int Column = -1, Row = -1, ColumnSpan = 1, RowSpan = 1; }
        private readonly Runtime.CompilerServices.ConditionalWeakTable<Control, CellInfo> infos = [];
        internal int[] Widths = [], Heights = [];
        internal CellInfo Info(Control c) => infos.GetValue(c, _ => new CellInfo());
        public TableLayoutPanel() { ColumnStyles = new(this); RowStyles = new(this); }
        protected override ControlCollection CreateControlsInstance() => new TableLayoutControlCollection(this);
        public new TableLayoutControlCollection Controls => (TableLayoutControlCollection)base.Controls;
        public TableLayoutColumnStyleCollection ColumnStyles { get; }
        public TableLayoutRowStyleCollection RowStyles { get; }
        public int ColumnCount { get; set { field = value; PerformLayout(); } }
        public int RowCount { get; set { field = value; PerformLayout(); } }
        public TableLayoutPanelCellBorderStyle CellBorderStyle { get; set; }
        public TableLayoutPanelGrowStyle GrowStyle { get; set; } = TableLayoutPanelGrowStyle.AddRows;
        public override LayoutEngine LayoutEngine => TableLayout.Instance;
        public void SetColumnSpan(Control c, int n) { Info(c).ColumnSpan = n; PerformLayout(); }
        public void SetRowSpan(Control c, int n) { Info(c).RowSpan = n; PerformLayout(); }
        public int GetColumnSpan(Control c) => Info(c).ColumnSpan;
        public int GetRowSpan(Control c) => Info(c).RowSpan;
        public void SetColumn(Control c, int n) { Info(c).Column = n; PerformLayout(); }
        public void SetRow(Control c, int n) { Info(c).Row = n; PerformLayout(); }
        public int GetColumn(Control c) => Info(c).Column;
        public int GetRow(Control c) => Info(c).Row;
        public void SetCellPosition(Control c, TableLayoutPanelCellPosition p) { Info(c).Column = p.Column; Info(c).Row = p.Row; PerformLayout(); }
        public TableLayoutPanelCellPosition GetCellPosition(Control c) => new(Info(c).Column, Info(c).Row);
        public TableLayoutPanelCellPosition GetPositionFromControl(Control c) => GetCellPosition(c);
        public Control GetControlFromPosition(int column, int row) => Controls.FirstOrDefault(c => Info(c).Column == column && Info(c).Row == row);
        public int[] GetColumnWidths() => Widths;
        public int[] GetRowHeights() => Heights;
    }
}
