using SDL;
using SkiaSharp;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using static SDL.SDL3;

namespace System.Windows.Forms
{
    /// <summary>The OpenGL context shared by all windows. Falls back to CPU rendering when no context can be created.</summary>
    internal static unsafe class Gpu
    {
        public static GRContext Context { get; private set; }
        private static SDL_GLContextState* gl;
        private static bool tried;
        public static bool Available => Context != null;
        public static string Description { get; private set; } = "software";

        public static void SetAttributes()
        {
            SDL_GL_SetAttribute(SDL_GLAttr.SDL_GL_CONTEXT_PROFILE_MASK, SDL_GL_CONTEXT_PROFILE_CORE);
            SDL_GL_SetAttribute(SDL_GLAttr.SDL_GL_CONTEXT_MAJOR_VERSION, 3);
            SDL_GL_SetAttribute(SDL_GLAttr.SDL_GL_CONTEXT_MINOR_VERSION, 3);
            SDL_GL_SetAttribute(SDL_GLAttr.SDL_GL_RED_SIZE, 8);
            SDL_GL_SetAttribute(SDL_GLAttr.SDL_GL_GREEN_SIZE, 8);
            SDL_GL_SetAttribute(SDL_GLAttr.SDL_GL_BLUE_SIZE, 8);
            SDL_GL_SetAttribute(SDL_GLAttr.SDL_GL_ALPHA_SIZE, 8);
            SDL_GL_SetAttribute(SDL_GLAttr.SDL_GL_STENCIL_SIZE, 8);
            SDL_GL_SetAttribute(SDL_GLAttr.SDL_GL_DOUBLEBUFFER, 1);
        }

        public static bool MakeCurrent(SDL_Window* window)
        {
            if (!tried)
            {
                tried = true;
                gl = SDL_GL_CreateContext(window);
                if (gl != null && SDL_GL_MakeCurrent(window, gl))
                {
                    var getString = (delegate* unmanaged<uint, byte*>)SDL_GL_GetProcAddress("glGetString");
                    // Skia does not survive a context that cannot even tell its version.
                    GRGlInterface api = getString == null || getString(0x1F02) == null ? null : GRGlInterface.Create(name => SDL_GL_GetProcAddress(name));
                    Context = api == null ? null : GRContext.CreateGl(api);
                    if (Context != null) Description = Marshal.PtrToStringUTF8((IntPtr)getString(0x1F01)) + " / OpenGL " + Marshal.PtrToStringUTF8((IntPtr)getString(0x1F02));
                    Context?.SetResourceCacheLimit(96 * 1024 * 1024);
                }
                if (Context == null) Console.Error.WriteLine("LiveSplit: no OpenGL 3.3 context (" + SDL_GetError() + "), falling back to software rendering.");
            }
            return Context != null && SDL_GL_MakeCurrent(window, gl);
        }
    }

    /// <summary>
    /// Offscreen surface a window is painted to. With <c>linear</c> it stores 8 bit sRGB values but blends in linear light, which is what
    /// GDI+ does under CompositingQuality.GammaCorrected, including the rounding to 8 bits after every single draw call.
    /// </summary>
    internal sealed class RenderSurface : IDisposable
    {
        private static readonly SKColorSpace Srgb = SKColorSpace.CreateSrgb(), Linear = SKColorSpace.CreateSrgbLinear();
        public SKSurface Surface { get; }
        public int Width { get; }
        public int Height { get; }
        public bool IsLinear { get; }

        public RenderSurface(GRContext gpu, int width, int height, bool linear)
        {
            Width = width; Height = height; IsLinear = linear;
            SKImageInfo info = linear ? new SKImageInfo(width, height, SKColorType.Srgba8888, SKAlphaType.Premul, Linear) : new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Premul, Srgb);
            Surface = gpu != null ? SKSurface.Create(gpu, true, info) : null;
            Surface ??= SKSurface.Create(info);
            if (Surface == null) throw new InvalidOperationException($"Cannot create a {width}x{height} render surface.");
        }

        public void Dispose() => Surface.Dispose();
    }

    /// <summary>An SDL window (or popup) together with the control tree it displays.</summary>
    internal sealed unsafe class WindowHost
    {
        private static readonly Dictionary<SDL_WindowID, WindowHost> hosts = [];
        private static readonly Dictionary<IntPtr, WindowHost> byPointer = [];
        internal static IEnumerable<WindowHost> All => hosts.Values.ToArray();

        internal readonly SDL_Window* Window;
        internal readonly Control Root;
        internal readonly WindowHost Owner;
        internal readonly bool IsPopup;
        private readonly bool useGpu;
        private readonly SDL_WindowID id;
        private RenderSurface surface;
        private SKSurface screen;
        private Size screenSize;
        private bool dirty = true, closed;
        internal bool Active;
        internal bool Closed => closed;
        internal Action<int, int> Resized;
        private bool shown;

        internal static bool IsWayland { get; private set; }
        internal static void DetectDriver() => IsWayland = SDL_GetCurrentVideoDriver() == "wayland";

        public WindowHost(Control root, WindowHost owner, SDL_Window* window, bool popup)
        {
            if (window == null) throw new InvalidOperationException("Could not create a window: " + SDL_GetError());
            Root = root; Owner = owner; Window = window; IsPopup = popup;
            root.Host = this;
            // Asked once: drawing without OpenGL makes SDL add the flag for its own purposes.
            useGpu = (SDL_GetWindowFlags(window) & SDL_WindowFlags.SDL_WINDOW_OPENGL) != 0;
            id = SDL_GetWindowID(window);
            hosts[id] = this;
            byPointer[(IntPtr)window] = this;
        }

        public static WindowHost ForWindow(SDL_WindowID id) => hosts.TryGetValue(id, out WindowHost h) ? h : null;
        public static WindowHost ForPointer(SDL_Window* w) => byPointer.TryGetValue((IntPtr)w, out WindowHost h) ? h : null;

        internal float Density { get { float d = SDL_GetWindowPixelDensity(Window); return d > 0 ? d : 1; } }

        internal Point ScreenPosition
        {
            get
            {
                if (IsPopup) return PopupOrigin;
                int x, y;
                SDL_GetWindowPosition(Window, &x, &y);
                return new Point(x, y);
            }
        }
        internal Point PopupOrigin;

        internal void Show() { if (shown) return; shown = true; SDL_ShowWindow(Window); Invalidate(); }

        public void Close()
        {
            if (closed) return;
            closed = true;
            foreach (WindowHost h in All) if (h.Owner == this) h.Close();
            if (HoverHost == this) HoverHost = null;
            if (useGpu && Gpu.Available) Gpu.MakeCurrent(Window);
            screen?.Dispose();
            surface?.Dispose();
            hosts.Remove(id);
            byPointer.Remove((IntPtr)Window);
            Root.Host = null;
            // The context must stay current on some window for the resources of the others.
            SDL_DestroyWindow(Window);
        }

        #region Painting
        public void Invalidate() { dirty = true; }
        internal static bool AnyDirty => hosts.Values.Any(h => h.dirty && h.shown);
        internal static void PaintAll() { foreach (WindowHost h in All) if (h.dirty && h.shown && !h.closed) h.Paint(); }

        internal void Paint()
        {
            dirty = false;
            int w, h;
            SDL_GetWindowSizeInPixels(Window, &w, &h);
            if (w <= 0 || h <= 0) return;
            bool gpu = useGpu && Gpu.MakeCurrent(Window);
            var form = Root as Form;
            bool linear = form?.GammaCorrectedRendering ?? false;

            if (surface == null || surface.Width != w || surface.Height != h || surface.IsLinear != linear)
            {
                surface?.Dispose();
                surface = new RenderSurface(gpu ? Gpu.Context : null, w, h, linear);
            }

            RenderTo(Root, surface, Density);
            float opacity = form == null ? 1 : (float)Math.Clamp(form.Opacity, 0, 1);

            if (gpu)
            {
                if (screen == null || screenSize != new Size(w, h))
                {
                    screen?.Dispose();
                    screenSize = new Size(w, h);
                    int samples, stencil;
                    SDL_GL_GetAttribute(SDL_GLAttr.SDL_GL_MULTISAMPLESAMPLES, &samples);
                    SDL_GL_GetAttribute(SDL_GLAttr.SDL_GL_STENCIL_SIZE, &stencil);
                    var target = new GRBackendRenderTarget(w, h, samples, stencil, new GRGlFramebufferInfo(0, 0x8058));
                    screen = SKSurface.Create(Gpu.Context, target, GRSurfaceOrigin.BottomLeft, SKColorType.Rgba8888, SKColorSpace.CreateSrgb());
                }
                Present(screen.Canvas, opacity);
                Gpu.Context.Flush();
                SDL_GL_SetSwapInterval(0);
                SDL_GL_SwapWindow(Window);
            }
            else
            {
                SDL_Surface* s = SDL_GetWindowSurface(Window);
                if (s == null) return;
                using SKSurface target = SKSurface.Create(new SKImageInfo(s->w, s->h, SKColorType.Bgra8888, SKAlphaType.Premul, SKColorSpace.CreateSrgb()), s->pixels, s->pitch);
                Present(target.Canvas, opacity);
                target.Canvas.Flush();
                SDL_UpdateWindowSurface(Window);
            }
        }

        private void Present(SKCanvas canvas, float opacity)
        {
            using SKImage image = surface.Surface.Snapshot();
            using var paint = new SKPaint { BlendMode = SKBlendMode.Src };
            if (opacity < 1) paint.Color = SKColors.White.WithAlpha((byte)MathF.Round(opacity * 255));
            canvas.DrawImage(image, 0, 0, new SKSamplingOptions(SKFilterMode.Nearest), paint);
        }

        internal static void RenderTo(Control root, RenderSurface surface, float scale)
        {
            SKCanvas canvas = surface.Surface.Canvas;
            canvas.Clear(SKColors.Transparent);
            root.PaintTree(canvas, SKMatrix.CreateScale(scale, scale), new SKRectI(0, 0, surface.Width, surface.Height));
            canvas.Flush();
        }

        internal SKBitmap Capture()
        {
            using SKImage image = surface.Surface.Snapshot();
            var bitmap = new SKBitmap(new SKImageInfo(surface.Width, surface.Height, SKColorType.Bgra8888, SKAlphaType.Unpremul, SKColorSpace.CreateSrgb()));
            image.ReadPixels(bitmap.Info, bitmap.GetPixels(), bitmap.RowBytes, 0, 0);
            return bitmap;
        }
        #endregion

        #region Focus
        internal Control Focused;
        internal bool SetFocus(Control c)
        {
            if (c == Focused) return true;
            if (!c.CanFocus) return false;
            Control old = Focused;
            if (old != null && c.CausesValidation && !old.IsDisposed && !old.RaiseValidating()) return false;
            Focused = c;
            old?.RaiseLostFocus();
            if (Focused == c) c.RaiseGotFocus();
            Invalidate();
            return true;
        }

        internal bool FocusNext(Control from, bool forward)
        {
            List<Control> order = [];
            void Visit(Control parent)
            {
                foreach (Control c in parent.Controls.OrderBy(c => c.TabIndex))
                {
                    if (!c.OwnVisible || !c.Enabled) continue;
                    if (c.CanSelect && c.TabStop) order.Add(c);
                    if (c is not (UpDownBase or ComboBox)) Visit(c);
                }
            }
            Visit(Root);
            if (order.Count == 0) return false;
            int i = order.IndexOf(from);
            i = i < 0 ? (forward ? 0 : order.Count - 1) : (i + (forward ? 1 : -1) + order.Count) % order.Count;
            Control next = order[i];
            if (!SetFocus(next)) return false;
            if (next is TextBoxBase t) t.SelectAll();
            for (Control p = next.Parent; p != null; p = p.Parent) if (p is ScrollableControl { AutoScroll: true } sc) sc.ScrollControlIntoView(next);
            return true;
        }

        internal void ControlRemoved(Control c) => ControlHidden(c);
        internal void ControlHidden(Control c)
        {
            if (Focused != null && (Focused == c || c.Contains(Focused))) Focused = null;
            if (Captured != null && (Captured == c || c.Contains(Captured))) Captured = null;
            if (hover != null && (hover == c || c.Contains(hover))) hover = null;
        }

        internal void ActiveChanged(bool active)
        {
            if (Active == active) return;
            Active = active;
            if (Root is Form f) f.RaiseActivated(active);
            if (Focused != null) { if (active) Focused.RaiseGotFocus(); else Focused.RaiseLostFocus(); }
            Invalidate();
        }
        #endregion

        #region Mouse
        internal static MouseButtons PressedButtons;
        internal static Keys Modifiers;
        internal static PointF LastPointer;
        internal static WindowHost HoverHost;
        internal Control Captured;
        private Control hover;
        private long hoverSince;
        private bool hoverRaised;
        private Control lastClickControl;
        internal Point ClientPointer;

        private bool Blocked => Application.IsBlocked(this);

        private Control Target(Point p, out Point local)
        {
            if (Captured != null) { Point o = Captured.OriginInRoot(); local = new Point(p.X - o.X, p.Y - o.Y); return Captured; }
            Control c = Root.HitTest(p, out local);
            while (c is { Enabled: false } && c.Parent != null) { local = new Point(local.X + c.Left, local.Y + c.Top); c = c.Parent; }
            return c;
        }

        internal void MouseMoved(Point p)
        {
            ClientPointer = p;
            HoverHost = this;
            if (Blocked) return;
            Control c = Target(p, out Point local);
            if (c != hover)
            {
                Control old = hover;
                hover = c;
                hoverSince = Environment.TickCount64;
                hoverRaised = false;
                if (old is { IsDisposed: false }) old.RaiseMouseLeave();
                c?.RaiseMouseEnter();
                UpdateCursor();
            }
            c?.RaiseMouseMove(new MouseEventArgs(PressedButtons, 0, local.X, local.Y, 0));
        }

        internal void Tick()
        {
            if (hover != null && !hoverRaised && Environment.TickCount64 - hoverSince > 400)
            {
                hoverRaised = true;
                if (!hover.IsDisposed) { hover.RaiseMouseHover(); ToolTip.ShowFor(hover, this); }
            }
        }

        internal void MouseLeft()
        {
            Control old = hover;
            hover = null;
            if (HoverHost == this) HoverHost = null;
            if (old is { IsDisposed: false }) old.RaiseMouseLeave();
            ToolTip.HideAll();
        }

        internal void MouseButton(Point p, MouseButtons button, bool down, int clicks)
        {
            ClientPointer = p;
            ToolTip.HideAll();
            if (Blocked)
            {
                if (down) Application.ActiveModal?.Activate();
                return;
            }
            if (down) ToolStripDropDown.OutsideClick(this);
            Control c = Target(p, out Point local);
            if (c == null || !c.Enabled) return;
            if (down)
            {
                PressedButtons |= button;
                Captured = c;
                lastClickControl = clicks > 1 ? lastClickControl : c;
                Control f = c;
                while (f != null && !f.CanSelect) f = f.Parent;
                if (f != null && f != Focused && button == MouseButtons.Left && !IsPopup && !SetFocus(f)) { Captured = null; return; }
                c.RaiseMouseDown(new MouseEventArgs(button, clicks, local.X, local.Y, 0));
                if (clicks == 2 && lastClickControl == c) c.RaiseMouseDoubleClick(new MouseEventArgs(button, 2, local.X, local.Y, 0));
            }
            else
            {
                PressedButtons &= ~button;
                bool inside = new Rectangle(Point.Empty, c.Size).Contains(local);
                if (Captured == c && inside && !c.IsDisposed && button is MouseButtons.Left or MouseButtons.Middle or MouseButtons.Right)
                {
                    var args = new MouseEventArgs(button, Math.Max(1, clicks), local.X, local.Y, 0);
                    if (button == MouseButtons.Left || c is not ButtonBase) c.RaiseMouseClick(args);
                }
                if (PressedButtons == 0) Captured = null;
                if (c.IsDisposed) return;
                c.RaiseMouseUp(new MouseEventArgs(button, clicks, local.X, local.Y, 0));
                if (button == MouseButtons.Right && inside)
                {
                    for (Control m = c; m != null; m = m.Parent)
                        if (m.ContextMenuStrip != null && m is not Form) { m.ContextMenuStrip.Show(c, local); break; }
                }
                if (!closed) MouseMoved(p);
            }
        }

        internal void Wheel(Point p, int delta)
        {
            if (Blocked || Captured != null) return;
            Target(p, out Point local)?.RaiseMouseWheel(new HandledMouseEventArgs(MouseButtons.None, 0, local.X, local.Y, delta));
        }

        internal void UpdateCursor() { if (HoverHost == this) Cursor.Apply((Captured ?? hover)?.Cursor ?? Cursors.Default); }

        internal void FileDrop(Point p, string[] files)
        {
            if (Blocked) return;
            Control c = Root.HitTest(p, out _);
            while (c is { AllowDrop: false }) c = c.Parent;
            if (c == null) return;
            var data = new DataObject(DataFormats.FileDrop, files);
            Point s = Root.PointToScreen(p);
            var e = new DragEventArgs(data, 0, s.X, s.Y, DragDropEffects.All, DragDropEffects.None);
            c.RaiseDragEnter(e);
            if (e.Effect != DragDropEffects.None) c.RaiseDragDrop(e);
        }
        #endregion

        #region Keyboard
        /// <summary>Every key that reaches any LiveSplit window, for hotkeys without access to the keyboard device.</summary>
        internal static event Action<Keys> KeyPreview;
        private bool suppressText;

        internal void KeyDown(Keys key, bool repeat = false)
        {
            if (!repeat) KeyPreview?.Invoke(key);
            if (Blocked) return;
            suppressText = false;
            if (ToolStripDropDown.HandleKey(key)) { suppressText = true; return; }
            Control c = Focused is { IsDisposed: false } f && f.Visible ? f : Root;
            if (c.DoCmdKey(key)) { suppressText = true; return; }
            Keys code = key & Keys.KeyCode;
            bool dialogKey = code is Keys.Tab or Keys.Enter or Keys.Escape or Keys.Left or Keys.Right or Keys.Up or Keys.Down;
            bool wanted = !dialogKey || c.WantsKey(key);
            var form = Root as Form;
            if (!wanted && form != null && form.DialogKey(key, this)) { suppressText = true; return; }
            var e = new KeyEventArgs(key);
            if (form is { KeyPreview: true } && c != form) form.RaiseKeyDown(e);
            if (!e.Handled) c.RaiseKeyDown(e);
            suppressText = e.SuppressKeyPress || (key & (Keys.Control | Keys.Alt)) is not Keys.None and not (Keys.Control | Keys.Alt);
        }

        internal void KeyUp(Keys key)
        {
            if (Blocked) return;
            Control c = Focused is { IsDisposed: false } f ? f : Root;
            var e = new KeyEventArgs(key);
            if (Root is Form { KeyPreview: true } form && c != form) form.RaiseKeyUp(e);
            if (!e.Handled) c.RaiseKeyUp(e);
        }

        internal void TextInput(string text)
        {
            if (Blocked || suppressText || string.IsNullOrEmpty(text)) return;
            Control c = Focused is { IsDisposed: false } f ? f : Root;
            foreach (char ch in text)
            {
                var e = new KeyPressEventArgs(ch);
                c.RaiseKeyPress(e);
                if (!e.Handled) (c as ITextInput)?.InsertChar(e.KeyChar);
            }
        }
        #endregion
    }

    internal interface ITextInput { void InsertChar(char c); }
}
