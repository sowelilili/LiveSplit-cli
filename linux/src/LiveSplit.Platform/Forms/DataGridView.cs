using System.Collections;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Drawing;
using System.Linq;

namespace System.Windows.Forms
{
    public enum DataGridViewTriState { NotSet, True, False }
    public enum DataGridViewContentAlignment { NotSet = 0, TopLeft = 1, TopCenter = 2, TopRight = 4, MiddleLeft = 16, MiddleCenter = 32, MiddleRight = 64, BottomLeft = 256, BottomCenter = 512, BottomRight = 1024 }
    public enum DataGridViewImageCellLayout { NotSet, Normal, Stretch, Zoom }
    public enum DataGridViewAutoSizeColumnMode { NotSet = 0, None = 1, ColumnHeader = 2, AllCellsExceptHeader = 4, AllCells = 6, DisplayedCells = 10, Fill = 16 }
    public enum DataGridViewAutoSizeColumnsMode { None = 1, ColumnHeader = 2, AllCells = 6, Fill = 16 }
    public enum DataGridViewColumnSortMode { NotSortable, Automatic, Programmatic }
    public enum DataGridViewSelectionMode { CellSelect, FullRowSelect, FullColumnSelect, RowHeaderSelect, ColumnHeaderSelect }
    public enum DataGridViewRowHeadersWidthSizeMode { EnableResizing, DisableResizing, AutoSizeToAllHeaders }
    public enum DataGridViewColumnHeadersHeightSizeMode { EnableResizing, DisableResizing, AutoSize }
    public enum DataGridViewHitTestType { None, Cell, ColumnHeader, RowHeader, TopLeftHeader, HorizontalScrollBar, VerticalScrollBar }
    public enum DataGridViewEditMode { EditOnEnter, EditOnKeystroke, EditOnKeystrokeOrF2, EditOnF2, EditProgrammatically }
    public enum DataGridViewCellBorderStyle { Custom, Single, Raised, Sunken, None }

    public class DataGridViewCellStyle
    {
        public DataGridViewContentAlignment Alignment { get; set; }
        public Color BackColor { get; set; }
        public Color ForeColor { get; set; }
        public Color SelectionBackColor { get; set; }
        public Color SelectionForeColor { get; set; }
        public Font Font { get; set; }
        public object NullValue { get; set; } = "";
        public string Format { get; set; } = "";
        public Padding Padding { get; set; }
        public DataGridViewTriState WrapMode { get; set; }
        internal DataGridViewCellStyle Copy() => (DataGridViewCellStyle)MemberwiseClone();
    }

    public class DataGridViewCellEventArgs(int column, int row) : EventArgs { public int ColumnIndex { get; } = column; public int RowIndex { get; } = row; }
    public class DataGridViewCellMouseEventArgs(int column, int row, int x, int y, MouseEventArgs e) : MouseEventArgs(e.Button, e.Clicks, x, y, e.Delta) { public int ColumnIndex { get; } = column; public int RowIndex { get; } = row; }
    public class DataGridViewCellFormattingEventArgs(int column, int row, object value, Type type, DataGridViewCellStyle style) : ConvertEventArgs(value, type) { public int ColumnIndex { get; } = column; public int RowIndex { get; } = row; public DataGridViewCellStyle CellStyle { get; set; } = style; public bool FormattingApplied { get; set; } }
    public class DataGridViewCellParsingEventArgs(int row, int column, object value, Type type, DataGridViewCellStyle style) : ConvertEventArgs(value, type) { public int ColumnIndex { get; } = column; public int RowIndex { get; } = row; public DataGridViewCellStyle InheritedCellStyle { get; set; } = style; public bool ParsingApplied { get; set; } }
    public class DataGridViewCellValidatingEventArgs(int column, int row, object value) : CancelEventArgs { public int ColumnIndex { get; } = column; public int RowIndex { get; } = row; public object FormattedValue { get; } = value; }
    public class DataGridViewCellCancelEventArgs(int column, int row) : CancelEventArgs { public int ColumnIndex { get; } = column; public int RowIndex { get; } = row; }
    [Flags] public enum DataGridViewDataErrorContexts { Formatting = 1, Parsing = 256, Commit = 512 }
    public class DataGridViewDataErrorEventArgs(Exception e, int column, int row) : CancelEventArgs { public DataGridViewDataErrorContexts Context => DataGridViewDataErrorContexts.Formatting; public Exception Exception { get; } = e; public int ColumnIndex { get; } = column; public int RowIndex { get; } = row; public bool ThrowException { get; set; } }
    public class DataGridViewEditingControlShowingEventArgs(Control c, DataGridViewCellStyle style) : EventArgs { public Control Control { get; } = c; public DataGridViewCellStyle CellStyle { get; set; } = style; }
    public delegate void DataGridViewCellEventHandler(object sender, DataGridViewCellEventArgs e);
    public delegate void DataGridViewCellMouseEventHandler(object sender, DataGridViewCellMouseEventArgs e);
    public delegate void DataGridViewCellFormattingEventHandler(object sender, DataGridViewCellFormattingEventArgs e);
    public delegate void DataGridViewCellParsingEventHandler(object sender, DataGridViewCellParsingEventArgs e);
    public delegate void DataGridViewCellValidatingEventHandler(object sender, DataGridViewCellValidatingEventArgs e);
    public delegate void DataGridViewCellCancelEventHandler(object sender, DataGridViewCellCancelEventArgs e);
    public delegate void DataGridViewDataErrorEventHandler(object sender, DataGridViewDataErrorEventArgs e);
    public delegate void DataGridViewEditingControlShowingEventHandler(object sender, DataGridViewEditingControlShowingEventArgs e);

    public class DataGridViewColumnHeaderCell { public ContextMenuStrip ContextMenuStrip { get; set; } public object Value { get; set; } public DataGridViewCellStyle Style { get; set; } = new(); }

    public abstract class DataGridViewColumn : Component
    {
        internal int LayoutWidth;
        public DataGridView DataGridView { get; internal set; }
        public string Name { get; set; } = "";
        public string HeaderText { get => field ?? Name; set { field = value; DataGridView?.Invalidate(); } }
        public string DataPropertyName { get; set; } = "";
        public string ToolTipText { get; set; }
        public int Width { get => DataGridView != null && LayoutWidth > 0 ? LayoutWidth : field; set { field = value; LayoutWidth = value; DataGridView?.LayoutColumns(); } } = 100;
        internal int OwnWidth => Width;
        public int MinimumWidth { get; set; } = 5;
        public float FillWeight { get; set; } = 100;
        public bool ReadOnly { get; set; }
        public bool Visible { get; set; } = true;
        public bool Frozen { get; set; }
        public object Tag { get; set; }
        public DataGridViewAutoSizeColumnMode AutoSizeMode { get; set; }
        public DataGridViewColumnSortMode SortMode { get; set; }
        public DataGridViewTriState Resizable { get; set; }
        public DataGridViewCellStyle DefaultCellStyle { get; set; } = new();
        public DataGridViewColumnHeaderCell HeaderCell { get; set; } = new();
        public int Index => DataGridView?.Columns.IndexOf(this) ?? -1;
        public int DisplayIndex => Index;
        public int GetPreferredWidth(DataGridViewAutoSizeColumnMode mode, bool fixedHeight) => TextRenderer.LineWidth(HeaderText, DataGridView?.Font ?? Control.DefaultFont) + 16;
        internal virtual Type ValueType => typeof(string);
        internal virtual bool Editable => true;
    }
    public class DataGridViewTextBoxColumn : DataGridViewColumn { public int MaxInputLength { get; set; } = 32767; }
    public class DataGridViewImageColumn : DataGridViewColumn { public DataGridViewImageCellLayout ImageLayout { get; set; } public Image Image { get; set; } internal override Type ValueType => typeof(Image); internal override bool Editable => false; }

    public class DataGridViewColumnCollection(DataGridView grid) : Collection<DataGridViewColumn>
    {
        public DataGridViewColumn this[string name] => this.FirstOrDefault(c => string.Equals(c.Name, name, StringComparison.OrdinalIgnoreCase));
        public bool Contains(string name) => this[name] != null;
        public new int Add(DataGridViewColumn c) { base.Add(c); return Count - 1; }
        public int Add(string name, string header) => Add(new DataGridViewTextBoxColumn { Name = name, HeaderText = header });
        public void AddRange(params DataGridViewColumn[] cs) { foreach (DataGridViewColumn c in cs) Add(c); }
        public void Remove(string name) => Remove(this[name]);
        protected override void InsertItem(int i, DataGridViewColumn c) { c.DataGridView = grid; base.InsertItem(i, c); grid.ColumnsChanged(); }
        protected override void RemoveItem(int i) { this[i].DataGridView = null; base.RemoveItem(i); grid.ColumnsChanged(); }
        protected override void ClearItems() { base.ClearItems(); grid.ColumnsChanged(); }
    }

    public class DataGridViewCell
    {
        internal DataGridViewCell(DataGridView g, int c, int r) { DataGridView = g; ColumnIndex = c; RowIndex = r; }
        public DataGridView DataGridView { get; }
        public int ColumnIndex { get; }
        public int RowIndex { get; }
        public DataGridViewColumn OwningColumn => DataGridView.Columns[ColumnIndex];
        public DataGridViewRow OwningRow => DataGridView.Rows[RowIndex];
        public bool Selected { get => DataGridView.IsSelected(ColumnIndex, RowIndex); set => DataGridView.SetSelected(ColumnIndex, RowIndex, value); }
        public bool ReadOnly => OwningColumn.ReadOnly || DataGridView.ReadOnly;
        public DataGridViewCellStyle Style { get; set; } = new();
        public object Value { get => DataGridView.GetValue(ColumnIndex, RowIndex); set => DataGridView.SetValue(ColumnIndex, RowIndex, value); }
        public object FormattedValue => DataGridView.Formatted(ColumnIndex, RowIndex, out _);
        public override bool Equals(object o) => o is DataGridViewCell c && c.DataGridView == DataGridView && c.ColumnIndex == ColumnIndex && c.RowIndex == RowIndex;
        public override int GetHashCode() => HashCode.Combine(ColumnIndex, RowIndex);
    }
    public class DataGridViewCellCollection(DataGridView g, int row) : IEnumerable<DataGridViewCell>
    {
        public int Count => g.Columns.Count;
        public DataGridViewCell this[int i] => new(g, i, row);
        public DataGridViewCell this[string name] => new(g, g.Columns[name].Index, row);
        public IEnumerator<DataGridViewCell> GetEnumerator() { for (int i = 0; i < Count; i++) yield return this[i]; }
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }
    public class DataGridViewRow
    {
        internal DataGridView Grid;
        public int Index { get; internal set; } = -1;
        public string ErrorText { get => Grid?.GetError(Index) ?? ""; set => Grid?.SetError(Index, value); }
        public DataGridViewCellCollection Cells => new(Grid, Index);
        public int Height { get; set; } = 22;
        public bool Selected { get => Cells.Any(c => c.Selected); set { foreach (DataGridViewCell c in Cells) c.Selected = value; } }
        public bool IsNewRow => false;
        public DataGridViewCellStyle DefaultCellStyle { get; set; } = new();
        public object DataBoundItem => Grid.BoundItem(Index);
        public int MinimumHeight { get; set; }
        public DataGridViewTriState Resizable { get; set; }
    }
    public class DataGridViewRowCollection(DataGridView g) : IEnumerable<DataGridViewRow>
    {
        public int Count => g.RowCount;
        public DataGridViewRow this[int i] => i >= 0 && i < Count ? new DataGridViewRow { Grid = g, Index = i } : throw new ArgumentOutOfRangeException(nameof(i));
        public IEnumerator<DataGridViewRow> GetEnumerator() { for (int i = 0; i < Count; i++) yield return this[i]; }
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }
    public class DataGridViewSelectedCellCollection(IEnumerable<DataGridViewCell> cells) : ReadOnlyCollection<DataGridViewCell>([.. cells]);

    /// <summary>A bound grid of text and image cells, as used by the splits editor.</summary>
    public class DataGridView : ScrollableControl, ISupportInitialize
    {
        private readonly HashSet<(int col, int row)> selection = [];
        private readonly Dictionary<int, string> errors = [];
        private (int col, int row) current = (-1, -1), anchor;
        private IList data;
        private int scrollRow, scrollX;
        private DataGridViewTextBoxEditingControl editor;
        private bool dragSelect, scrollDrag;
        private const int HeaderHeight = 23;

        public DataGridView() { Columns = new DataGridViewColumnCollection(this); Rows = new DataGridViewRowCollection(this); }
        protected override Size DefaultSize => new(240, 150);
        internal override bool Selectable => true;
        protected override Color OwnBackColor => SystemColors.Window;
        public DataGridViewColumnCollection Columns { get; }
        public DataGridViewRowCollection Rows { get; }
        public DataGridViewRow RowTemplate { get; set; } = new();
        public DataGridViewCellStyle ColumnHeadersDefaultCellStyle { get; set; } = new();
        public DataGridViewCellStyle DefaultCellStyle { get; set; } = new();
        public DataGridViewCellStyle RowsDefaultCellStyle { get; set; } = new();
        public DataGridViewCellStyle RowHeadersDefaultCellStyle { get; set; } = new();
        public DataGridViewCellStyle AlternatingRowsDefaultCellStyle { get; set; } = new();
        public DataGridViewColumnHeadersHeightSizeMode ColumnHeadersHeightSizeMode { get; set; }
        public DataGridViewRowHeadersWidthSizeMode RowHeadersWidthSizeMode { get; set; }
        public DataGridViewAutoSizeColumnsMode AutoSizeColumnsMode { get; set; } = DataGridViewAutoSizeColumnsMode.None;
        public DataGridViewSelectionMode SelectionMode { get; set; }
        public DataGridViewEditMode EditMode { get; set; } = DataGridViewEditMode.EditOnKeystrokeOrF2;
        public DataGridViewCellBorderStyle CellBorderStyle { get; set; }
        public bool AllowUserToAddRows { get; set; }
        public bool AllowUserToDeleteRows { get; set; }
        public bool AllowUserToResizeRows { get; set; }
        public bool AllowUserToResizeColumns { get; set; }
        public bool AllowUserToOrderColumns { get; set; }
        public bool AutoGenerateColumns { get; set; }
        public bool RowHeadersVisible { get; set; } = true;
        public bool ColumnHeadersVisible { get; set; } = true;
        public bool EnableHeadersVisualStyles { get; set; }
        public bool MultiSelect { get; set; } = true;
        public bool ReadOnly { get; set; }
        public bool ShowEditingIcon { get; set; }
        public bool ShowRowErrors { get; set; }
        public bool ShowCellErrors { get; set; }
        public int ColumnHeadersHeight { get; set; } = HeaderHeight;
        public int RowHeadersWidth { get; set; } = 41;
        public Color GridColor { get; set; } = Color.FromArgb(200, 200, 200);
        public Color BackgroundColor { get; set; } = SystemColors.AppWorkspace;
        public BorderStyle BorderStyle { get; set; } = BorderStyle.FixedSingle;
        public ScrollBars ScrollBars { get; set; } = ScrollBars.Both;
        public override bool AutoSize { get; set; }
        public int RowCount => data?.Count ?? 0;
        public int ColumnCount => Columns.Count;
        public Control EditingControl => editor;
        public bool IsCurrentCellInEditMode => editor != null;
        public bool IsCurrentCellDirty { get; private set; }
        public DataGridViewCell this[int c, int r] => new(this, c, r);

        public event DataGridViewCellEventHandler CellClick, CellDoubleClick, CellEndEdit, CellValueChanged, CellEnter, CellLeave, CellContentClick;
        public event DataGridViewCellMouseEventHandler CellMouseClick, CellMouseDown;
        public event DataGridViewCellFormattingEventHandler CellFormatting;
        public event DataGridViewCellParsingEventHandler CellParsing;
        public event DataGridViewCellValidatingEventHandler CellValidating;
        public event DataGridViewCellCancelEventHandler CellBeginEdit;
        public event DataGridViewDataErrorEventHandler DataError;
        public event DataGridViewEditingControlShowingEventHandler EditingControlShowing;
        public event EventHandler SelectionChanged, CurrentCellChanged;

        public void BeginInit() { }
        public void EndInit() { }

        #region Data
        public object DataSource
        {
            get => data;
            set
            {
                if (data is IBindingList old) old.ListChanged -= DataChanged;
                data = value as IList ?? (value as BindingSource)?.List;
                if (data is IBindingList b) b.ListChanged += DataChanged;
                DataChanged(null, null);
            }
        }
        private void DataChanged(object s, ListChangedEventArgs e)
        {
            selection.RemoveWhere(c => c.row >= RowCount);
            if (current.row >= RowCount) current = RowCount == 0 ? (-1, -1) : (current.col, RowCount - 1);
            if (current.row < 0 && RowCount > 0 && Columns.Count > 0) { current = (0, 0); selection.Add(current); SelectionChanged?.Invoke(this, EventArgs.Empty); }
            LayoutColumns();
            ScrollRows(scrollRow);
        }
        internal void ColumnsChanged()
        {
            CancelEdit();
            int before = selection.RemoveWhere(c => c.col >= Columns.Count);
            if (current.col >= Columns.Count) current.col = Columns.Count - 1;
            if (current == (-1, 0) && Columns.Count > 0) current.col = 0;
            if (current.row < 0 && RowCount > 0 && Columns.Count > 0) { current = (0, 0); selection.Add(current); before++; }
            LayoutColumns();
            if (before > 0) SelectionChanged?.Invoke(this, EventArgs.Empty);
        }
        internal object BoundItem(int row) => data[row];
        internal object GetValue(int col, int row)
        {
            string p = Columns[col].DataPropertyName;
            if (!string.IsNullOrEmpty(p) && data != null) return TypeDescriptor.GetProperties(data[row]).Find(p, true)?.GetValue(data[row]);
            var e = new DataGridViewCellFormattingEventArgs(col, row, null, Columns[col].ValueType, Style(col, row));
            CellFormatting?.Invoke(this, e);
            return e.Value;
        }
        internal void SetValue(int col, int row, object v)
        {
            string p = Columns[col].DataPropertyName;
            if (!string.IsNullOrEmpty(p)) TypeDescriptor.GetProperties(data[row]).Find(p, true)?.SetValue(data[row], v);
            CellValueChanged?.Invoke(this, new DataGridViewCellEventArgs(col, row));
            Invalidate();
        }
        private DataGridViewCellStyle Style(int col, int row)
        {
            DataGridViewCellStyle s = Columns[col].DefaultCellStyle.Copy();
            s.Font ??= DefaultCellStyle.Font ?? Font;
            if (s.ForeColor.IsEmpty) s.ForeColor = DefaultCellStyle.ForeColor.IsEmpty ? SystemColors.ControlText : DefaultCellStyle.ForeColor;
            if (s.BackColor.IsEmpty) s.BackColor = DefaultCellStyle.BackColor.IsEmpty ? SystemColors.Window : DefaultCellStyle.BackColor;
            return s;
        }
        internal object Formatted(int col, int row, out DataGridViewCellStyle style)
        {
            style = Style(col, row);
            string p = Columns[col].DataPropertyName;
            object v = !string.IsNullOrEmpty(p) ? GetValue(col, row) : null;
            var e = new DataGridViewCellFormattingEventArgs(col, row, v, Columns[col].ValueType, style);
            try { CellFormatting?.Invoke(this, e); }
            catch (Exception ex) { DataError?.Invoke(this, new DataGridViewDataErrorEventArgs(ex, col, row)); }
            style = e.CellStyle;
            return e.Value ?? style.NullValue;
        }
        internal string GetError(int row) => errors.GetValueOrDefault(row, "");
        internal void SetError(int row, string text) { if (string.IsNullOrEmpty(text)) errors.Remove(row); else errors[row] = text; Invalidate(); }
        public void NotifyCurrentCellDirty(bool dirty) { IsCurrentCellDirty = dirty; Invalidate(); }
        public void UpdateCellValue(int col, int row) => Invalidate();
        public void InvalidateColumn(int col) => Invalidate();
        public void InvalidateRow(int row) => Invalidate();
        public void InvalidateCell(DataGridViewCell c) => Invalidate();
        public void InvalidateCell(int c, int r) => Invalidate();
        #endregion

        #region Geometry
        private int RowHeight => Math.Max(20, RowTemplate.Height);
        private int Left0 => RowHeadersVisible ? RowHeadersWidth : 0;
        private int VisibleRows => Math.Max(1, (Height - HeaderHeight - 2 - (HorizontalBar ? ScrollBarPainter.Width : 0)) / RowHeight);
        private bool VerticalBar => RowCount > Math.Max(1, (Height - HeaderHeight - 2) / RowHeight);
        private int TotalWidth => Columns.Where(c => c.Visible).Sum(c => c.LayoutWidth) + Left0;
        private int ViewWidth => Width - 2 - (VerticalBar ? ScrollBarPainter.Width : 0);
        private bool HorizontalBar => TotalWidth > ViewWidth + 1;

        internal void LayoutColumns()
        {
            int available = ViewWidth - Left0;
            float weights = 0;
            var fill = new List<DataGridViewColumn>();
            foreach (DataGridViewColumn c in Columns)
            {
                if (!c.Visible) continue;
                DataGridViewAutoSizeColumnMode mode = c.AutoSizeMode == DataGridViewAutoSizeColumnMode.NotSet ? (DataGridViewAutoSizeColumnMode)AutoSizeColumnsMode : c.AutoSizeMode;
                if (mode == DataGridViewAutoSizeColumnMode.Fill) { fill.Add(c); weights += c.FillWeight; continue; }
                if (mode == DataGridViewAutoSizeColumnMode.ColumnHeader) c.LayoutWidth = Math.Max(c.MinimumWidth, TextRenderer.LineWidth(c.HeaderText, Font) + 14);
                else if (c.LayoutWidth <= 0) c.LayoutWidth = 100;
                available -= c.LayoutWidth;
            }
            foreach (DataGridViewColumn c in fill) c.LayoutWidth = Math.Max(Math.Max(c.MinimumWidth, 20), (int)(available * c.FillWeight / Math.Max(1, weights)));
            PlaceEditor();
            Invalidate();
        }
        protected override void OnSizeChanged(EventArgs e) { base.OnSizeChanged(e); if (Columns != null) { LayoutColumns(); ScrollRows(scrollRow); } }
        private void ScrollRows(int to) { scrollRow = Math.Clamp(to, 0, Math.Max(0, RowCount - VisibleRows)); scrollX = Math.Clamp(scrollX, 0, Math.Max(0, TotalWidth - ViewWidth)); PlaceEditor(); Invalidate(); }
        public int FirstDisplayedScrollingRowIndex { get => scrollRow; set => ScrollRows(value); }
        private int ColumnX(int col) { int x = 1 + Left0 - scrollX; for (int i = 0; i < col; i++) if (Columns[i].Visible) x += Columns[i].LayoutWidth; return x; }
        public Rectangle GetCellDisplayRectangle(int col, int row, bool cut) => new(ColumnX(col), 1 + HeaderHeight + ((row - scrollRow) * RowHeight), Columns[col].LayoutWidth, RowHeight);

        public sealed class HitTestInfo { public DataGridViewHitTestType Type { get; internal set; } public int ColumnIndex { get; internal set; } = -1; public int RowIndex { get; internal set; } = -1; }
        public HitTestInfo HitTest(int x, int y)
        {
            var h = new HitTestInfo();
            if (VerticalBar && x >= Width - ScrollBarPainter.Width - 1) { h.Type = DataGridViewHitTestType.VerticalScrollBar; return h; }
            if (HorizontalBar && y >= Height - ScrollBarPainter.Width - 1) { h.Type = DataGridViewHitTestType.HorizontalScrollBar; return h; }
            for (int c = 0; c < Columns.Count; c++) if (Columns[c].Visible && x >= ColumnX(c) && x < ColumnX(c) + Columns[c].LayoutWidth) h.ColumnIndex = c;
            if (y < 1 + HeaderHeight) { h.Type = h.ColumnIndex >= 0 ? DataGridViewHitTestType.ColumnHeader : DataGridViewHitTestType.None; return h; }
            int r = scrollRow + ((y - 1 - HeaderHeight) / RowHeight);
            if (r < RowCount && h.ColumnIndex >= 0) { h.RowIndex = r; h.Type = DataGridViewHitTestType.Cell; } else h.ColumnIndex = -1;
            return h;
        }
        #endregion

        #region Selection
        internal bool IsSelected(int c, int r) => selection.Contains((c, r));
        internal void SetSelected(int c, int r, bool v) { if (v ? selection.Add((c, r)) : selection.Remove((c, r))) { Invalidate(); SelectionChanged?.Invoke(this, EventArgs.Empty); } }
        public DataGridViewSelectedCellCollection SelectedCells => new(selection.Select(s => new DataGridViewCell(this, s.col, s.row)));
        public IReadOnlyList<DataGridViewRow> SelectedRows => [.. selection.Select(s => s.row).Distinct().Select(r => Rows[r])];
        public DataGridViewCell CurrentCell { get => current.row >= 0 && current.col >= 0 && current.row < RowCount && current.col < Columns.Count ? new DataGridViewCell(this, current.col, current.row) : null; set { if (value == null) { EndEdit(); current = (-1, -1); } else MoveTo(value.ColumnIndex, value.RowIndex, false, false); } }
        public DataGridViewRow CurrentRow => current.row >= 0 && current.row < RowCount ? Rows[current.row] : null;
        public Point CurrentCellAddress => new(current.col, current.row);
        public void ClearSelection() { selection.Clear(); Invalidate(); SelectionChanged?.Invoke(this, EventArgs.Empty); }
        public void SelectAll() { for (int c = 0; c < Columns.Count; c++) for (int r = 0; r < RowCount; r++) selection.Add((c, r)); Invalidate(); SelectionChanged?.Invoke(this, EventArgs.Empty); }

        private bool MoveTo(int col, int row, bool extend, bool toggle)
        {
            if (editor != null && (col, row) != current && !EndEdit()) return false;
            if (!extend) anchor = (col, row);
            if (toggle && MultiSelect) { if (!selection.Remove((col, row))) selection.Add((col, row)); }
            else
            {
                selection.Clear();
                if (extend && MultiSelect) for (int c = Math.Min(anchor.col, col); c <= Math.Max(anchor.col, col); c++) for (int r = Math.Min(anchor.row, row); r <= Math.Max(anchor.row, row); r++) selection.Add((c, r));
                else selection.Add((col, row));
            }
            bool changed = current != (col, row);
            if (!extend) current = (col, row);
            if (row < scrollRow) ScrollRows(row); else if (row >= scrollRow + VisibleRows) ScrollRows(row - VisibleRows + 1);
            Rectangle x = GetCellDisplayRectangle(col, row, false);
            if (x.Right > ViewWidth) scrollX += x.Right - ViewWidth; else if (x.X < Left0) scrollX = Math.Max(0, scrollX - (Left0 - x.X) - 1);
            Invalidate();
            SelectionChanged?.Invoke(this, EventArgs.Empty);
            if (changed) { CurrentCellChanged?.Invoke(this, EventArgs.Empty); CellEnter?.Invoke(this, new DataGridViewCellEventArgs(col, row)); }
            return true;
        }
        #endregion

        #region Editing
        public bool BeginEdit(bool selectAll) => StartEdit(null, selectAll);
        private bool StartEdit(string typed, bool selectAll)
        {
            if (editor != null || CurrentCell == null || ReadOnly || Columns[current.col].ReadOnly || !Columns[current.col].Editable) return false;
            var begin = new DataGridViewCellCancelEventArgs(current.col, current.row);
            CellBeginEdit?.Invoke(this, begin);
            if (begin.Cancel) return false;
            object v = Formatted(current.col, current.row, out DataGridViewCellStyle style);
            editor = new DataGridViewTextBoxEditingControl { Text = v?.ToString() ?? "", Font = Font, BorderStyle = BorderStyle.None, BackColor = Color.White, TextAlign = style.Alignment == DataGridViewContentAlignment.MiddleRight ? HorizontalAlignment.Right : HorizontalAlignment.Left };
            Controls.Add(editor);
            PlaceEditor();
            EditingControlShowing?.Invoke(this, new DataGridViewEditingControlShowingEventArgs(editor, style));
            editor.Focus();
            if (typed != null) { editor.Text = typed; editor.SelectionStart = typed.Length; }
            else if (selectAll) editor.SelectAll(); else editor.SelectionStart = editor.Text.Length;
            editor.LostFocus += EditorLostFocus;
            editor.TextChanged += (_, _) => NotifyCurrentCellDirty(true);
            return true;
        }
        private void EditorLostFocus(object s, EventArgs e) { if (editor != null && FindHost()?.Active == true) EndEdit(); }
        private void PlaceEditor()
        {
            if (editor == null) return;
            Rectangle r = GetCellDisplayRectangle(current.col, current.row, true);
            editor.SetBounds(r.X, r.Y + 1, r.Width - 1, r.Height - 2);
        }
        public bool EndEdit()
        {
            if (editor == null) return true;
            string text = editor.Text;
            object before = Formatted(current.col, current.row, out DataGridViewCellStyle style);
            if (text != (before?.ToString() ?? ""))
            {
                var v = new DataGridViewCellValidatingEventArgs(current.col, current.row, text);
                CellValidating?.Invoke(this, v);
                if (v.Cancel) { editor.Focus(); return false; }
                var p = new DataGridViewCellParsingEventArgs(current.row, current.col, text, typeof(object), style);
                try { CellParsing?.Invoke(this, p); if (!string.IsNullOrEmpty(Columns[current.col].DataPropertyName)) SetValue(current.col, current.row, p.Value); }
                catch (Exception ex) { DataError?.Invoke(this, new DataGridViewDataErrorEventArgs(ex, current.col, current.row)); }
            }
            CloseEditor();
            CellEndEdit?.Invoke(this, new DataGridViewCellEventArgs(current.col, current.row));
            return true;
        }
        public bool CancelEdit() { if (editor == null) return true; CloseEditor(); if (current.row >= 0) CellEndEdit?.Invoke(this, new DataGridViewCellEventArgs(current.col, current.row)); return true; }
        private void CloseEditor()
        {
            DataGridViewTextBoxEditingControl e = editor;
            editor = null;
            IsCurrentCellDirty = false;
            e.LostFocus -= EditorLostFocus;
            bool focused = e.Focused;
            Controls.Remove(e);
            if (focused || FindHost()?.Focused == null) Focus();
            Invalidate();
        }
        public bool CommitEdit(int context) => EndEdit();

        protected override bool ProcessCmdKey(ref Message msg, Keys k)
        {
            if (editor != null)
            {
                switch (k & Keys.KeyCode)
                {
                    case Keys.Enter: if (EndEdit() && current.row < RowCount - 1) MoveTo(current.col, current.row + 1, false, false); return true;
                    case Keys.Escape: CancelEdit(); return true;
                    case Keys.Tab: if (EndEdit()) Step((k & Keys.Shift) != 0 ? -1 : 1); return true;
                    case Keys.Up: if (EndEdit() && current.row > 0) MoveTo(current.col, current.row - 1, false, false); return true;
                    case Keys.Down: if (EndEdit() && current.row < RowCount - 1) MoveTo(current.col, current.row + 1, false, false); return true;
                }
            }
            return base.ProcessCmdKey(ref msg, k);
        }
        private void Step(int d)
        {
            int i = (current.row * Columns.Count) + current.col + d;
            if (i >= 0 && i < RowCount * Columns.Count) MoveTo(i % Columns.Count, i / Columns.Count, false, false);
        }
        #endregion

        #region Input
        protected override bool IsInputKey(Keys k) => (k & Keys.KeyCode) is Keys.Up or Keys.Down or Keys.Left or Keys.Right or Keys.Enter or Keys.Tab;
        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.Handled || current.row < 0) return;
            (int c, int r) = e.Shift && selection.Count > 1 ? FarCorner() : current;
            switch (e.KeyCode)
            {
                case Keys.Up: if (r > 0) MoveTo(c, r - 1, e.Shift, false); break;
                case Keys.Down: if (r < RowCount - 1) MoveTo(c, r + 1, e.Shift, false); break;
                case Keys.Enter: if (current.row < RowCount - 1) MoveTo(current.col, current.row + 1, false, false); break;
                case Keys.Left: if (c > 0) MoveTo(c - 1, r, e.Shift, false); break;
                case Keys.Right: if (c < Columns.Count - 1) MoveTo(c + 1, r, e.Shift, false); break;
                case Keys.Tab: Step(e.Shift ? -1 : 1); break;
                case Keys.Home: MoveTo(0, e.Control ? 0 : r, e.Shift, false); break;
                case Keys.End: MoveTo(Columns.Count - 1, e.Control ? RowCount - 1 : r, e.Shift, false); break;
                case Keys.PageUp: MoveTo(c, Math.Max(0, r - VisibleRows), e.Shift, false); break;
                case Keys.PageDown: MoveTo(c, Math.Min(RowCount - 1, r + VisibleRows), e.Shift, false); break;
                case Keys.F2: StartEdit(null, false); break;
                case Keys.A when e.Control: SelectAll(); break;
                case Keys.C when e.Control: CopySelection(); break;
            }
        }
        private (int, int) FarCorner() => (selection.Min(s => s.col) < anchor.col ? selection.Min(s => s.col) : selection.Max(s => s.col), selection.Min(s => s.row) < anchor.row ? selection.Min(s => s.row) : selection.Max(s => s.row));
        public DataObject GetClipboardContent()
            => new(string.Join(Environment.NewLine, selection.GroupBy(s => s.row).OrderBy(g => g.Key).Select(g => string.Join('\t', g.OrderBy(s => s.col).Select(s => Formatted(s.col, s.row, out _) is string t ? t : "")))));
        private void CopySelection() => Clipboard.SetDataObject(GetClipboardContent());
        protected override void OnKeyPress(KeyPressEventArgs e) { base.OnKeyPress(e); if (!e.Handled && e.KeyChar >= ' ') StartEdit(e.KeyChar.ToString(), false); }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            HitTestInfo h = HitTest(e.X, e.Y);
            if (h.Type == DataGridViewHitTestType.VerticalScrollBar) { scrollDrag = true; ScrollRows(ScrollBarPainter.ValueAt(e.Y - HeaderHeight, Height - HeaderHeight, RowCount, VisibleRows)); return; }
            if (h.Type == DataGridViewHitTestType.HorizontalScrollBar) { scrollX = (int)((long)e.X * TotalWidth / Math.Max(1, Width)) - (ViewWidth / 2); ScrollRows(scrollRow); return; }
            base.OnMouseDown(e);
            if (h.Type == DataGridViewHitTestType.ColumnHeader && e.Button == MouseButtons.Right) { Columns[h.ColumnIndex].HeaderCell.ContextMenuStrip?.Show(this, e.Location); return; }
            if (h.Type != DataGridViewHitTestType.Cell) { EndEdit(); return; }
            bool again = current == (h.ColumnIndex, h.RowIndex) && selection.Count == 1 && e.Clicks == 1;
            if (!MoveTo(h.ColumnIndex, h.RowIndex, (ModifierKeys & Keys.Shift) != 0, (ModifierKeys & Keys.Control) != 0)) return;
            dragSelect = e.Button == MouseButtons.Left;
            CellClick?.Invoke(this, new DataGridViewCellEventArgs(h.ColumnIndex, h.RowIndex));
            if (e.Clicks == 2) { CellDoubleClick?.Invoke(this, new DataGridViewCellEventArgs(h.ColumnIndex, h.RowIndex)); dragSelect = false; StartEdit(null, false); }
            else if (again && e.Button == MouseButtons.Left) { dragSelect = false; StartEdit(null, true); }
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (scrollDrag) { ScrollRows(ScrollBarPainter.ValueAt(e.Y - HeaderHeight, Height - HeaderHeight, RowCount, VisibleRows)); return; }
            if (!dragSelect || !MultiSelect) return;
            HitTestInfo h = HitTest(e.X, e.Y);
            if (h.Type == DataGridViewHitTestType.Cell && (h.ColumnIndex, h.RowIndex) != current) MoveTo(h.ColumnIndex, h.RowIndex, true, false);
        }
        protected override void OnMouseUp(MouseEventArgs e) { dragSelect = scrollDrag = false; base.OnMouseUp(e); }
        protected override void OnMouseWheel(MouseEventArgs e) { if (VerticalBar) { ScrollRows(scrollRow - (e.Delta / 40)); if (e is HandledMouseEventArgs h) h.Handled = true; } else base.OnMouseWheel(e); }
        #endregion

        protected override void OnPaintBackground(PaintEventArgs e) => e.Graphics.FillRectangle(new SolidBrush(BackgroundColor), 0, 0, Width, Height);
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            var line = new Pen(GridColor);
            int bottom = Height - (HorizontalBar ? ScrollBarPainter.Width : 0);
            for (int r = scrollRow; r < Math.Min(RowCount, scrollRow + VisibleRows + 1); r++)
            {
                for (int c = 0; c < Columns.Count; c++)
                {
                    if (!Columns[c].Visible) continue;
                    Rectangle x = GetCellDisplayRectangle(c, r, false);
                    if (x.Right < 0 || x.X > Width || x.Y > bottom) continue;
                    bool sel = selection.Contains((c, r));
                    object v = Formatted(c, r, out DataGridViewCellStyle s);
                    g.FillRectangle(new SolidBrush(sel ? SystemColors.Highlight : s.BackColor), x);
                    if (v is Image img) { if (!img.IsDisposed && img.Width > 1) DrawImage(g, img, Rectangle.Inflate(x, -2, -2), ImageLayout.Zoom); }
                    else if (v != null) TextRenderer.DrawText(g, v.ToString(), s.Font, new Rectangle(x.X + 3, x.Y, x.Width - 7, x.Height), sel ? SystemColors.HighlightText : s.ForeColor, (s.Alignment == DataGridViewContentAlignment.MiddleRight ? TextFormatFlags.Right : s.Alignment == DataGridViewContentAlignment.MiddleCenter ? TextFormatFlags.HorizontalCenter : 0) | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
                    g.DrawLine(line, x.X, x.Bottom - 1, x.Right - 1, x.Bottom - 1);
                    g.DrawLine(line, x.Right - 1, x.Y, x.Right - 1, x.Bottom - 1);
                }
                if (errors.ContainsKey(r)) { Rectangle x = GetCellDisplayRectangle(0, r, false); g.DrawRectangle(new Pen(Color.Red, 2), x.X + 1, x.Y + 1, TotalWidth - 4, x.Height - 4); }
            }
            g.FillRectangle(new SolidBrush(SystemColors.Window), 1, 1, Width - 2, HeaderHeight);
            for (int c = 0; c < Columns.Count; c++)
            {
                if (!Columns[c].Visible) continue;
                var x = new Rectangle(ColumnX(c), 1, Columns[c].LayoutWidth, HeaderHeight);
                TextRenderer.DrawText(g, Columns[c].HeaderText, Font, new Rectangle(x.X + 4, x.Y, x.Width - 6, x.Height), ForeColor, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
                g.DrawLine(line, x.Right - 1, x.Y, x.Right - 1, x.Bottom - 1);
            }
            g.DrawLine(line, 1, HeaderHeight, Math.Min(Width, TotalWidth), HeaderHeight);
            if (VerticalBar) ScrollBarPainter.Draw(g, new Rectangle(Width - ScrollBarPainter.Width - 1, HeaderHeight + 1, ScrollBarPainter.Width, Height - HeaderHeight - 2), scrollRow, RowCount, VisibleRows);
            if (HorizontalBar)
            {
                g.FillRectangle(new SolidBrush(Color.FromArgb(240, 240, 240)), 1, Height - ScrollBarPainter.Width - 1, Width - 2, ScrollBarPainter.Width + 1);
                int w = Math.Max(20, (int)((long)ViewWidth * ViewWidth / TotalWidth)), at = (int)((long)(ViewWidth - w) * scrollX / Math.Max(1, TotalWidth - ViewWidth));
                g.FillRectangle(new SolidBrush(Color.FromArgb(176, 176, 176)), 1 + at, Height - ScrollBarPainter.Width + 2, w, ScrollBarPainter.Width - 6);
            }
            if (BorderStyle != BorderStyle.None) g.DrawRectangle(new Pen(Theme.Border), 0, 0, Width - 1, Height - 1);
        }
    }
    public class DataGridViewTextBoxEditingControl : TextBox;
}
