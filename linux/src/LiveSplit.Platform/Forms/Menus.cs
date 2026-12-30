using System.Collections;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Linq;

namespace System.Windows.Forms
{
    public class ToolStripItemCollection(ToolStripDropDown owner, ToolStripItem ownerItem) : IList, IEnumerable<ToolStripItem>
    {
        private readonly List<ToolStripItem> items = [];
        public int Count => items.Count;
        public ToolStripItem this[int i] => items[i];
        public ToolStripItem this[string key] => items.Find(i => i.Name == key);
        private void Own(ToolStripItem i) { i.Collection?.Remove(i); i.Collection = this; i.Owner = owner; i.OwnerItem = ownerItem; if (i is ToolStripControlHost h && owner != null) owner.Controls.Add(h.Control); }
        public int Add(ToolStripItem i) { if (i == null) return -1; Own(i); items.Add(i); owner?.LayoutItems(); return items.Count - 1; }
        public ToolStripItem Add(string text) { var i = new ToolStripMenuItem(text); Add(i); return i; }
        public ToolStripItem Add(string text, Image image, EventHandler click) { var i = new ToolStripMenuItem(text, image, click); Add(i); return i; }
        public void AddRange(ToolStripItem[] all) { foreach (ToolStripItem i in all) Add(i); }
        public void Insert(int index, ToolStripItem i) { Own(i); items.Insert(Math.Min(index, items.Count), i); owner?.LayoutItems(); }
        public void Remove(ToolStripItem i) { if (items.Remove(i)) i.Collection = null; owner?.LayoutItems(); }
        public void RemoveAt(int i) => Remove(items[i]);
        public void RemoveByKey(string key) => Remove(this[key]);
        public void Clear() { foreach (ToolStripItem i in items) i.Collection = null; items.Clear(); owner?.LayoutItems(); }
        public bool Contains(ToolStripItem i) => items.Contains(i);
        public int IndexOf(ToolStripItem i) => items.IndexOf(i);
        public int IndexOfKey(string key) => items.FindIndex(i => i.Name == key);
        public ToolStripItem[] Find(string key, bool all) => [.. items.Concat(all ? items.OfType<ToolStripDropDownItem>().SelectMany(d => d.DropDownItems.Find("", true)) : []).Where(i => i.Name == key || key == "")];
        public IEnumerator<ToolStripItem> GetEnumerator() => items.ToList().GetEnumerator();
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
        bool IList.IsFixedSize => false; bool IList.IsReadOnly => false; bool ICollection.IsSynchronized => false; object ICollection.SyncRoot => this;
        object IList.this[int i] { get => items[i]; set => throw new NotSupportedException(); }
        int IList.Add(object o) => Add((ToolStripItem)o);
        bool IList.Contains(object o) => items.Contains(o as ToolStripItem);
        int IList.IndexOf(object o) => items.IndexOf(o as ToolStripItem);
        void IList.Insert(int i, object o) => Insert(i, (ToolStripItem)o);
        void IList.Remove(object o) => Remove(o as ToolStripItem);
        void ICollection.CopyTo(Array a, int i) => ((ICollection)items).CopyTo(a, i);
    }

    public abstract class ToolStripItem : Component
    {
        internal ToolStripItemCollection Collection;
        internal Rectangle Bounds0;
        protected ToolStripItem() { }
        protected ToolStripItem(string text, Image image, EventHandler click) { Text = text; Image = image; if (click != null) Click += click; }
        public ToolStripDropDown Owner { get; internal set; }
        public ToolStripItem OwnerItem { get; internal set; }
        public string Name { get; set; } = "";
        public virtual string Text { get; set { field = value ?? ""; TextChanged?.Invoke(this, EventArgs.Empty); Owner?.LayoutItems(); } } = "";
        public virtual bool Enabled { get; set { field = value; Owner?.Invalidate(); } } = true;
        public bool Visible { get; set { field = value; Owner?.LayoutItems(); } } = true;
        public bool Available { get => Visible; set => Visible = value; }
        public Image Image { get; set; }
        public object Tag { get; set; }
        public Font Font { get; set; }
        public Color ForeColor { get; set; }
        public Color BackColor { get; set; }
        public Size Size { get; set; }
        public int Width { get => Size.Width; set => Size = new Size(value, Size.Height); }
        public int Height { get => Size.Height; set => Size = new Size(Size.Width, value); }
        public bool AutoSize { get; set; } = true;
        public Padding Margin { get; set; }
        public Padding Padding { get; set; }
        public string ToolTipText { get; set; }
        public ToolStripItemDisplayStyle DisplayStyle { get; set; }
        public ContentAlignment TextAlign { get; set; }
        public event EventHandler Click, MouseHover, MouseLeave, MouseEnter, TextChanged;
        protected virtual void OnClick(EventArgs e) => Click?.Invoke(this, e);
        internal void RaiseClick() => OnClick(EventArgs.Empty);
        internal void RaiseHover() => MouseHover?.Invoke(this, EventArgs.Empty);
        internal void RaiseEnter() => MouseEnter?.Invoke(this, EventArgs.Empty);
        internal void RaiseLeave() => MouseLeave?.Invoke(this, EventArgs.Empty);
        public void PerformClick() { if (Enabled) OnClick(EventArgs.Empty); }
        public void Invalidate() => Owner?.Invalidate();
    }

    public class ToolStripSeparator : ToolStripItem;
    public class ToolStripLabel : ToolStripItem { public ToolStripLabel() { } public ToolStripLabel(string text) => Text = text; }
    public class ToolStripControlHost(Control c) : ToolStripItem { public Control Control { get; } = c; }

    public abstract class ToolStripDropDownItem : ToolStripItem
    {
        private ToolStripDropDownMenu dropDown;
        protected ToolStripDropDownItem() { }
        protected ToolStripDropDownItem(string t, Image i, EventHandler c) : base(t, i, c) { }
        internal bool HasDropDown => dropDown is { Items.Count: > 0 };
        public bool HasDropDownItems => HasDropDown;
        public ToolStripDropDown DropDown { get => dropDown ??= new ToolStripDropDownMenu(this); set => dropDown = (ToolStripDropDownMenu)value; }
        public ToolStripItemCollection DropDownItems => DropDown.Items;
        public event EventHandler DropDownOpening, DropDownOpened, DropDownClosed;
        internal void RaiseOpening() => DropDownOpening?.Invoke(this, EventArgs.Empty);
        internal void RaiseOpened() => DropDownOpened?.Invoke(this, EventArgs.Empty);
        internal void RaiseClosed() => DropDownClosed?.Invoke(this, EventArgs.Empty);
    }

    public class ToolStripMenuItem : ToolStripDropDownItem
    {
        public ToolStripMenuItem() { }
        public ToolStripMenuItem(string text) : base(text, null, null) { }
        public ToolStripMenuItem(string text, Image image) : base(text, image, null) { }
        public ToolStripMenuItem(string text, Image image, EventHandler click) : base(text, image, click) { }
        public ToolStripMenuItem(string text, Image image, params ToolStripItem[] items) : base(text, image, null) => DropDownItems.AddRange(items);
        public bool Checked { get => CheckState != CheckState.Unchecked; set => CheckState = value ? CheckState.Checked : CheckState.Unchecked; }
        public CheckState CheckState { get; set { if (field == value) return; field = value; CheckedChanged?.Invoke(this, EventArgs.Empty); Owner?.Invalidate(); } }
        public bool CheckOnClick { get; set; }
        public Keys ShortcutKeys { get; set; }
        public string ShortcutKeyDisplayString { get; set; }
        public bool ShowShortcutKeys { get; set; } = true;
        public event EventHandler CheckedChanged;
        protected override void OnClick(EventArgs e) { if (CheckOnClick) Checked = !Checked; base.OnClick(e); }
    }

    public class ToolStrip : Control { public ToolStripItemCollection Items { get; private protected init; } }
    public class MenuStrip : ToolStrip { public MenuStrip() => Items = new ToolStripItemCollection(null, null); }

    public class ToolStripDropDown : ToolStrip
    {
        private PopupHost popup;
        private int hot = -1;
        private long hotSince;
        private ToolStripDropDownItem openChild;
        private Timer hoverTimer;
        private readonly ToolStripItem ownerItem;
        private static readonly List<ToolStripDropDown> open = [];
        private static readonly List<(WindowHost host, Action close)> others = [];
        private const int Gutter = 26, RowHeight = 22, SeparatorHeight = 7;

        public ToolStripDropDown() : this(null) { }
        internal ToolStripDropDown(ToolStripItem owner) { ownerItem = owner; Items = new ToolStripItemCollection(this, owner); base.Font = SystemFonts.MenuFont; }
        public bool AutoClose { get; set; } = true;
        public bool ShowImageMargin { get; set; } = true;
        public bool ShowCheckMargin { get; set; }
        public bool DropShadowEnabled { get; set; }
        public Control SourceControl { get; private set; }
        public ToolStripItem OwnerItem => ownerItem;
        protected override Color OwnBackColor => Theme.Menu;
        public new bool Visible => popup != null;
        public new bool Focused => popup?.Host.Active ?? false;
        public new event EventHandler Opened;
        public event CancelEventHandler Opening, Closing;
        public event ToolStripDropDownClosedEventHandler Closed;
        public event ToolStripItemClickedEventHandler ItemClicked;
        public override bool AutoSize { get; set; } = true;
        public new Size ImageScalingSize { get; set; }

        private IEnumerable<ToolStripItem> VisibleItems => Items.Where(i => i.Visible);
        internal void LayoutItems()
        {
            if (Items == null) return;
            if (!AutoSize || VisibleItems.All(i => i is ToolStripControlHost) && Items.Count > 0)
            {
                foreach (ToolStripControlHost h in VisibleItems.OfType<ToolStripControlHost>()) { h.Control.Location = Point.Empty; if (AutoSize) Size = h.Control.Size; }
                popup?.Resize();
                return;
            }
            int w = 60, y = 3;
            foreach (ToolStripItem i in VisibleItems)
            {
                if (i is ToolStripSeparator) continue;
                string keys = i is ToolStripMenuItem { ShowShortcutKeys: true } m ? m.ShortcutKeyDisplayString : null;
                w = Math.Max(w, TextRenderer.LineWidth(TextRenderer.StripMnemonic(i.Text), Font) + Gutter + 34 + (keys == null ? 0 : TextRenderer.LineWidth(keys, Font) + 16));
            }
            foreach (ToolStripItem i in VisibleItems) { int h = i is ToolStripSeparator ? SeparatorHeight : RowHeight; i.Bounds0 = new Rectangle(2, y, w - 4, h); y += h; }
            var size = new Size(w, y + 3);
            if (size != Size) { Size = size; popup?.Resize(); }
            Invalidate();
        }

        public void Show(Control control, Point at) => ShowCore(control, at);
        public void Show(Control control, int x, int y) => ShowCore(control, new Point(x, y));
        public void Show(Point screen) { Control c = Form.ActiveForm ?? Application.OpenForms.Cast<Form>().First(); ShowCore(c, c.PointToClient(screen)); }
        public new void Show() { Control c = Form.ActiveForm ?? Application.OpenForms.Cast<Form>().First(); ShowCore(c, c.PointToClient(Cursor.Position)); }

        private void ShowCore(Control control, Point at)
        {
            if (ownerItem == null && AutoClose) CloseAll(ToolStripDropDownCloseReason.AppClicked);
            Close();
            SourceControl = control;
            var e = new CancelEventArgs();
            Opening?.Invoke(this, e);
            if (e.Cancel || control.FindHost() == null) return;
            LayoutItems();
            hot = -1;
            popup = new PopupHost(this, control, at);
            open.Add(this);
            hoverTimer = new Timer { Interval = 40 };
            hoverTimer.Tick += (_, _) => HoverTick();
            hoverTimer.Start();
            Opened?.Invoke(this, EventArgs.Empty);
        }

        public new void Close() => Close(ToolStripDropDownCloseReason.CloseCalled);
        public void Close(ToolStripDropDownCloseReason reason)
        {
            if (popup == null) return;
            CloseChild();
            PopupHost p = popup;
            popup = null;
            open.Remove(this);
            hoverTimer?.Dispose();
            if (hot >= 0) VisibleItems.ElementAtOrDefault(hot)?.RaiseLeave();
            p.Close();
            Closed?.Invoke(this, new ToolStripDropDownClosedEventArgs(reason));
            (ownerItem as ToolStripDropDownItem)?.RaiseClosed();
        }
        private void CloseChild() { openChild?.DropDown.Close(ToolStripDropDownCloseReason.CloseCalled); openChild = null; }

        internal static void CloseAll(ToolStripDropDownCloseReason reason)
        {
            foreach (ToolStripDropDown d in open.ToArray()) if (d.AutoClose) d.Close(reason);
            foreach ((_, Action close) in others.ToArray()) close();
        }
        internal static void RegisterPopup(WindowHost h, Action close) => others.Add((h, close));
        internal static void UnregisterPopup(WindowHost h) => others.RemoveAll(o => o.host == h);
        /// <summary>A click landed in <paramref name="host"/>; close every popup that is not part of it.</summary>
        internal static void OutsideClick(WindowHost host)
        {
            foreach (ToolStripDropDown d in open.ToArray()) if (d.AutoClose && !IsAncestor(d.popup?.Host, host) && !IsAncestor(host, d.popup?.Host, true)) d.Close(ToolStripDropDownCloseReason.AppClicked);
            foreach ((WindowHost h, Action close) in others.ToArray()) if (h != host) close();
        }
        private static bool IsAncestor(WindowHost a, WindowHost b, bool popupsOnly = false)
        {
            if (a == null || (popupsOnly && !a.IsPopup)) return false;
            for (; b != null; b = b.Owner) if (a == b) return true;
            return false;
        }

        internal static bool HandleKey(Keys key)
        {
            ToolStripDropDown d = open.LastOrDefault(x => x.AutoClose);
            return d != null && d.MenuKey(key & Keys.KeyCode);
        }

        private bool MenuKey(Keys k)
        {
            List<ToolStripItem> items = [.. VisibleItems];
            switch (k)
            {
                case Keys.Up or Keys.Down:
                    for (int n = 0, i = hot; n < items.Count; n++)
                    {
                        i = (i + (k == Keys.Up ? -1 : 1) + items.Count + (i < 0 && k == Keys.Up ? 1 : 0)) % items.Count;
                        if (items[i] is not ToolStripSeparator) { SetHot(i, false); break; }
                    }
                    return true;
                case Keys.Right: if (hot >= 0 && items[hot] is ToolStripDropDownItem { HasDropDown: true, Enabled: true } sub) { OpenChild(sub); sub.DropDown.MenuKey(Keys.Down); } return true;
                case Keys.Left: if (ownerItem != null) Close(); return true;
                case Keys.Escape: Close(ToolStripDropDownCloseReason.Keyboard); return true;
                case Keys.Enter or Keys.Space: if (hot >= 0) Activate(items[hot]); return true;
                default: return true;
            }
        }

        private void SetHot(int i, bool mouse)
        {
            if (i == hot) return;
            List<ToolStripItem> items = [.. VisibleItems];
            if (hot >= 0 && hot < items.Count) items[hot].RaiseLeave();
            hot = i;
            hotSince = Environment.TickCount64;
            hoverRaised = false;
            if (i >= 0) items[i].RaiseEnter();
            Invalidate();
        }
        private bool hoverRaised;

        private void HoverTick()
        {
            if (popup == null || Environment.TickCount64 - hotSince < 180) return;
            ToolStripItem item = hot >= 0 ? VisibleItems.ElementAtOrDefault(hot) : null;
            if (item == null) return;
            if (!hoverRaised) { hoverRaised = true; item.RaiseHover(); }
            if (item is ToolStripDropDownItem { HasDropDown: true, Enabled: true } d) { if (openChild != d) OpenChild(d); }
            else CloseChild();
        }

        private void OpenChild(ToolStripDropDownItem d)
        {
            if (openChild == d && d.DropDown.Visible) return;
            CloseChild();
            openChild = d;
            d.RaiseOpening();
            d.DropDown.ShowCore(this, new Point(Width - 3, d.Bounds0.Y - 3));
            d.RaiseOpened();
        }

        private void Activate(ToolStripItem item)
        {
            if (!item.Enabled || item is ToolStripSeparator) return;
            if (item is ToolStripDropDownItem { HasDropDown: true } d) { OpenChild(d); return; }
            // Let the window of the menu disappear before the handler opens a dialog or blocks.
            CloseAll(ToolStripDropDownCloseReason.ItemClicked);
            Application.Post(() => { item.RaiseClick(); ItemClicked?.Invoke(this, new ToolStripItemClickedEventArgs(item)); });
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int n = 0, at = -1;
            foreach (ToolStripItem i in VisibleItems) { if (i.Bounds0.Contains(e.Location) && i is not ToolStripSeparator) at = n; n++; }
            if (at >= 0 || openChild == null) SetHot(at, true);
        }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); if (openChild == null) SetHot(-1, true); }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            ToolStripItem item = VisibleItems.FirstOrDefault(i => i.Bounds0.Contains(e.Location));
            if (item != null) Activate(item);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            int n = 0;
            foreach (ToolStripItem i in VisibleItems)
            {
                Rectangle r = i.Bounds0;
                bool isHot = n++ == hot || i == openChild;
                if (i is ToolStripControlHost) continue;
                if (i is ToolStripSeparator) { g.DrawLine(new Pen(Color.FromArgb(215, 215, 215)), Gutter + 2, r.Y + 3, r.Right, r.Y + 3); continue; }
                if (isHot) g.FillRectangle(new SolidBrush(i.Enabled ? Theme.MenuHot : Color.FromArgb(230, 230, 230)), r);
                Color c = !i.Enabled ? Color.FromArgb(160, 160, 160) : i.ForeColor.IsEmpty ? Color.FromArgb(20, 20, 20) : i.ForeColor;
                TextRenderer.DrawText(g, TextRenderer.StripMnemonic(i.Text), i.Font ?? Font, new Rectangle(r.X + Gutter + 2, r.Y, r.Width - Gutter, r.Height), c, TextFormatFlags.VerticalCenter);
                if (i is ToolStripMenuItem m)
                {
                    g.SmoothingMode = Drawing.Drawing2D.SmoothingMode.AntiAlias;
                    float y = r.Y + (r.Height / 2f);
                    if (m.Checked) g.DrawLines(new Pen(c, 1.6f), [new PointF(r.X + 8, y), new PointF(r.X + 11.5f, y + 3.5f), new PointF(r.X + 17.5f, y - 3.5f)]);
                    else if (m.Image != null) DrawImage(g, m.Image, new Rectangle(r.X + 4, r.Y + 3, 16, 16), ImageLayout.Zoom);
                    if (m.HasDropDown) g.DrawLines(new Pen(c, 1.2f), [new PointF(r.Right - 11, y - 3.5f), new PointF(r.Right - 7.5f, y), new PointF(r.Right - 11, y + 3.5f)]);
                    g.SmoothingMode = Drawing.Drawing2D.SmoothingMode.None;
                    if (m.ShortcutKeyDisplayString != null) TextRenderer.DrawText(g, m.ShortcutKeyDisplayString, Font, new Rectangle(r.X, r.Y, r.Width - 16, r.Height), c, TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
                }
            }
            g.DrawRectangle(new Pen(Color.FromArgb(204, 204, 204)), 0, 0, Width - 1, Height - 1);
            base.OnPaint(e);
        }

        protected override void Dispose(bool disposing) { if (disposing) Close(); base.Dispose(disposing); }
    }

    public class ToolStripDropDownMenu : ToolStripDropDown { public ToolStripDropDownMenu() { } internal ToolStripDropDownMenu(ToolStripItem owner) : base(owner) { } }
    public class ContextMenuStrip : ToolStripDropDownMenu { public ContextMenuStrip() { } public ContextMenuStrip(IContainer c) => c.Add(this); }
}
