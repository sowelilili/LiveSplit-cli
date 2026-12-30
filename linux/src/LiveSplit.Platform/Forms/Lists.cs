using System.Collections;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Linq;

namespace System.Windows.Forms
{
    public abstract class ListControl : Control
    {
        private object dataSource;
        internal IList Bound;
        public string DisplayMember { get; set { field = value; ItemsChanged(); } } = "";
        public string ValueMember { get; set; } = "";
        public bool FormattingEnabled { get; set; }
        public string FormatString { get; set; } = "";
        public event ListControlConvertEventHandler Format;
        public event EventHandler DataSourceChanged, SelectedValueChanged;
        public abstract int SelectedIndex { get; set; }
        internal abstract IList Source { get; }
        internal virtual void ItemsChanged() => Invalidate();
        /// <summary>Changes the selection without events, which is what happens when items are removed.</summary>
        internal abstract void SelectSilently(int index);
        protected virtual void OnSelectedValueChanged(EventArgs e) => SelectedValueChanged?.Invoke(this, e);

        public object DataSource
        {
            get => dataSource;
            set
            {
                if (Bound is IBindingList old) old.ListChanged -= BoundChanged;
                dataSource = value;
                Bound = value switch { null => null, BindingSource bs => bs.List, IListSource ls => ls.GetList(), IList l => l, IEnumerable e => e.Cast<object>().ToList(), _ => throw new ArgumentException("Complex DataBinding accepts as a data source either an IList or an IListSource.") };
                if (Bound is IBindingList b) b.ListChanged += BoundChanged;
                if (value is BindingSource src) src.DataSourceChanged += (_, _) => { Bound = src.List; ItemsChanged(); };
                ItemsChanged();
                SelectedIndex = Bound is { Count: > 0 } ? 0 : -1;
                DataSourceChanged?.Invoke(this, EventArgs.Empty);
            }
        }
        private void BoundChanged(object s, ListChangedEventArgs e)
        {
            if (Application.IsUIThread) Changed(); else Application.Post(Changed);
            void Changed() { if (SelectedIndex >= Source.Count) SelectedIndex = Source.Count - 1; ItemsChanged(); }
        }

        private object Member(object item, string member)
        {
            if (item == null || string.IsNullOrEmpty(member)) return item;
            PropertyDescriptor p = TypeDescriptor.GetProperties(item).Find(member, true);
            return p == null ? item : p.GetValue(item);
        }
        public string GetItemText(object item)
        {
            if (item == null) return "";
            object v = Member(item, DisplayMember);
            if (Format != null) { var e = new ListControlConvertEventArgs(v, typeof(string), item); Format(this, e); v = e.Value; }
            return v?.ToString() ?? "";
        }
        public object SelectedValue
        {
            get => SelectedIndex >= 0 ? Member(Source[SelectedIndex], ValueMember) : null;
            set { for (int i = 0; i < Source.Count; i++) if (Equals(Member(Source[i], ValueMember), value)) { SelectedIndex = i; return; } SelectedIndex = -1; }
        }
    }

    public class ListItemCollection(ListControl owner) : IList
    {
        internal readonly List<object> Items = [];
        private IList Data => owner.Bound ?? Items;
        public int Count => Data.Count;
        public object this[int i] { get => Data[i]; set { Data[i] = value; owner.ItemsChanged(); } }
        public virtual int Add(object o) { Items.Add(o); Added(Items.Count - 1); owner.ItemsChanged(); return Items.Count - 1; }
        internal virtual void Added(int i) { }
        internal virtual void Removed(int i) { }
        public void AddRange(object[] os) { foreach (object o in os) { Items.Add(o); Added(Items.Count - 1); } owner.ItemsChanged(); }
        public void AddRange(IEnumerable os) => AddRange([.. os.Cast<object>()]);
        public void Insert(int i, object o) { Items.Insert(i, o); Added(i); owner.ItemsChanged(); }
        public void Remove(object o) { int i = Items.IndexOf(o); if (i >= 0) RemoveAt(i); }
        public void RemoveAt(int i)
        {
            int sel = owner.SelectedIndex;
            Items.RemoveAt(i);
            Removed(i);
            if (sel == i) owner.SelectSilently(-1); else if (sel > i) owner.SelectSilently(sel - 1);
            owner.ItemsChanged();
        }
        public virtual void Clear() { Items.Clear(); owner.SelectSilently(-1); owner.ItemsChanged(); }
        public bool Contains(object o) => Data.Contains(o);
        public int IndexOf(object o) => Data.IndexOf(o);
        public void CopyTo(Array a, int i) => Data.CopyTo(a, i);
        public IEnumerator GetEnumerator() => Data.GetEnumerator();
        public bool IsReadOnly => false; public bool IsFixedSize => false; public bool IsSynchronized => false; public object SyncRoot => this;
    }

    public class ListBox : ListControl
    {
        public const int NoMatches = -1;
        private readonly SortedSet<int> selected = [];
        private int focusIndex = -1, scroll, updating;
        private bool scrollDrag;
        public ListBox() => Items = CreateItems();
        internal virtual ListItemCollection CreateItems() => new ObjectCollection(this);
        public class ObjectCollection(ListBox owner) : ListItemCollection(owner);
        protected override Size DefaultSize => new(120, 96);
        internal override bool Selectable => true;
        protected override Color OwnBackColor => SystemColors.Window;
        protected override Color OwnForeColor => SystemColors.WindowText;
        public ListItemCollection Items { get; }
        internal override IList Source => Bound ?? (IList)Items;
        public SelectionMode SelectionMode { get; set; } = SelectionMode.One;
        public DrawMode DrawMode { get; set; }
        public BorderStyle BorderStyle { get; set; } = BorderStyle.Fixed3D;
        public bool IntegralHeight { get; set; } = true;
        public bool HorizontalScrollbar { get; set; }
        public bool ScrollAlwaysVisible { get; set; }
        public bool Sorted { get; set; }
        private int itemHeight;
        public int ItemHeight { get => itemHeight > 0 && DrawMode != DrawMode.Normal ? itemHeight : TextRenderer.LineHeight(Font); set => itemHeight = value; }
        public int TopIndex { get => scroll; set { scroll = Math.Clamp(value, 0, MaxScroll); Invalidate(); } }
        private int Page => Math.Max(1, (Height - 4) / ItemHeight);
        private int MaxScroll => Math.Max(0, Source.Count - Page);
        internal bool HasBar => Source.Count > Page;
        public event EventHandler SelectedIndexChanged;
        public event DrawItemEventHandler DrawItem;
        public event MeasureItemEventHandler MeasureItem;
        protected virtual void OnDrawItem(DrawItemEventArgs e) => DrawItem?.Invoke(this, e);
        protected virtual void OnSelectedIndexChanged(EventArgs e) { SelectedIndexChanged?.Invoke(this, e); OnSelectedValueChanged(e); }

        public override int SelectedIndex
        {
            get => selected.Count > 0 ? selected.Min : -1;
            set
            {
                if (value >= Source.Count) throw new ArgumentOutOfRangeException(nameof(SelectedIndex));
                if (selected.Count == 1 && value == SelectedIndex || value < 0 && selected.Count == 0) return;
                if (SelectionMode is SelectionMode.One or SelectionMode.None || value < 0) selected.Clear();
                if (value >= 0) selected.Add(value);
                focusIndex = value;
                Reveal();
                OnSelectedIndexChanged(EventArgs.Empty);
            }
        }
        public object SelectedItem { get => SelectedIndex >= 0 && SelectedIndex < Source.Count ? Source[SelectedIndex] : null; set => SelectedIndex = value == null ? -1 : Source.IndexOf(value); }
        public IReadOnlyList<int> SelectedIndices => [.. selected];
        public IList SelectedItems => selected.Where(i => i < Source.Count).Select(i => Source[i]).ToList();
        public bool GetSelected(int i) => selected.Contains(i);
        public void SetSelected(int i, bool v) { if (v ? selected.Add(i) : selected.Remove(i)) { Invalidate(); OnSelectedIndexChanged(EventArgs.Empty); } }
        public void ClearSelected() { if (selected.Count > 0) { selected.Clear(); Invalidate(); OnSelectedIndexChanged(EventArgs.Empty); } }
        public void BeginUpdate() => updating++;
        public void EndUpdate() { updating--; Invalidate(); }
        public int FindString(string s) { for (int i = 0; i < Source.Count; i++) if (GetItemText(Source[i]).StartsWith(s, StringComparison.CurrentCultureIgnoreCase)) return i; return -1; }
        public int FindStringExact(string s) { for (int i = 0; i < Source.Count; i++) if (string.Equals(GetItemText(Source[i]), s, StringComparison.CurrentCultureIgnoreCase)) return i; return -1; }
        public int IndexFromPoint(int x, int y) { if (y < 2 || x < 0 || x > Width) return NoMatches; int i = scroll + ((y - 2) / ItemHeight); return i < Source.Count ? i : NoMatches; }
        public int IndexFromPoint(Point p) => IndexFromPoint(p.X, p.Y);
        public Rectangle GetItemRectangle(int i) => new(2, 2 + ((i - scroll) * ItemHeight), Width - 4 - (HasBar ? ScrollBarPainter.Width : 0), ItemHeight);
        internal override void SelectSilently(int i) { selected.Clear(); if (i >= 0) selected.Add(i); focusIndex = i; }
        internal override void ItemsChanged() { selected.RemoveWhere(i => i >= Source.Count); scroll = Math.Clamp(scroll, 0, MaxScroll); base.ItemsChanged(); }
        private void Reveal() { if (focusIndex >= 0) { if (focusIndex < scroll) scroll = focusIndex; else if (focusIndex >= scroll + Page) scroll = Math.Min(MaxScroll, focusIndex - Page + 1); } Invalidate(); }

        private int anchorIndex;
        private void Pick(int i, bool toggle, bool extend)
        {
            if (i < 0 || SelectionMode == SelectionMode.None) return;
            if (SelectionMode == SelectionMode.One) { SelectedIndex = i; return; }
            if (SelectionMode == SelectionMode.MultiSimple || toggle) { if (!selected.Remove(i)) selected.Add(i); anchorIndex = i; }
            else if (extend) { selected.Clear(); for (int k = Math.Min(anchorIndex, i); k <= Math.Max(anchorIndex, i); k++) selected.Add(k); }
            else { selected.Clear(); selected.Add(i); anchorIndex = i; }
            focusIndex = i;
            Reveal();
            OnSelectedIndexChanged(EventArgs.Empty);
        }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (HasBar && e.X >= Width - ScrollBarPainter.Width - 1) { scrollDrag = true; TopIndex = ScrollBarPainter.ValueAt(e.Y, Height, Source.Count, Page); return; }
            if (e.Button == MouseButtons.Left) Pick(IndexFromPoint(e.Location), (ModifierKeys & Keys.Control) != 0, (ModifierKeys & Keys.Shift) != 0);
            base.OnMouseDown(e);
        }
        protected override void OnMouseMove(MouseEventArgs e) { if (scrollDrag) { TopIndex = ScrollBarPainter.ValueAt(e.Y, Height, Source.Count, Page); return; } base.OnMouseMove(e); }
        protected override void OnMouseUp(MouseEventArgs e) { if (scrollDrag) { scrollDrag = false; return; } base.OnMouseUp(e); }
        protected override void OnMouseWheel(MouseEventArgs e) { if (HasBar) { TopIndex -= e.Delta / 40; if (e is HandledMouseEventArgs h) h.Handled = true; } else base.OnMouseWheel(e); }
        protected override bool IsInputKey(Keys k) => (k & Keys.KeyCode) is Keys.Up or Keys.Down;
        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.Handled || Source.Count == 0) return;
            int i = e.KeyCode switch { Keys.Up => focusIndex - 1, Keys.Down => focusIndex + 1, Keys.PageUp => focusIndex - Page, Keys.PageDown => focusIndex + Page, Keys.Home => 0, Keys.End => Source.Count - 1, _ => int.MinValue };
            if (i != int.MinValue) Pick(Math.Clamp(i, 0, Source.Count - 1), false, e.Shift);
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            for (int i = scroll; i < Math.Min(Source.Count, scroll + Page + 1); i++)
            {
                Rectangle r = GetItemRectangle(i);
                bool sel = selected.Contains(i);
                if (DrawMode != DrawMode.Normal && DrawItem != null)
                {
                    Drawing.Drawing2D.GraphicsState s = g.Save();
                    OnDrawItem(new DrawItemEventArgs(g, Font, r, i, sel ? DrawItemState.Selected | DrawItemState.Focus : DrawItemState.None, ForeColor, BackColor));
                    g.Restore(s);
                    continue;
                }
                PaintItem(g, i, r, sel);
            }
            if (HasBar) ScrollBarPainter.Draw(g, new Rectangle(Width - ScrollBarPainter.Width - 1, 1, ScrollBarPainter.Width, Height - 2), scroll, Source.Count, Page);
            if (BorderStyle != BorderStyle.None) g.DrawRectangle(new Pen(Focused ? Theme.BorderHot : Color.FromArgb(130, 135, 144)), 0, 0, Width - 1, Height - 1);
            base.OnPaint(e);
        }
        internal virtual void PaintItem(Graphics g, int i, Rectangle r, bool sel)
        {
            if (sel) g.FillRectangle(new SolidBrush(SystemColors.Highlight), r);
            TextRenderer.DrawText(g, GetItemText(Source[i]), Source[i] is IOwnFont { Font: { } own } ? own : Font, new Rectangle(r.X + 1, r.Y, r.Width - 1, r.Height), !Enabled ? Theme.Disabled : sel ? SystemColors.HighlightText : ForeColor, TextFormatFlags.VerticalCenter);
        }
        internal interface IOwnFont { Font Font { get; } }
    }

    public class CheckedListBox : ListBox
    {
        private readonly List<CheckState> states = [];
        internal override ListItemCollection CreateItems() => new StateTrackingCollection(this);
        private sealed class StateTrackingCollection(CheckedListBox owner) : ObjectCollection(owner)
        {
            internal override void Added(int i) => owner.states.Insert(i, CheckState.Unchecked);
            internal override void Removed(int i) => owner.states.RemoveAt(i);
            public override void Clear() { owner.states.Clear(); base.Clear(); }
        }
        public new CheckedCollectionProxy Items => new(this, base.Items);
        public readonly struct CheckedCollectionProxy(CheckedListBox owner, ListItemCollection items) : IEnumerable
        {
            public int Count => items.Count;
            public object this[int i] { get => items[i]; set => items[i] = value; }
            public int Add(object o) => items.Add(o);
            public int Add(object o, bool isChecked) => Add(o, isChecked ? CheckState.Checked : CheckState.Unchecked);
            public int Add(object o, CheckState s) { int i = items.Add(o); owner.SetItemCheckState(i, s); return i; }
            public void AddRange(object[] o) => items.AddRange(o);
            public void Clear() => items.Clear();
            public void Remove(object o) => items.Remove(o);
            public void RemoveAt(int i) => items.RemoveAt(i);
            public bool Contains(object o) => items.Contains(o);
            public int IndexOf(object o) => items.IndexOf(o);
            public IEnumerator GetEnumerator() => items.GetEnumerator();
        }
        public bool CheckOnClick { get; set; }
        public bool ThreeDCheckBoxes { get; set; }
        public event ItemCheckEventHandler ItemCheck;
        public bool GetItemChecked(int i) => states[i] != CheckState.Unchecked;
        public CheckState GetItemCheckState(int i) => states[i];
        public void SetItemChecked(int i, bool v) => SetItemCheckState(i, v ? CheckState.Checked : CheckState.Unchecked);
        public void SetItemCheckState(int i, CheckState s)
        {
            if (states[i] == s) return;
            var e = new ItemCheckEventArgs(i, s, states[i]);
            ItemCheck?.Invoke(this, e);
            if (i < states.Count) states[i] = e.NewValue;
            Invalidate();
        }
        public IList CheckedItems => Enumerable.Range(0, states.Count).Where(GetItemChecked).Select(i => base.Items[i]).ToList();
        public IReadOnlyList<int> CheckedIndices => [.. Enumerable.Range(0, states.Count).Where(GetItemChecked)];
        protected override void OnMouseDown(MouseEventArgs e)
        {
            int before = SelectedIndex, i = IndexFromPoint(e.Location);
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left && i >= 0 && (CheckOnClick || before == i || e.X < 18)) SetItemChecked(i, !GetItemChecked(i));
        }
        protected override void OnKeyDown(KeyEventArgs e) { base.OnKeyDown(e); if (e.KeyCode == Keys.Space && SelectedIndex >= 0) SetItemChecked(SelectedIndex, !GetItemChecked(SelectedIndex)); }
        internal override void PaintItem(Graphics g, int i, Rectangle r, bool sel)
        {
            int y = r.Y + ((r.Height - 12) / 2);
            g.FillRectangle(Brushes.White, r.X + 1, y, 12, 12);
            g.DrawRectangle(new Pen(Color.FromArgb(80, 80, 80)), r.X + 1, y, 11, 11);
            if (states[i] != CheckState.Unchecked)
            {
                g.SmoothingMode = Drawing.Drawing2D.SmoothingMode.AntiAlias;
                g.DrawLines(new Pen(Color.FromArgb(50, 50, 50), 1.6f), [new PointF(r.X + 3f, y + 6f), new PointF(r.X + 5.5f, y + 8.5f), new PointF(r.X + 10f, y + 3f)]);
                g.SmoothingMode = Drawing.Drawing2D.SmoothingMode.None;
            }
            base.PaintItem(g, i, new Rectangle(r.X + 16, r.Y, r.Width - 16, r.Height), sel);
        }
    }

    public class ComboBox : ListControl
    {
        private int selected = -1;
        private PopupHost popup;
        private readonly TextBox edit = new() { Borderless = true };
        private ComboBoxStyle style = ComboBoxStyle.DropDown;
        private bool hot, syncing;
        public ComboBox()
        {
            Items = new ObjectCollection(this);
            Controls.Add(edit);
            edit.TextChanged += (_, _) => { if (!syncing) { UserEdited(); } OnTextChanged(EventArgs.Empty); };
            edit.KeyDown += (_, e) => OnKeyDown(e);
            edit.KeyPress += (_, e) => OnKeyPress(e);
            edit.KeyUp += (_, e) => OnKeyUp(e);
            edit.Enter += (_, e) => { OnEnter(e); OnGotFocus(e); };
            edit.LostFocus += (_, e) => { OnLostFocus(e); OnLeave(e); };
            edit.Validating += (_, e) => OnValidating(e);
            edit.Validated += (_, e) => OnValidated(e);
        }
        public class ObjectCollection(ComboBox owner) : ListItemCollection(owner);
        protected override Size DefaultSize => new(121, 21);
        internal override bool Selectable => style == ComboBoxStyle.DropDownList;
        protected override Color OwnBackColor => style == ComboBoxStyle.DropDownList ? Color.FromArgb(225, 225, 225) : SystemColors.Window;
        public ListItemCollection Items { get; }
        internal override IList Source => Bound ?? (IList)Items;
        public ComboBoxStyle DropDownStyle { get => style; set { style = value; edit.Visible = value != ComboBoxStyle.DropDownList; PerformLayout(); Invalidate(); } }
        public FlatStyle FlatStyle { get; set; }
        public DrawMode DrawMode { get; set; }
        public int ItemHeight { get; set; } = 13;
        public int DropDownWidth { get; set; }
        public int DropDownHeight { get; set; } = 106;
        public int MaxDropDownItems { get; set; } = 8;
        public int MaxLength { get => edit.MaxLength; set => edit.MaxLength = value; }
        public bool IntegralHeight { get; set; } = true;
        public bool Sorted { get; set; }
        public AutoCompleteMode AutoCompleteMode { get; set; }
        public AutoCompleteSource AutoCompleteSource { get; set; }
        public AutoCompleteStringCollection AutoCompleteCustomSource { get; set; } = [];
        public event EventHandler SelectedIndexChanged, SelectionChangeCommitted, DropDown, DropDownClosed, TextUpdate, DropDownStyleChanged;
        public event DrawItemEventHandler DrawItem;
        public event EventHandler SelectedItemChanged;
        protected virtual void OnSelectedIndexChanged(EventArgs e) { SelectedIndexChanged?.Invoke(this, e); SelectedItemChanged?.Invoke(this, e); OnSelectedValueChanged(e); }
        protected virtual void OnSelectionChangeCommitted(EventArgs e) => SelectionChangeCommitted?.Invoke(this, e);
        public override int SelectedIndex
        {
            get => selected;
            set
            {
                if (value >= Source.Count) throw new ArgumentOutOfRangeException(nameof(SelectedIndex));
                if (value < 0) value = -1;
                if (selected == value) return;
                selected = value;
                if (style == ComboBoxStyle.DropDownList) { base.Text = value >= 0 ? GetItemText(Source[value]) : ""; }
                else { syncing = true; edit.Text = value >= 0 ? GetItemText(Source[value]) : ""; syncing = false; }
                Invalidate();
                OnSelectedIndexChanged(EventArgs.Empty);
            }
        }
        public object SelectedItem { get => selected >= 0 && selected < Source.Count ? Source[selected] : null; set { int i = value == null ? -1 : Source.IndexOf(value); if (i >= 0 || value == null) SelectedIndex = i; } }
        public override string Text
        {
            get => edit == null ? "" : style == ComboBoxStyle.DropDownList ? (SelectedItem != null ? GetItemText(SelectedItem) : "") : edit.Text;
            set
            {
                if (edit == null) return;
                value ??= "";
                if (style == ComboBoxStyle.DropDownList) { int i = FindStringExact(value); if (i >= 0) SelectedIndex = i; return; }
                int n = FindStringExact(value);
                syncing = true;
                if (n >= 0 && n != selected) SelectedIndex = n; else if (n < 0) selected = -1;
                edit.Text = value;
                syncing = false;
            }
        }
        public string SelectedText { get => edit.SelectedText; set => edit.SelectedText = value; }
        public int SelectionStart { get => edit.SelectionStart; set => edit.SelectionStart = value; }
        public int SelectionLength { get => edit.SelectionLength; set => edit.SelectionLength = value; }
        public void Select(int s, int l) => edit.Select(s, l);
        public void SelectAll() => edit.SelectAll();
        public int FindString(string s) { for (int i = 0; i < Source.Count; i++) if (GetItemText(Source[i]).StartsWith(s, StringComparison.CurrentCultureIgnoreCase)) return i; return -1; }
        public int FindStringExact(string s) { for (int i = 0; i < Source.Count; i++) if (string.Equals(GetItemText(Source[i]), s, StringComparison.CurrentCulture)) return i; return -1; }
        public void BeginUpdate() { }
        public void EndUpdate() => Invalidate();
        public new bool Focused => base.Focused || edit.Focused;
        public new bool Focus() => style == ComboBoxStyle.DropDownList ? base.Focus() : edit.Focus();
        protected override void OnLayout(LayoutEventArgs e) => edit?.LayoutBounds(new Rectangle(1, 1, Math.Max(0, Width - 19), Math.Max(0, Height - 2)));
        public override Size GetPreferredSize(Size p) => new(Width, PreferredHeight);
        public int PreferredHeight => TextRenderer.LineHeight(Font) + 8;
        internal override void SelectSilently(int i) => selected = i;
        internal override void ItemsChanged() { if (selected >= Source.Count) selected = -1; base.ItemsChanged(); }

        private void UserEdited()
        {
            string t = edit.Text;
            selected = FindStringExact(t);
            TextUpdate?.Invoke(this, EventArgs.Empty);
            if (AutoCompleteMode is AutoCompleteMode.Append or AutoCompleteMode.SuggestAppend && t.Length > last.Length && t.StartsWith(last) && edit.SelectionStart == t.Length)
            {
                IEnumerable<string> pool = AutoCompleteSource == AutoCompleteSource.CustomSource ? AutoCompleteCustomSource : Source.Cast<object>().Select(GetItemText);
                string match = pool.FirstOrDefault(x => x.Length > t.Length && x.StartsWith(t, StringComparison.CurrentCultureIgnoreCase));
                if (match != null) { syncing = true; edit.Text = t + match[t.Length..]; edit.Select(match.Length, t.Length - match.Length); syncing = false; }
            }
            last = t;
        }
        private string last = "";

        public bool DroppedDown { get => popup != null; set { if (value == DroppedDown) return; if (value) Open(); else CloseList(); } }
        private DropList list;
        private void Open()
        {
            if (FindHost() == null) return;
            DropDown?.Invoke(this, EventArgs.Empty);
            if (Source.Count == 0) return;
            int count = Math.Min(Math.Max(MaxDropDownItems, 12), Source.Count);
            int w = Math.Max(DropDownWidth, Width);
            foreach (object o in Source) w = Math.Max(w, Math.Min(500, TextRenderer.LineWidth(GetItemText(o), Font) + 12 + (Source.Count > count ? ScrollBarPainter.Width : 0)));
            list = new DropList(this) { Size = new Size(w, (count * (TextRenderer.LineHeight(Font) + 2)) + 4), Font = Font };
            popup = new PopupHost(list, this, new Point(0, Height));
            ToolStripDropDown.RegisterPopup(popup.Host, () => CloseList());
            Invalidate();
        }
        private void CloseList() { if (popup == null) return; PopupHost p = popup; popup = null; list = null; ToolStripDropDown.UnregisterPopup(p.Host); p.Close(); DropDownClosed?.Invoke(this, EventArgs.Empty); Invalidate(); }
        private void Commit(int i) { CloseList(); bool changed = i != selected; SelectedIndex = i; if (style != ComboBoxStyle.DropDownList) edit.SelectAll(); OnSelectionChangeCommitted(EventArgs.Empty); }

        private sealed class DropList : ListBox
        {
            private readonly ComboBox owner;
            public DropList(ComboBox o) { owner = o; DrawMode = DrawMode.OwnerDrawFixed; ItemHeight = TextRenderer.LineHeight(o.Font) + 2; BorderStyle = BorderStyle.FixedSingle; hotIndex = o.selected; if (o.selected >= 0) TopIndex = 0; Loaded(); }
            private int hotIndex;
            private void Loaded() { foreach (object o in owner.Source) Items.Items.Add(o); }
            protected override void OnCreateControl() { base.OnCreateControl(); if (hotIndex >= 0) TopIndex = Math.Max(0, hotIndex - 4); }
            protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); int i = IndexFromPoint(e.Location); if (i >= 0 && i != hotIndex) { hotIndex = i; Invalidate(); } }
            protected override void OnMouseDown(MouseEventArgs e) { if (HasBar && e.X >= Width - ScrollBarPainter.Width - 1) base.OnMouseDown(e); }
            protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); int i = IndexFromPoint(e.Location); if (i >= 0 && !(HasBar && e.X >= Width - ScrollBarPainter.Width - 1)) Application.Post(() => owner.Commit(i)); }
            internal void MoveHot(int d) { hotIndex = Math.Clamp(hotIndex + d, 0, Items.Count - 1); if (hotIndex < TopIndex) TopIndex = hotIndex; while (GetItemRectangle(hotIndex).Bottom > Height) TopIndex++; Invalidate(); }
            internal int Hot => hotIndex;
            internal override void PaintItem(Graphics g, int i, Rectangle r, bool sel)
            {
                if (owner.DrawMode != DrawMode.Normal && owner.DrawItem != null) { owner.DrawItem(owner, new DrawItemEventArgs(g, Font, r, i, i == hotIndex ? DrawItemState.Selected : 0)); return; }
                if (i == hotIndex) g.FillRectangle(new SolidBrush(SystemColors.Highlight), r);
                TextRenderer.DrawText(g, owner.GetItemText(Items[i]), Font, new Rectangle(r.X + 3, r.Y, r.Width - 3, r.Height), i == hotIndex ? SystemColors.HighlightText : SystemColors.WindowText, TextFormatFlags.VerticalCenter);
            }
        }

        protected override void OnMouseEnter(EventArgs e) { hot = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hot = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); if (e.Button == MouseButtons.Left) { if (style != ComboBoxStyle.DropDownList) edit.Focus(); if (justClosed != FindHost()?.GetHashCode()) DroppedDown = !DroppedDown; } }
        private int? justClosed;
        protected override void OnMouseWheel(MouseEventArgs e) => base.OnMouseWheel(e);
        protected override bool IsInputKey(Keys k) => (k & Keys.KeyCode) is Keys.Up or Keys.Down || (popup != null && (k & Keys.KeyCode) is Keys.Enter or Keys.Escape);
        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.Handled) return;
            switch (e.KeyCode)
            {
                case Keys.F4 or Keys.Space when style == ComboBoxStyle.DropDownList: DroppedDown = !DroppedDown; e.SuppressKeyPress = true; break;
                case Keys.Up or Keys.Down when e.Alt: DroppedDown = !DroppedDown; break;
                case Keys.Up or Keys.Down when list != null: list.MoveHot(e.KeyCode == Keys.Up ? -1 : 1); e.SuppressKeyPress = true; break;
                case Keys.Up or Keys.Down when Source.Count > 0:
                    int i = Math.Clamp(selected + (e.KeyCode == Keys.Up ? -1 : 1), 0, Source.Count - 1);
                    if (i != selected) { SelectedIndex = i; OnSelectionChangeCommitted(EventArgs.Empty); }
                    e.SuppressKeyPress = true;
                    break;
                case Keys.Enter when list != null: Commit(list.Hot); break;
                case Keys.Escape when list != null: CloseList(); break;
            }
        }
        protected override void OnKeyPress(KeyPressEventArgs e)
        {
            base.OnKeyPress(e);
            if (e.Handled || style != ComboBoxStyle.DropDownList || Source.Count == 0) return;
            for (int k = 1; k <= Source.Count; k++) { int i = (selected + k) % Source.Count; if (GetItemText(Source[i]).StartsWith(e.KeyChar.ToString(), StringComparison.CurrentCultureIgnoreCase)) { SelectedIndex = i; OnSelectionChangeCommitted(EventArgs.Empty); break; } }
        }
        protected override void OnPaintBackground(PaintEventArgs e) { }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            bool dl = style == ComboBoxStyle.DropDownList;
            g.FillRectangle(new SolidBrush(!Enabled ? Color.FromArgb(230, 230, 230) : dl ? (hot ? Theme.ButtonHot : Theme.Button) : SystemColors.Window), 0, 0, Width, Height);
            g.DrawRectangle(new Pen(Focused || hot ? Theme.BorderHot : Theme.Border), 0, 0, Width - 1, Height - 1);
            if (dl && DrawMode != DrawMode.Normal && DrawItem != null && selected >= 0) DrawItem(this, new DrawItemEventArgs(g, Font, new Rectangle(3, 3, Width - 22, Height - 6), selected, 0));
            else if (dl) TextRenderer.DrawText(g, Text, Font, new Rectangle(4, 0, Width - 22, Height), Enabled ? ForeColor : Theme.Disabled, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            g.SmoothingMode = Drawing.Drawing2D.SmoothingMode.AntiAlias;
            float x = Width - 10, y = Height / 2f;
            g.DrawLines(new Pen(Enabled ? Color.FromArgb(70, 70, 70) : Color.LightGray, 1.2f), [new PointF(x - 3.5f, y - 2f), new PointF(x, y + 1.5f), new PointF(x + 3.5f, y - 2f)]);
        }
    }
}
