using SkiaSharp;
using System.Collections;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Linq;
using System.Windows.Forms.Layout;

namespace System.Windows.Forms
{
    [DesignerCategory("Code")]
    public class Control : Component, IWin32Window, ISynchronizeInvoke
    {
        private static long nextHandle = 0x10000;
        private Rectangle bounds;
        private Control parent;
        private Font font;
        private Color backColor, foreColor;
        private bool visible = true, enabled = true, autoSize;
        private string text = "";
        private AnchorStyles anchor = AnchorStyles.Top | AnchorStyles.Left;
        private DockStyle dock;
        private int suspendCount;
        private bool layoutPending, inLayout;
        private Cursor cursor;
        private Image backgroundImage;
        private ContextMenuStrip contextMenuStrip;
        internal Rectangle AnchorBase;       // bounds the anchors were captured with
        internal Size AnchorParent;          // display size of the parent at that time
        internal bool Realized;                 // OnCreateControl has run for the current window
        private bool handleCreated;
        internal WindowHost Host;            // only set on root controls

        public Control()
        {
            Controls = CreateControlsInstance();
            bounds.Size = LastDesign = DefaultSize;
            Margin = DefaultMargin;
            padding = DefaultPadding;
            DataBindings = new ControlBindingsCollection(this);
            Handle = (IntPtr)Threading.Interlocked.Increment(ref nextHandle);
        }

        protected virtual ControlCollection CreateControlsInstance() => new(this);
        protected virtual Size DefaultSize => Size.Empty;
        protected virtual Padding DefaultMargin => new(3);
        protected virtual Padding DefaultPadding => Padding.Empty;
        protected virtual CreateParams CreateParams => new();

        #region Tree
        public ControlCollection Controls { get; }
        public ControlBindingsCollection DataBindings { get; }
        public BindingContext BindingContext { get; set; } = new();
        public Control Parent
        {
            get => parent;
            set { if (value == null) parent?.Controls.Remove(this); else if (value != parent) value.Controls.Add(this); }
        }
        public bool HasChildren => Controls.Count > 0;
        public Control TopLevelControl => FindForm();
        public string Name { get; set; } = "";
        public string AccessibleName { get; set; }
        public string AccessibleDescription { get; set; }
        public object Tag { get; set; }
        public int TabIndex { get; set; }
        public bool TabStop { get; set; } = true;
        public bool CausesValidation { get; set; } = true;
        public bool AllowDrop { get; set; }
        public bool UseWaitCursor { get; set; }
        public ImeMode ImeMode { get; set; }
        public RightToLeft RightToLeft { get; set; } = RightToLeft.No;
        public Form FindForm()
        {
            Control c = this;
            while (c != null && c is not Form) c = c.parent;
            return (Form)c;
        }
        internal Control Root { get { Control c = this; while (c.parent != null) c = c.parent; return c; } }
        internal WindowHost FindHost() => Root.Host;
        public bool Contains(Control c) { while ((c = c?.parent) != null) if (c == this) return true; return false; }
        public Control GetChildAtPoint(Point p) => Controls.Cast<Control>().FirstOrDefault(c => c.Visible && c.Bounds.Contains(p));
        public void BringToFront() { if (parent != null) { parent.Controls.Move(this, 0); parent.Invalidate(); } else if (this is Form f) f.Activate(); }
        public void SendToBack() { if (parent != null) { parent.Controls.Move(this, parent.Controls.Count - 1); parent.Invalidate(); } }
        public IEnumerable<Control> DescendantsAndSelf() { yield return this; foreach (Control c in Controls) foreach (Control d in c.DescendantsAndSelf()) yield return d; }

        public class ControlCollection(Control owner) : IList, IEnumerable<Control>
        {
            protected readonly List<Control> Items = [];
            public Control Owner => owner;
            public int Count => Items.Count;
            public virtual Control this[int i] => Items[i];
            public virtual Control this[string key] => Items.Find(c => string.Equals(c.Name, key, StringComparison.OrdinalIgnoreCase));
            public virtual void Add(Control c)
            {
                if (c == null || c.parent == owner) return;
                c.parent?.Controls.Remove(c);
                Items.Add(c);
                c.parent = owner;
                c.CaptureAnchors();
                c.OnParentChanged(EventArgs.Empty);
                c.InheritedChanged();
                owner.OnControlAdded(new ControlEventArgs(c));
                owner.PerformLayout(c, "Parent");
                if (owner.Realized && c.visible) c.CreateControl();
                owner.Invalidate();
            }
            public virtual void AddRange(Control[] cs) { owner.SuspendLayout(); foreach (Control c in cs) Add(c); owner.ResumeLayout(true); }
            public virtual void Remove(Control c)
            {
                if (c == null || !Items.Remove(c)) return;
                owner.FindHost()?.ControlRemoved(c);
                c.parent = null;
                c.NotShown();
                c.OnParentChanged(EventArgs.Empty);
                owner.OnControlRemoved(new ControlEventArgs(c));
                owner.PerformLayout(c, "Parent");
                owner.Invalidate();
            }
            public void RemoveAt(int i) => Remove(Items[i]);
            public void RemoveByKey(string key) => Remove(this[key]);
            public virtual void Clear() { owner.SuspendLayout(); while (Items.Count > 0) Remove(Items[^1]); owner.ResumeLayout(true); }
            public bool Contains(Control c) => Items.Contains(c);
            public bool ContainsKey(string key) => this[key] != null;
            public int IndexOf(Control c) => Items.IndexOf(c);
            public Control[] Find(string key, bool all) => [.. (all ? owner.DescendantsAndSelf().Skip(1) : Items).Where(c => string.Equals(c.Name, key, StringComparison.OrdinalIgnoreCase))];
            public void SetChildIndex(Control c, int i) => Move(c, i);
            public int GetChildIndex(Control c) => Items.IndexOf(c);
            internal void Move(Control c, int i) { if (Items.Remove(c)) { Items.Insert(Math.Clamp(i, 0, Items.Count), c); owner.PerformLayout(c, "ZOrder"); } }
            public IEnumerator<Control> GetEnumerator() => ((IEnumerable<Control>)Items.ToArray()).GetEnumerator();
            IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
            bool IList.IsFixedSize => false;
            bool IList.IsReadOnly => false;
            bool ICollection.IsSynchronized => false;
            object ICollection.SyncRoot => this;
            object IList.this[int i] { get => Items[i]; set => throw new NotSupportedException(); }
            int IList.Add(object o) { Add((Control)o); return Items.Count - 1; }
            bool IList.Contains(object o) => Items.Contains(o as Control);
            int IList.IndexOf(object o) => Items.IndexOf(o as Control);
            void IList.Insert(int i, object o) => throw new NotSupportedException();
            void IList.Remove(object o) => Remove(o as Control);
            void ICollection.CopyTo(Array a, int i) => ((ICollection)Items).CopyTo(a, i);
        }
        #endregion

        #region Geometry and layout
        private Padding padding;
        public Padding Margin { get; set { field = value; parent?.PerformLayout(this, "Margin"); } }
        public Padding Padding { get => padding; set { padding = value; PerformLayout(this, "Padding"); } }
        public Rectangle Bounds { get => bounds; set => SetBounds(value.X, value.Y, value.Width, value.Height); }
        public Point Location { get => bounds.Location; set => SetBounds(value.X, value.Y, bounds.Width, bounds.Height); }
        public Size Size { get => bounds.Size; set => SetBounds(bounds.X, bounds.Y, value.Width, value.Height); }
        public int Left { get => bounds.X; set => Location = new Point(value, bounds.Y); }
        public int Top { get => bounds.Y; set => Location = new Point(bounds.X, value); }
        public int Right => bounds.Right;
        public int Bottom => bounds.Bottom;
        public int Width { get => bounds.Width; set => Size = new Size(value, bounds.Height); }
        public int Height { get => bounds.Height; set => Size = new Size(bounds.Width, value); }
        public virtual Size ClientSize { get => bounds.Size; set => Size = value; }
        public Rectangle ClientRectangle => new(Point.Empty, ClientSize);
        public virtual Rectangle DisplayRectangle => new(padding.Left, padding.Top, Math.Max(0, ClientSize.Width - padding.Horizontal), Math.Max(0, ClientSize.Height - padding.Vertical));
        public virtual Size MinimumSize { get; set { field = value; SetBounds(bounds.X, bounds.Y, bounds.Width, bounds.Height); } }
        public virtual Size MaximumSize { get; set { field = value; SetBounds(bounds.X, bounds.Y, bounds.Width, bounds.Height); } }
        public int DeviceDpi => 96;
        public Region Region { get; set; }

        public virtual AnchorStyles Anchor { get => anchor; set { anchor = value; dock = DockStyle.None; CaptureAnchors(); parent?.PerformLayout(this, "Anchor"); } }
        public virtual DockStyle Dock
        {
            get => dock;
            set { if (dock == value) return; dock = value; anchor = AnchorStyles.Top | AnchorStyles.Left; parent?.PerformLayout(this, "Dock"); }
        }
        public virtual bool AutoSize { get => autoSize; set { if (autoSize == value) return; autoSize = value; AutoSizeChanged?.Invoke(this, EventArgs.Empty); AdjustSize(); } }
        public AutoSizeMode AutoSizeMode { get; set { field = value; AdjustSize(); } } = AutoSizeMode.GrowOnly;

        public void SetBounds(int x, int y, int w, int h) => SetBounds(x, y, w, h, BoundsSpecified.All);
        public void SetBounds(int x, int y, int w, int h, BoundsSpecified specified)
        {
            LastDesign = new Size(w, h);
            // Captured first, as the parent may be laid out while the bounds change.
            if (parent is { inLayout: false }) { AnchorBase = new Rectangle(x, y, w, h); AnchorParent = parent.DisplayRectangle.Size; }
            SetBoundsCore(x, y, w, h, specified);
            CaptureAnchors();
        }

        internal virtual Size Constrain(Size s)
        {
            if (MaximumSize.Width > 0) s.Width = Math.Min(s.Width, MaximumSize.Width);
            if (MaximumSize.Height > 0) s.Height = Math.Min(s.Height, MaximumSize.Height);
            return new Size(Math.Max(Math.Max(s.Width, MinimumSize.Width), 0), Math.Max(Math.Max(s.Height, MinimumSize.Height), 0));
        }

        protected virtual void SetBoundsCore(int x, int y, int w, int h, BoundsSpecified specified)
        {
            Size s = Constrain(new Size(w, h));
            var next = new Rectangle(x, y, s.Width, s.Height);
            if (next == bounds) return;
            bool moved = next.Location != bounds.Location, resized = next.Size != bounds.Size;
            bounds = next;
            if (resized)
            {
                PerformLayout(this, "Bounds");
                OnResize(EventArgs.Empty);
                OnSizeChanged(EventArgs.Empty);
                OnClientSizeChanged(EventArgs.Empty);
            }
            if (moved) { OnMove(EventArgs.Empty); OnLocationChanged(EventArgs.Empty); }
            if (parent is { inLayout: false }) parent.PerformLayout(this, "Bounds");
            (parent ?? this).Invalidate();
        }

        internal void LayoutBounds(Rectangle r) => SetBoundsCore(r.X, r.Y, r.Width, r.Height, BoundsSpecified.All);

        internal void CaptureAnchors()
        {
            if (parent == null || parent.inLayout) return;
            AnchorBase = bounds;
            AnchorParent = parent.DisplayRectangle.Size;
        }

        public void SuspendLayout() => suspendCount++;
        public void ResumeLayout() => ResumeLayout(true);
        public void ResumeLayout(bool performLayout)
        {
            if (suspendCount == 0 || --suspendCount > 0) return;
            if (!performLayout) foreach (Control c in Controls) c.CaptureAnchors();
            else if (layoutPending) PerformLayout();
        }

        public void PerformLayout() => PerformLayout(this, null);
        public void PerformLayout(Control affected, string property)
        {
            if (suspendCount > 0 || inLayout) { layoutPending = true; return; }
            inLayout = true;
            layoutPending = false;
            try { OnLayout(new LayoutEventArgs(affected, property)); }
            finally { inLayout = false; }
            AdjustSize();
        }

        internal bool IsLayoutSuspended => suspendCount > 0;
        public virtual LayoutEngine LayoutEngine => DefaultLayout.Instance;
        protected virtual void OnLayout(LayoutEventArgs e) { Layout?.Invoke(this, e); LayoutEngine.Layout(this, e); }

        public Size PreferredSize => GetPreferredSize(Size.Empty);
        public virtual Size GetPreferredSize(Size proposed)
        {
            Size s = LayoutEngine.GetPreferredSize(this, proposed);
            return Constrain(s);
        }

        /// <summary>Applies AutoSize. Controls managed by a table or flow panel are sized by it instead.</summary>
        internal void AdjustSize()
        {
            if (!autoSize || suspendCount > 0) return;
            if (parent != null && (parent.LayoutEngine != DefaultLayout.Instance || dock != DockStyle.None))
            {
                if (!parent.inLayout) parent.PerformLayout(this, "PreferredSize");
                return;
            }
            Size s = AutoSizeResult(Size.Empty);
            if (s == bounds.Size) return;
            Rectangle b = bounds;
            if ((anchor & (AnchorStyles.Right | AnchorStyles.Left)) == AnchorStyles.Right) b.X -= s.Width - b.Width;
            if ((anchor & (AnchorStyles.Bottom | AnchorStyles.Top)) == AnchorStyles.Bottom) b.Y -= s.Height - b.Height;
            LayoutBounds(new Rectangle(b.X, b.Y, s.Width, s.Height));
            CaptureAnchors();
        }

        internal Size AutoSizeResult(Size proposed)
        {
            Size s = GetPreferredSize(proposed);
            // Content controls always follow their content; containers may be told to only grow.
            if (AutoSizeMode == AutoSizeMode.GrowOnly && (this is Panel or UserControl or GroupBox or Button or Form))
                s = new Size(Math.Max(s.Width, DesignSize.Width), Math.Max(s.Height, DesignSize.Height));
            return s;
        }
        /// <summary>The size asked for by the program, as opposed to the one the layout engine settled on.</summary>
        internal Size LastDesign;
        internal Size DesignSize => LastDesign;

        public Point PointToClient(Point p) { Point o = ScreenOrigin(); return new Point(p.X - o.X, p.Y - o.Y); }
        public Point PointToScreen(Point p) { Point o = ScreenOrigin(); return new Point(p.X + o.X, p.Y + o.Y); }
        public Rectangle RectangleToScreen(Rectangle r) => new(PointToScreen(r.Location), r.Size);
        public Rectangle RectangleToClient(Rectangle r) => new(PointToClient(r.Location), r.Size);
        internal Point OriginInRoot()
        {
            int x = 0, y = 0;
            for (Control c = this; c.parent != null; c = c.parent) { x += c.bounds.X; y += c.bounds.Y; }
            return new Point(x, y);
        }
        private Point ScreenOrigin()
        {
            Point p = OriginInRoot();
            Control root = Root;
            Point w = root.Host?.ScreenPosition ?? root.Location;
            return new Point(p.X + w.X, p.Y + w.Y);
        }
        #endregion

        #region Appearance
        public virtual string Text
        {
            get => text;
            set
            {
                value ??= "";
                if (text == value) return;
                text = value;
                OnTextChanged(EventArgs.Empty);
                AdjustSize();
                Invalidate();
            }
        }
        public virtual Font Font { get => font ?? parent?.Font ?? DefaultFont; set { font = value; InheritedChanged(); AdjustSize(); } }
        internal bool HasOwnFont => font != null;
        public static Font DefaultFont => SystemFonts.DefaultFont;
        public static Color DefaultBackColor => SystemColors.Control;
        public static Color DefaultForeColor => SystemColors.ControlText;
        protected virtual Color OwnBackColor => Color.Empty;
        protected virtual Color OwnForeColor => Color.Empty;
        public virtual Color BackColor
        {
            get => !backColor.IsEmpty ? backColor : !OwnBackColor.IsEmpty ? OwnBackColor : parent?.BackColor ?? DefaultBackColor;
            set { if (backColor == value) return; backColor = value; OnBackColorChanged(EventArgs.Empty); Invalidate(); }
        }
        internal bool HasOwnBackColor => !backColor.IsEmpty;
        public virtual Color ForeColor
        {
            get => !foreColor.IsEmpty ? foreColor : !OwnForeColor.IsEmpty ? OwnForeColor : parent?.ForeColor ?? DefaultForeColor;
            set { if (foreColor == value) return; foreColor = value; OnForeColorChanged(EventArgs.Empty); Invalidate(); }
        }
        public void ResetBackColor() => BackColor = Color.Empty;
        public void ResetForeColor() => ForeColor = Color.Empty;
        public virtual Image BackgroundImage { get => backgroundImage; set { backgroundImage = value; Invalidate(); } }
        public ImageLayout BackgroundImageLayout { get; set; } = ImageLayout.Tile;
        public virtual Cursor Cursor { get => cursor ?? parent?.Cursor ?? Cursors.Default; set { cursor = value; FindHost()?.UpdateCursor(); } }
        public virtual ContextMenuStrip ContextMenuStrip { get => contextMenuStrip; set => contextMenuStrip = value; }
        protected bool DoubleBuffered { get; set; }
        protected bool ResizeRedraw { get; set; }
        public void SetStyle(ControlStyles style, bool value) { if ((style & ControlStyles.Selectable) != 0) selectable = value; }
        protected bool GetStyle(ControlStyles style) => false;
        protected void UpdateStyles() { }
        private bool selectable = true;

        private void InheritedChanged()
        {
            OnFontChanged(EventArgs.Empty);
            foreach (Control c in Controls) c.InheritedChanged();
            Invalidate();
        }

        public bool Visible
        {
            get => visible && (parent?.Visible ?? true) && (parent != null || this is not Form || Host != null || visible);
            set => SetVisibleCore(value);
        }
        internal bool OwnVisible => visible;

        protected virtual void SetVisibleCore(bool value)
        {
            if (visible == value) return;
            visible = value;
            if (value && parent is { Realized: true }) CreateControl();
            if (!value) FindHost()?.ControlHidden(this);
            RaiseVisibleChanged();
            parent?.PerformLayout(this, "Visible");
            parent?.Invalidate();
        }

        private void RaiseVisibleChanged()
        {
            OnVisibleChanged(EventArgs.Empty);
            foreach (Control c in Controls) if (c.visible) c.RaiseVisibleChanged();
        }

        internal void ForceVisible(bool v) => visible = v;
        public void Show() => Visible = true;
        public void Hide() => Visible = false;

        public bool Enabled
        {
            get => enabled && (parent?.Enabled ?? true);
            set { if (enabled == value) return; enabled = value; RaiseEnabledChanged(); }
        }
        private void RaiseEnabledChanged() { OnEnabledChanged(EventArgs.Empty); foreach (Control c in Controls) c.RaiseEnabledChanged(); Invalidate(); }

        public void Invalidate() => FindHost()?.Invalidate();
        public void Invalidate(bool children) => Invalidate();
        public void Invalidate(Rectangle r) => Invalidate();
        public void Invalidate(Region r) => Invalidate();
        public void Invalidate(Rectangle r, bool children) => Invalidate();
        public virtual void Refresh() { Invalidate(); Update(); }
        public void Update() { }
        public Graphics CreateGraphics() => Graphics.FromHwnd(Handle);

        internal void PaintTree(SKCanvas canvas, SKMatrix origin, SKRectI device)
        {
            int save = canvas.Save();
            Size client = bounds.Size;
            canvas.SetMatrix(SKMatrix.Identity);
            SKRect clip = origin.MapRect(new SKRect(0, 0, client.Width, client.Height));
            canvas.ClipRect(clip);
            if (canvas.IsClipEmpty) { canvas.RestoreToCount(save); return; }
            using (var g = new Graphics(canvas, origin, device))
            {
                var e = new PaintEventArgs(g, new Rectangle(Point.Empty, client));
                OnPaintBackground(e);
                g.ResetTransform();
                g.ResetClip();
                OnPaint(e);
            }
            for (int i = Controls.Count - 1; i >= 0; i--)
            {
                Control c = Controls[i];
                if (!c.visible) continue;
                c.PaintTree(canvas, SKMatrix.Concat(origin, SKMatrix.CreateTranslation(c.bounds.X, c.bounds.Y)), device);
            }
            using (var g = new Graphics(canvas, origin, device)) OnPaintOver(new PaintEventArgs(g, new Rectangle(Point.Empty, client)));
            canvas.RestoreToCount(save);
        }

        protected virtual void OnPaintOver(PaintEventArgs e) { }
        protected virtual void OnPaintBackground(PaintEventArgs e)
        {
            Color c = BackColor;
            if ((HasOwnBackColor || !OwnBackColor.IsEmpty || parent == null) && c.A > 0) e.Graphics.FillRectangle(new SolidBrush(c), 0, 0, Width, Height);
            if (backgroundImage != null) DrawImage(e.Graphics, backgroundImage, ClientRectangle, BackgroundImageLayout);
        }

        internal static void DrawImage(Graphics g, Image image, Rectangle r, ImageLayout layout)
        {
            if (image.IsDisposed || r.Width <= 0 || r.Height <= 0) return;
            g.InterpolationMode = Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
            switch (layout)
            {
                case ImageLayout.Stretch: g.DrawImage(image, r); break;
                case ImageLayout.Zoom:
                    float s = Math.Min(r.Width / (float)image.Width, r.Height / (float)image.Height);
                    int w = Math.Max(1, (int)(image.Width * s)), h = Math.Max(1, (int)(image.Height * s));
                    g.DrawImage(image, new Rectangle(r.X + ((r.Width - w) / 2), r.Y + ((r.Height - h) / 2), w, h));
                    break;
                case ImageLayout.Center: g.DrawImage(image, r.X + ((r.Width - image.Width) / 2), r.Y + ((r.Height - image.Height) / 2)); break;
                default: g.DrawImage(image, r.X, r.Y); break;
            }
        }
        protected virtual void OnPaint(PaintEventArgs e) => Paint?.Invoke(this, e);
        #endregion

        #region Lifetime
        public IntPtr Handle { get; }
        public bool IsHandleCreated => handleCreated;
        public bool Created => handleCreated;
        public bool IsDisposed { get; private set; }
        public bool Disposing { get; private set; }
        public bool RecreatingHandle => false;

        /// <summary>
        /// Handles are created from the top down, Load events are raised from the bottom up, and only then do data bindings become active.
        /// </summary>
        public void CreateControl()
        {
            if (Realized) return;
            var created = new List<Control>();
            Create(created);
            foreach (Control c in created) if (!c.IsDisposed) c.DataBindings.Connect();
        }

        private void Create(List<Control> created)
        {
            if (Realized) return;
            Realized = true;
            created.Add(this);
            if (!handleCreated) { handleCreated = true; OnHandleCreated(EventArgs.Empty); }
            foreach (Control c in Controls) if (c.visible) c.Create(created);
            OnCreateControl();
        }
        internal void NotShown() { Realized = false; DataBindings.Disconnect(); foreach (Control c in Controls) c.NotShown(); }
        protected virtual void CreateHandle() => handleCreated = true;
        protected virtual void OnCreateControl() { }
        protected virtual void OnHandleCreated(EventArgs e) => HandleCreated?.Invoke(this, e);
        protected virtual void OnHandleDestroyed(EventArgs e) => HandleDestroyed?.Invoke(this, e);

        protected override void Dispose(bool disposing)
        {
            if (IsDisposed || Disposing) return;
            Disposing = true;
            if (disposing)
            {
                parent?.Controls.Remove(this);
                foreach (Control c in Controls) c.Dispose();
                DataBindings.Clear();
                if (handleCreated) { handleCreated = false; OnHandleDestroyed(EventArgs.Empty); }
            }
            IsDisposed = true;
            Disposing = false;
            base.Dispose(disposing);
        }

        protected virtual void WndProc(ref Message m) { }
        internal void SendMessage(ref Message m) => WndProc(ref m);
        protected virtual bool ProcessCmdKey(ref Message msg, Keys keyData) => parent?.ProcessCmdKey(ref msg, keyData) ?? false;
        internal bool DoCmdKey(Keys k) { var m = new Message(); return ProcessCmdKey(ref m, k); }
        #endregion

        #region Threading
        public bool InvokeRequired => !Application.IsUIThread;
        public object Invoke(Delegate method, params object[] args) => Application.Send(method, args);
        public void Invoke(Action method) => Application.Send(method, null);
        public T Invoke<T>(Func<T> method) => (T)Application.Send(method, null);
        public object Invoke(Delegate method) => Application.Send(method, null);
        public IAsyncResult BeginInvoke(Delegate method, params object[] args) => Application.Post(method, args);
        public IAsyncResult BeginInvoke(Action method) => Application.Post(method, null);
        public object EndInvoke(IAsyncResult r) { r.AsyncWaitHandle.WaitOne(); return null; }
        #endregion

        #region Input
        public static MouseButtons MouseButtons => WindowHost.PressedButtons;
        public static Keys ModifierKeys => WindowHost.Modifiers;
        public static Point MousePosition => Cursor.Position;
        public bool Focused => FindHost()?.Focused == this && FindHost().Active;
        public virtual bool ContainsFocus { get { Control f = FindHost()?.Focused; return f != null && (f == this || Contains(f)); } }
        public bool Capture { get => FindHost()?.Captured == this; set { WindowHost h = FindHost(); if (h == null) return; if (value) h.Captured = this; else if (h.Captured == this) h.Captured = null; } }
        public virtual bool CanSelect => selectable && Selectable && Visible && Enabled;
        public bool CanFocus => Visible && Enabled;
        internal virtual bool Selectable => false;
        /// <summary>Whether the control wants arrow keys, tab or return for itself.</summary>
        protected virtual bool IsInputKey(Keys keyData) => false;
        internal bool WantsKey(Keys k)
        {
            if (IsInputKey(k)) return true;
            var e = new PreviewKeyDownEventArgs(k);
            OnPreviewKeyDown(e);
            return e.IsInputKey;
        }
        public bool Focus()
        {
            WindowHost h = FindHost();
            if (h == null) { if (FindForm() is { } f) f.PendingFocus = this; return false; }
            return h.SetFocus(this);
        }
        public void Select() => Focus();
        public bool SelectNextControl(Control ctl, bool forward, bool tabStopOnly, bool nested, bool wrap) => FindHost()?.FocusNext(ctl, forward) ?? false;

        internal Control HitTest(Point p, out Point local)
        {
            foreach (Control c in Controls)
            {
                if (!c.visible || !c.bounds.Contains(p)) continue;
                return c.HitTest(new Point(p.X - c.bounds.X, p.Y - c.bounds.Y), out local);
            }
            local = p;
            return this;
        }

        internal void RaiseMouseDown(MouseEventArgs e) => OnMouseDown(e);
        internal void RaiseMouseUp(MouseEventArgs e) => OnMouseUp(e);
        internal void RaiseMouseMove(MouseEventArgs e) => OnMouseMove(e);
        internal void RaiseMouseWheel(MouseEventArgs e) => OnMouseWheel(e);
        internal void RaiseMouseClick(MouseEventArgs e) { OnClick(e); OnMouseClick(e); }
        internal void RaiseMouseDoubleClick(MouseEventArgs e) { OnDoubleClick(e); OnMouseDoubleClick(e); }
        internal void RaiseMouseEnter() => OnMouseEnter(EventArgs.Empty);
        internal void RaiseMouseLeave() => OnMouseLeave(EventArgs.Empty);
        internal void RaiseMouseHover() => OnMouseHover(EventArgs.Empty);
        internal void RaiseKeyDown(KeyEventArgs e) => OnKeyDown(e);
        internal void RaiseKeyUp(KeyEventArgs e) => OnKeyUp(e);
        internal void RaiseKeyPress(KeyPressEventArgs e) => OnKeyPress(e);
        internal void RaiseGotFocus() { OnEnter(EventArgs.Empty); OnGotFocus(EventArgs.Empty); }
        internal void RaiseLostFocus() { OnLostFocus(EventArgs.Empty); OnLeave(EventArgs.Empty); }
        internal bool RaiseValidating() { var e = new CancelEventArgs(); OnValidating(e); if (e.Cancel) return false; OnValidated(EventArgs.Empty); return true; }
        internal void RaiseDragEnter(DragEventArgs e) { DragEnter?.Invoke(this, e); DragOver?.Invoke(this, e); }
        internal void RaiseDragDrop(DragEventArgs e) => DragDrop?.Invoke(this, e);
        public DragDropEffects DoDragDrop(object data, DragDropEffects allowed) => DragDropEffects.None;
        #endregion

        #region Events
        public event EventHandler TextChanged, FontChanged, BackColorChanged, ForeColorChanged, VisibleChanged, EnabledChanged, Resize, SizeChanged, ClientSizeChanged, Move, LocationChanged, ParentChanged,
            Click, DoubleClick, MouseEnter, MouseLeave, MouseHover, GotFocus, LostFocus, Enter, Leave, Validated, HandleCreated, HandleDestroyed, AutoSizeChanged, CursorChanged, DragLeave;
        public event CancelEventHandler Validating;
        public event MouseEventHandler MouseDown, MouseUp, MouseMove, MouseWheel, MouseClick, MouseDoubleClick;
        public event KeyEventHandler KeyDown, KeyUp;
        public event KeyPressEventHandler KeyPress;
        public event PreviewKeyDownEventHandler PreviewKeyDown;
        public event PaintEventHandler Paint;
        public event LayoutEventHandler Layout;
        public event ControlEventHandler ControlAdded, ControlRemoved;
        public event DragEventHandler DragEnter, DragOver, DragDrop;

        protected virtual void OnTextChanged(EventArgs e) => TextChanged?.Invoke(this, e);
        protected virtual void OnFontChanged(EventArgs e) => FontChanged?.Invoke(this, e);
        protected virtual void OnBackColorChanged(EventArgs e) => BackColorChanged?.Invoke(this, e);
        protected virtual void OnForeColorChanged(EventArgs e) => ForeColorChanged?.Invoke(this, e);
        protected virtual void OnVisibleChanged(EventArgs e) => VisibleChanged?.Invoke(this, e);
        protected virtual void OnEnabledChanged(EventArgs e) => EnabledChanged?.Invoke(this, e);
        protected virtual void OnResize(EventArgs e) => Resize?.Invoke(this, e);
        protected virtual void OnSizeChanged(EventArgs e) => SizeChanged?.Invoke(this, e);
        protected virtual void OnClientSizeChanged(EventArgs e) => ClientSizeChanged?.Invoke(this, e);
        protected virtual void OnMove(EventArgs e) => Move?.Invoke(this, e);
        protected virtual void OnLocationChanged(EventArgs e) => LocationChanged?.Invoke(this, e);
        protected virtual void OnParentChanged(EventArgs e) => ParentChanged?.Invoke(this, e);
        protected virtual void OnClick(EventArgs e) => Click?.Invoke(this, e);
        protected virtual void OnDoubleClick(EventArgs e) => DoubleClick?.Invoke(this, e);
        protected virtual void OnMouseClick(MouseEventArgs e) => MouseClick?.Invoke(this, e);
        protected virtual void OnMouseDoubleClick(MouseEventArgs e) => MouseDoubleClick?.Invoke(this, e);
        protected virtual void OnMouseDown(MouseEventArgs e) => MouseDown?.Invoke(this, e);
        protected virtual void OnMouseUp(MouseEventArgs e) => MouseUp?.Invoke(this, e);
        protected virtual void OnMouseMove(MouseEventArgs e) => MouseMove?.Invoke(this, e);
        protected virtual void OnMouseWheel(MouseEventArgs e)
        {
            MouseWheel?.Invoke(this, e);
            if (e is HandledMouseEventArgs { Handled: true }) return;
            if (parent != null && MouseWheel == null) parent.OnMouseWheel(new HandledMouseEventArgs(e.Button, e.Clicks, e.X + Left, e.Y + Top, e.Delta));
        }
        protected virtual void OnMouseEnter(EventArgs e) => MouseEnter?.Invoke(this, e);
        protected virtual void OnMouseLeave(EventArgs e) => MouseLeave?.Invoke(this, e);
        protected virtual void OnMouseHover(EventArgs e) => MouseHover?.Invoke(this, e);
        protected virtual void OnKeyDown(KeyEventArgs e) => KeyDown?.Invoke(this, e);
        protected virtual void OnKeyUp(KeyEventArgs e) => KeyUp?.Invoke(this, e);
        protected virtual void OnKeyPress(KeyPressEventArgs e) => KeyPress?.Invoke(this, e);
        protected virtual void OnPreviewKeyDown(PreviewKeyDownEventArgs e) => PreviewKeyDown?.Invoke(this, e);
        protected virtual void OnGotFocus(EventArgs e) { GotFocus?.Invoke(this, e); Invalidate(); }
        protected virtual void OnLostFocus(EventArgs e) { LostFocus?.Invoke(this, e); Invalidate(); }
        protected virtual void OnEnter(EventArgs e) => Enter?.Invoke(this, e);
        protected virtual void OnLeave(EventArgs e) => Leave?.Invoke(this, e);
        protected virtual void OnValidating(CancelEventArgs e) => Validating?.Invoke(this, e);
        protected virtual void OnValidated(EventArgs e) => Validated?.Invoke(this, e);
        protected virtual void OnControlAdded(ControlEventArgs e) => ControlAdded?.Invoke(this, e);
        protected virtual void OnControlRemoved(ControlEventArgs e) => ControlRemoved?.Invoke(this, e);
        #endregion
    }

    public enum ImeMode { Inherit = -1, NoControl, On, Off, Disable }

    public class ScrollableControl : Control
    {
        internal int ScrollY;
        private bool autoScroll;
        public virtual bool AutoScroll { get => autoScroll; set { autoScroll = value; PerformLayout(); } }
        public Size AutoScrollMargin { get; set; }
        public Size AutoScrollMinSize { get; set; }
        public Point AutoScrollPosition { get => new(0, -ScrollY); set => ScrollTo(value.Y); }
        internal int ContentHeight;
        public sealed class ScrollProperties(ScrollableControl owner)
        {
            public bool Visible { get => owner.ScrollBarVisible; set { } }
            public bool Enabled { get; set; } = true;
            public int Value { get => owner.ScrollY; set => owner.ScrollTo(value); }
            public int Minimum { get; set; }
            public int Maximum { get => Math.Max(0, owner.ContentHeight - 1); set { } }
            public int SmallChange { get; set; } = 5;
            public int LargeChange { get => owner.Height; set { } }
        }
        public ScrollProperties VerticalScroll => field ??= new ScrollProperties(this);
        internal bool ScrollBarVisible => autoScroll && ContentHeight > Height;
        private bool draggingBar;

        public override Rectangle DisplayRectangle
        {
            get
            {
                Rectangle r = base.DisplayRectangle;
                if (ScrollBarVisible) r.Width -= ScrollBarPainter.Width;
                r.Y -= ScrollY;
                return r;
            }
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            if (!autoScroll) return;
            int height = Controls.Where(c => c.OwnVisible && c.Dock is DockStyle.None or DockStyle.Top).Select(c => c.Bottom + ScrollY + c.Margin.Bottom).DefaultIfEmpty(0).Max() + Padding.Bottom;
            bool before = ScrollBarVisible;
            ContentHeight = height;
            if (before != ScrollBarVisible) LayoutEngine.Layout(this, e);
            if (ScrollY > Math.Max(0, ContentHeight - Height)) ScrollTo(ScrollY);
        }

        private void ScrollTo(int y)
        {
            y = Math.Clamp(y, 0, Math.Max(0, ContentHeight - Height));
            int delta = y - ScrollY;
            if (delta == 0) return;
            ScrollY = y;
            foreach (Control c in Controls) { c.LayoutBounds(new Rectangle(c.Left, c.Top - delta, c.Width, c.Height)); c.AnchorBase.Y -= delta; }
            Invalidate();
        }
        public void ScrollControlIntoView(Control c)
        {
            int top = c.OriginInRoot().Y - OriginInRoot().Y;
            if (top < 0) ScrollTo(ScrollY + top - 4);
            else if (top + c.Height > Height) ScrollTo(ScrollY + top + c.Height - Height + 4);
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            if (ScrollBarVisible)
            {
                ScrollTo(ScrollY - (e.Delta / 120 * 50));
                if (e is HandledMouseEventArgs h) h.Handled = true;
                return;
            }
            base.OnMouseWheel(e);
        }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (ScrollBarVisible && e.X >= Width - ScrollBarPainter.Width) { draggingBar = true; ScrollTo(ScrollBarPainter.ValueAt(e.Y, Height, ContentHeight, Height)); }
            base.OnMouseDown(e);
        }
        protected override void OnMouseMove(MouseEventArgs e) { if (draggingBar) ScrollTo(ScrollBarPainter.ValueAt(e.Y, Height, ContentHeight, Height)); base.OnMouseMove(e); }
        protected override void OnMouseUp(MouseEventArgs e) { draggingBar = false; base.OnMouseUp(e); }
        protected override void OnPaintOver(PaintEventArgs e)
        {
            base.OnPaintOver(e);
            if (ScrollBarVisible) ScrollBarPainter.Draw(e.Graphics, new Rectangle(Width - ScrollBarPainter.Width, 0, ScrollBarPainter.Width, Height), ScrollY, ContentHeight, Height);
        }
    }

    internal static class ScrollBarPainter
    {
        public const int Width = 14;
        public static void Draw(Graphics g, Rectangle r, int value, int total, int page)
        {
            g.FillRectangle(new SolidBrush(Color.FromArgb(240, 240, 240)), r);
            if (total <= page || total <= 0) return;
            int size = Math.Max(20, (int)((long)r.Height * page / total));
            int pos = (int)((long)(r.Height - size) * value / Math.Max(1, total - page));
            g.FillRectangle(new SolidBrush(Color.FromArgb(176, 176, 176)), r.X + 3, r.Y + pos + 1, r.Width - 6, size - 2);
        }
        public static int ValueAt(int y, int height, int total, int page)
        {
            int size = Math.Max(20, (int)((long)height * page / Math.Max(1, total)));
            return (int)((long)(y - (size / 2)) * (total - page) / Math.Max(1, height - size));
        }
    }

    public class ContainerControl : ScrollableControl, IContainerControl
    {
        private Control active;
        public virtual Control ActiveControl { get => FindHost()?.Focused is { } f && Contains(f) ? f : active; set { active = value; value?.Focus(); } }
        public SizeF AutoScaleDimensions { get; set; }
        public AutoScaleMode AutoScaleMode { get; set; }
        public SizeF CurrentAutoScaleDimensions => new(6, 13);
        public virtual AutoValidate AutoValidate { get; set; }
        public bool Validate() { Control f = FindHost()?.Focused; return f == null || f.RaiseValidating(); }
        public bool Validate(bool check) => Validate();
        public bool ValidateChildren() => Validate();
    }

    public class UserControl : ContainerControl
    {
        private bool loaded;
        protected override Size DefaultSize => new(150, 150);
        public BorderStyle BorderStyle { get; set; }
        public event EventHandler Load;
        protected virtual void OnLoad(EventArgs e) => Load?.Invoke(this, e);
        protected override void OnCreateControl() { base.OnCreateControl(); if (!loaded) { loaded = true; OnLoad(EventArgs.Empty); } }
        protected override void OnPaintOver(PaintEventArgs e)
        {
            base.OnPaintOver(e);
            if (BorderStyle != BorderStyle.None) e.Graphics.DrawRectangle(new Pen(Theme.Border), 0, 0, Width - 1, Height - 1);
        }
    }

    public class Panel : ScrollableControl
    {
        protected override Size DefaultSize => new(200, 100);
        public BorderStyle BorderStyle { get; set; }
        protected override void OnPaintOver(PaintEventArgs e)
        {
            base.OnPaintOver(e);
            if (BorderStyle != BorderStyle.None) e.Graphics.DrawRectangle(new Pen(Theme.Border), 0, 0, Width - 1, Height - 1);
        }
    }
}
