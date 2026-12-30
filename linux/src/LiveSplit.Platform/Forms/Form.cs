using SDL;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using static SDL.SDL3;

namespace System.Windows.Forms
{
    public unsafe class Form : ContainerControl
    {
        private bool loaded, closing, modal, resizingFromHost, movingFromHost;
        private bool topMost;
        private Icon icon;
        private DialogResult dialogResult;
        private double opacity = 1;
        internal Control PendingFocus;

        public Form() => ForceVisible(false);

        protected override Size DefaultSize => new(300, 300);
        public new Size Size { get => base.Size; set => base.Size = value; }
        public FormBorderStyle FormBorderStyle { get; set { field = value; if (Host != null) SDL_SetWindowBordered(Host.Window, value != FormBorderStyle.None); } } = FormBorderStyle.Sizable;
        public FormStartPosition StartPosition { get; set; } = FormStartPosition.WindowsDefaultLocation;
        public FormWindowState WindowState { get; set; }
        public Rectangle RestoreBounds => Bounds;
        public SizeGripStyle SizeGripStyle { get; set; }
        public bool ShowIcon { get; set; } = true;
        public bool ShowInTaskbar { get; set; } = true;
        public bool MaximizeBox { get; set; } = true;
        public bool MinimizeBox { get; set; } = true;
        public bool ControlBox { get; set; } = true;
        public bool HelpButton { get; set; }
        public bool KeyPreview { get; set; }
        public bool Modal => modal;
        public bool TopLevel { get; set; } = true;
        public Color TransparencyKey { get; set; }
        public MenuStrip MainMenuStrip { get; set; }
        public Form Owner { get; set; }
        public IButtonControl AcceptButton { get; set; }
        public IButtonControl CancelButton { get; set; }
        /// <summary>Blend in linear light like GDI+'s CompositingQuality.GammaCorrected.</summary>
        public bool GammaCorrectedRendering { get; set; }
        /// <summary>The window has an alpha channel that shows what is behind it.</summary>
        public bool TransparentWindow { get; set; }
        /// <summary>Lets the window manager move and resize the window, asking WndProc(WM_NCHITTEST) for the area.</summary>
        protected virtual bool UseHitTest => FormBorderStyle == FormBorderStyle.None;
        public static Form ActiveForm => WindowHost.All.FirstOrDefault(h => h.Active)?.Root as Form;

        public Icon Icon { get => icon; set { icon = value; ApplyIcon(); } }
        public double Opacity { get => opacity; set { if (opacity == value) return; opacity = value; Invalidate(); } }
        public bool TopMost
        {
            get => topMost;
            set { topMost = value; if (Host != null && !WindowHost.IsWayland) SDL_SetWindowAlwaysOnTop(Host.Window, value); }
        }
        public DialogResult DialogResult { get => dialogResult; set { dialogResult = value; if (modal && value != DialogResult.None && !closing) Application.Post(() => { if (modal && dialogResult != DialogResult.None) CloseWith(CloseReason.None); }); } }

        public override string Text { get => base.Text; set { base.Text = value; if (Host != null) SDL_SetWindowTitle(Host.Window, value); } }
        public void SetDesktopLocation(int x, int y) => Location = new Point(x, y);

        protected override void SetBoundsCore(int x, int y, int w, int h, BoundsSpecified specified)
        {
            Rectangle before = Bounds;
            base.SetBoundsCore(x, y, w, h, specified);
            if (Host == null) return;
            if (Bounds.Size != before.Size && !resizingFromHost) SDL_SetWindowSize(Host.Window, Math.Max(1, Width), Math.Max(1, Height));
            if (Bounds.Location != before.Location && !movingFromHost && !WindowHost.IsWayland) SDL_SetWindowPosition(Host.Window, Left, Top);
        }

        public override Size MinimumSize { get => base.MinimumSize; set { base.MinimumSize = value; if (Host != null) ApplyMinimum(Host.Window); } }
        private void ApplyMinimum(SDL_Window* w) { Size m = Constrain(Size.Empty); SDL_SetWindowMinimumSize(w, m.Width, m.Height); }

        // Sizes of windows with a frame include it on Windows; here there are only client areas.
        private Size Frame => FormBorderStyle == FormBorderStyle.None ? Size.Empty : new Size(16, 39);
        internal override Size Constrain(Size s)
        {
            Size min = MinimumSize, f = Frame;
            return new Size(Math.Max(s.Width, Math.Max(0, min.Width - f.Width)), Math.Max(s.Height, Math.Max(0, min.Height - f.Height)));
        }

        internal void HostMoved(Point p) { if (WindowHost.IsWayland) return; movingFromHost = true; try { Location = p; } finally { movingFromHost = false; } }

        #region Window
        private void CreateWindow()
        {
            Application.EnsureInitialized();
            if (Host != null) return;
            if (AutoSize) AdjustSize();
            SDL_WindowFlags flags = SDL_WindowFlags.SDL_WINDOW_HIDDEN | SDL_WindowFlags.SDL_WINDOW_HIGH_PIXEL_DENSITY | SDL_WindowFlags.SDL_WINDOW_OPENGL;
            if (Environment.GetEnvironmentVariable("LIVESPLIT_SOFTWARE") == "1") flags &= ~SDL_WindowFlags.SDL_WINDOW_OPENGL;
            if (FormBorderStyle == FormBorderStyle.None) flags |= SDL_WindowFlags.SDL_WINDOW_BORDERLESS;
            if (FormBorderStyle is FormBorderStyle.Sizable or FormBorderStyle.SizableToolWindow or FormBorderStyle.None) flags |= SDL_WindowFlags.SDL_WINDOW_RESIZABLE;
            if (TransparentWindow) flags |= SDL_WindowFlags.SDL_WINDOW_TRANSPARENT;
            if (topMost && !WindowHost.IsWayland) flags |= SDL_WindowFlags.SDL_WINDOW_ALWAYS_ON_TOP;
            SDL_Window* w = SDL_CreateWindow(Text, Math.Max(1, Width), Math.Max(1, Height), flags);
            if (w == null && (flags & SDL_WindowFlags.SDL_WINDOW_OPENGL) != 0) w = SDL_CreateWindow(Text, Math.Max(1, Width), Math.Max(1, Height), flags & ~SDL_WindowFlags.SDL_WINDOW_OPENGL);
            var host = new WindowHost(this, Owner?.Host, w, false) { Resized = HostResized };
            if (MinimumSize != Size.Empty) ApplyMinimum(w);
            if (Owner?.Host != null) { SDL_SetWindowParent(w, Owner.Host.Window); if (modal) SDL_SetWindowModal(w, true); }
            Position(w);
            if (UseHitTest) SDL_SetWindowHitTest(w, &HitTestCallback, IntPtr.Zero);
            SDL_StartTextInput(w);
            ApplyIcon();
            Application.OpenForms.AddForm(this);
        }

        private void Position(SDL_Window* w)
        {
            if (WindowHost.IsWayland) return;
            Rectangle area = StartPosition == FormStartPosition.CenterParent && Owner != null ? Owner.Bounds : Screen.FromControl(Owner ?? this).WorkingArea;
            Rectangle screen = Screen.FromRectangle(area).WorkingArea;
            Point p = Location;
            if (StartPosition != FormStartPosition.Manual)
                p = new Point(Math.Clamp(area.X + ((area.Width - Width) / 2), screen.X, Math.Max(screen.X, screen.Right - Width)), Math.Clamp(area.Y + ((area.Height - Height) / 2), screen.Y, Math.Max(screen.Y, screen.Bottom - Height)));
            SDL_SetWindowPosition(w, p.X, p.Y);
            movingFromHost = true;
            Location = p;
            movingFromHost = false;
        }

        private void HostResized(int w, int h)
        {
            if (new Size(w, h) == Size) return;
            resizingFromHost = true;
            try { Size = new Size(w, h); }
            finally { resizingFromHost = false; }
            // A minimum size may have won.
            if (Size != new Size(w, h)) SDL_SetWindowSize(Host.Window, Width, Height);
        }

        private void ApplyIcon()
        {
            if (Host == null || icon == null) return;
            Bitmap b = icon.ToBitmap();
            SDL_Surface* s = SDL_CreateSurfaceFrom(b.Width, b.Height, SDL_PixelFormat.SDL_PIXELFORMAT_ARGB8888, b.Pixels.GetPixels(), b.Pixels.RowBytes);
            if (s == null) return;
            SDL_SetWindowIcon(Host.Window, s);
            SDL_DestroySurface(s);
        }

        private const int WM_NCHITTEST = 0x84;
        [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
        private static SDL_HitTestResult HitTestCallback(SDL_Window* window, SDL_Point* p, IntPtr data)
        {
            if (WindowHost.ForPointer(window)?.Root is not Form form || !Application.IsUIThread || Application.IsBlocked(form.Host)) return SDL_HitTestResult.SDL_HITTEST_NORMAL;
            var point = new Point(p->x, p->y);
            Point s = form.PointToScreen(point);
            var m = new Message { HWnd = form.Handle, Msg = WM_NCHITTEST, LParam = (IntPtr)((s.Y << 16) | (s.X & 0xFFFF)) };
            try { form.WndProc(ref m); } catch { return SDL_HitTestResult.SDL_HITTEST_NORMAL; }
            return (int)m.Result switch
            {
                2 => form.HitTest(point, out _) == form ? SDL_HitTestResult.SDL_HITTEST_DRAGGABLE : SDL_HitTestResult.SDL_HITTEST_NORMAL,
                10 => SDL_HitTestResult.SDL_HITTEST_RESIZE_LEFT, 11 => SDL_HitTestResult.SDL_HITTEST_RESIZE_RIGHT,
                12 => SDL_HitTestResult.SDL_HITTEST_RESIZE_TOP, 13 => SDL_HitTestResult.SDL_HITTEST_RESIZE_TOPLEFT, 14 => SDL_HitTestResult.SDL_HITTEST_RESIZE_TOPRIGHT,
                15 => SDL_HitTestResult.SDL_HITTEST_RESIZE_BOTTOM, 16 => SDL_HitTestResult.SDL_HITTEST_RESIZE_BOTTOMLEFT, 17 => SDL_HitTestResult.SDL_HITTEST_RESIZE_BOTTOMRIGHT,
                _ => SDL_HitTestResult.SDL_HITTEST_NORMAL
            };
        }

        /// <summary>Lets mouse input fall through to the window below.</summary>
        public void SetMousePassthrough(bool value) { if (Host != null) SDL_SetWindowMousePassthrough(Host.Window, value); }
        /// <summary>Constrains interactive resizing to an aspect ratio; 0 removes the constraint.</summary>
        public void SetAspectRatio(float ratio) { if (Host != null) SDL_SetWindowAspectRatio(Host.Window, ratio, ratio); }
        #endregion

        #region Showing and closing
        protected override void SetVisibleCore(bool value)
        {
            if (value && Host == null) { ShowCore(); return; }
            base.SetVisibleCore(value);
            if (Host == null) return;
            if (value) SDL_ShowWindow(Host.Window); else SDL_HideWindow(Host.Window);
        }

        private void ShowCore()
        {
            if (IsDisposed) throw new ObjectDisposedException(GetType().Name);
            Application.EnsureInitialized();
            CreateWindow();
            ForceVisible(true);
            closing = false;
            PerformLayout();
            CreateControl();
            if (!loaded) { loaded = true; OnLoad(EventArgs.Empty); }
            if (AutoSize) AdjustSize();
            SDL_SetWindowSize(Host.Window, Math.Max(1, Width), Math.Max(1, Height));
            OnVisibleChanged(EventArgs.Empty);
            if (PendingFocus is { } f && f.FindForm() == this) { PendingFocus = null; Host.SetFocus(f); }
            else if (Host.Focused == null) Host.FocusNext(null, true);
            Host.Show();
            OnShown(EventArgs.Empty);
        }

        public new void Show() => Visible = true;
        public void Show(IWin32Window owner) { Owner = (owner as Control)?.FindForm(); Visible = true; }
        public DialogResult ShowDialog() => ShowDialog(null);
        public DialogResult ShowDialog(IWin32Window owner)
        {
            Owner = (owner as Control)?.FindForm() ?? Owner ?? Application.ActiveModal ?? Application.OpenForms.Cast<Form>().FirstOrDefault();
            if (Owner == this) Owner = null;
            if (Owner is { Host: null }) Owner = null;
            ToolStripDropDown.CloseAll(ToolStripDropDownCloseReason.AppClicked);
            dialogResult = DialogResult.None;
            modal = true;
            Application.Modals.Add(this);
            try
            {
                ShowCore();
                Application.Loop(() => Host == null);
            }
            finally { modal = false; Application.Modals.Remove(this); }
            if (dialogResult == DialogResult.None) dialogResult = DialogResult.Cancel;
            Owner?.Activate();
            return dialogResult;
        }

        public void Activate() { if (Host != null) SDL_RaiseWindow(Host.Window); }
        public void Close() => CloseWith(CloseReason.UserClosing);

        private void CloseWith(CloseReason reason)
        {
            if (closing || Host == null) return;
            closing = true;
            if (modal && dialogResult == DialogResult.None) dialogResult = DialogResult.Cancel;
            var e = new FormClosingEventArgs(reason, false);
            OnFormClosing(e);
            if (e.Cancel) { closing = false; dialogResult = DialogResult.None; return; }
            Application.OpenForms.RemoveForm(this);
            Application.Modals.Remove(this);
            Host?.Close();
            ForceVisible(false);
            NotShown();
            OnFormClosed(new FormClosedEventArgs(reason));
            OnVisibleChanged(EventArgs.Empty);
            closing = false;
            if (!modal) Dispose();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && Host != null) { Application.OpenForms.RemoveForm(this); Host.Close(); }
            base.Dispose(disposing);
        }

        internal void RaiseActivated(bool active) { if (active) OnActivated(EventArgs.Empty); else OnDeactivate(EventArgs.Empty); }

        internal bool DialogKey(Keys key, WindowHost host)
        {
            Keys code = key & Keys.KeyCode;
            switch (code)
            {
                case Keys.Tab when (key & (Keys.Control | Keys.Alt)) == 0: return host.FocusNext(host.Focused, (key & Keys.Shift) == 0);
                case Keys.Enter when host.Focused is IButtonControl b and Control { Enabled: true }: b.PerformClick(); return true;
                case Keys.Enter when AcceptButton != null: AcceptButton.PerformClick(); return true;
                case Keys.Escape when CancelButton != null: CancelButton.PerformClick(); return true;
                default: return false;
            }
        }

        public void CenterToScreen() => StartPosition = FormStartPosition.CenterScreen;
        public void CenterToParent() => StartPosition = FormStartPosition.CenterParent;
        #endregion

        public event EventHandler Load, Shown, Activated, Deactivate, ResizeBegin, ResizeEnd, Closed;
        public event FormClosingEventHandler FormClosing;
        public event FormClosedEventHandler FormClosed;
        public event DpiChangedEventHandler DpiChanged;
        public event CancelEventHandler HelpButtonClicked;
        protected virtual void OnLoad(EventArgs e) => Load?.Invoke(this, e);
        protected virtual void OnShown(EventArgs e) => Shown?.Invoke(this, e);
        protected virtual void OnActivated(EventArgs e) => Activated?.Invoke(this, e);
        protected virtual void OnDeactivate(EventArgs e) => Deactivate?.Invoke(this, e);
        protected virtual void OnFormClosing(FormClosingEventArgs e) => FormClosing?.Invoke(this, e);
        protected virtual void OnFormClosed(FormClosedEventArgs e) { FormClosed?.Invoke(this, e); Closed?.Invoke(this, e); }
    }

    public sealed unsafe class Screen
    {
        public Rectangle Bounds { get; }
        public Rectangle WorkingArea { get; }
        public bool Primary { get; }
        public string DeviceName { get; }
        public int BitsPerPixel => 32;
        private Screen(SDL_DisplayID id, bool primary)
        {
            SDL_Rect r;
            SDL_GetDisplayBounds(id, &r);
            Bounds = new Rectangle(r.x, r.y, r.w, r.h);
            WorkingArea = SDL_GetDisplayUsableBounds(id, &r) ? new Rectangle(r.x, r.y, r.w, r.h) : Bounds;
            Primary = primary;
            DeviceName = SDL_GetDisplayName(id);
        }
        public static Screen[] AllScreens
        {
            get
            {
                Application.EnsureInitialized();
                using SDLArray<SDL_DisplayID> ids = SDL_GetDisplays();
                var list = new List<Screen>();
                for (int i = 0; ids != null && i < ids.Count; i++) list.Add(new Screen(ids[i], i == 0));
                return [.. list];
            }
        }
        public static Screen PrimaryScreen => AllScreens.FirstOrDefault();
        public static Screen FromRectangle(Rectangle r) => AllScreens.OrderByDescending(s => { var i = Rectangle.Intersect(s.Bounds, r); return (long)i.Width * i.Height; }).First();
        public static Screen FromPoint(Point p) => AllScreens.FirstOrDefault(s => s.Bounds.Contains(p)) ?? PrimaryScreen;
        public static Screen FromControl(Control c) => FromRectangle((c.FindForm() ?? c).Bounds);
    }
}
