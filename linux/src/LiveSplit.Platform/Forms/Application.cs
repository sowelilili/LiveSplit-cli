using SDL;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using static SDL.SDL3;

namespace System.Windows.Forms
{
    public class FormCollection : ReadOnlyCollectionBase
    {
        internal void AddForm(Form f) { if (!InnerList.Contains(f)) InnerList.Add(f); }
        internal void RemoveForm(Form f) => InnerList.Remove(f);
        public Form this[int i] => (Form)InnerList[i];
        public Form this[string name] => InnerList.Cast<Form>().FirstOrDefault(f => f.Name == name);
    }

    public static class Application
    {
        private static int uiThread;
        private static bool initialized, exiting;
        private static uint wakeEvent;
        private static readonly ConcurrentQueue<Action> queue = new();
        internal static readonly List<Form> Modals = [];
        public static FormCollection OpenForms { get; } = [];
        public static string ExecutablePath => Path.Combine(AppContext.BaseDirectory, "LiveSplit.dll");
        public static string StartupPath => AppContext.BaseDirectory;
        public static string ProductName => "LiveSplit";
        public static string ProductVersion => Assembly.GetEntryAssembly()?.GetName().Version?.ToString() ?? "1.0";
        public static string CompanyName => "LiveSplit";
        public static event EventHandler ApplicationExit;
        public static event EventHandler Idle;
        public static event ThreadExceptionEventHandler ThreadException;
        /// <summary>Set by tests to drive the message loop without a user.</summary>
        internal static Action FrameHook;

        public static bool IsUIThread => uiThread == 0 || Environment.CurrentManagedThreadId == uiThread;
        public static bool MessageLoop => uiThread != 0;
        public static void EnableVisualStyles() { }
        public static void SetCompatibleTextRenderingDefault(bool v) { }
        public static void SetUnhandledExceptionMode(UnhandledExceptionMode m) { }

        private static readonly List<PosixSignalRegistration> signals = [];
        private static bool asked;

        internal static void EnsureInitialized()
        {
            if (initialized) return;
            initialized = true;
            uiThread = Environment.CurrentManagedThreadId;
            SDL_SetHint("SDL_APP_ID", "org.livesplit.LiveSplit");
            SDL_SetHint("SDL_APP_NAME", "LiveSplit");
            SDL_SetHint("SDL_VIDEO_ALLOW_SCREENSAVER", "1");
            SDL_SetHint("SDL_VIDEO_WAYLAND_ALLOW_LIBDECOR", "1");
            SDL_SetHint("SDL_JOYSTICK_ALLOW_BACKGROUND_EVENTS", "1");
            SDL_SetHint("SDL_MOUSE_FOCUS_CLICKTHROUGH", "1");
            SDL_SetHint("SDL_QUIT_ON_LAST_WINDOW_CLOSE", "0");
            // .NET would end the program without saving anything, for example when logging out.
            SDL_SetHint("SDL_NO_SIGNAL_HANDLERS", "1");
            foreach (PosixSignal signal in new[] { PosixSignal.SIGTERM, PosixSignal.SIGINT, PosixSignal.SIGHUP })
            {
                signals.Add(PosixSignalRegistration.Create(signal, c =>
                {
                    c.Cancel = !asked && Modals.Count == 0;   // the second time, or while a dialog is open, it just ends
                    asked = true;
                    SDL_Event quit = default;
                    quit.type = (uint)SDL_EventType.SDL_EVENT_QUIT;
                    unsafe { SDL_PushEvent(&quit); }
                }));
            }
            // EGL works with every current driver; GLX contexts can come without usable entry points.
            SDL_SetHint("SDL_VIDEO_FORCE_EGL", "1");
            SDL_SetHint("SDL_VIDEO_X11_NET_WM_BYPASS_COMPOSITOR", "0");
            if (!SDL_Init(SDL_InitFlags.SDL_INIT_VIDEO)) throw new InvalidOperationException("Could not connect to a display server: " + SDL_GetError());
            wakeEvent = SDL_RegisterEvents(1);
            WindowHost.DetectDriver();
            Gpu.SetAttributes();
            SynchronizationContext.SetSynchronizationContext(new UiContext());
        }

        private sealed class UiContext : SynchronizationContext
        {
            public override void Post(SendOrPostCallback d, object state) => Application.Post(() => d(state));
            public override void Send(SendOrPostCallback d, object state) => Application.Send(() => d(state), null);
            public override SynchronizationContext CreateCopy() => this;
        }

        #region Cross-thread calls
        private sealed class PostResult : IAsyncResult
        {
            public readonly ManualResetEventSlim Done = new();
            public object Result;
            public ExceptionDispatchInfo Error;
            public object AsyncState => null;
            public WaitHandle AsyncWaitHandle => Done.WaitHandle;
            public bool CompletedSynchronously => false;
            public bool IsCompleted => Done.IsSet;
        }

        private static object Call(Delegate d, object[] args)
        {
            if (d is Action a) { a(); return null; }
            try { return d.DynamicInvoke(args); }
            catch (TargetInvocationException e) { ExceptionDispatchInfo.Capture(e.InnerException ?? e).Throw(); throw; }
        }

        internal static void Post(Action a) { queue.Enqueue(a); Wake(); }

        internal static IAsyncResult Post(Delegate d, object[] args)
        {
            var r = new PostResult();
            Post(() =>
            {
                try { r.Result = Call(d, args); }
                catch (Exception e) { r.Error = ExceptionDispatchInfo.Capture(e); Unhandled(e); }
                finally { r.Done.Set(); }
            });
            return r;
        }

        internal static object Send(Delegate d, object[] args)
        {
            if (IsUIThread) return Call(d, args);
            if (exiting) throw new ObjectDisposedException("TimerForm");
            var r = new PostResult();
            queue.Enqueue(() =>
            {
                try { r.Result = Call(d, args); }
                catch (Exception e) { r.Error = ExceptionDispatchInfo.Capture(e); }
                finally { r.Done.Set(); }
            });
            Wake();
            while (!r.Done.Wait(500)) if (exiting) throw new ObjectDisposedException("TimerForm");
            r.Error?.Throw();
            return r.Result;
        }

        private static int wakePending;
        private static unsafe void Wake()
        {
            if (!initialized || Interlocked.Exchange(ref wakePending, 1) == 1) return;
            SDL_Event e = default;
            e.type = wakeEvent;
            SDL_PushEvent(&e);
        }

        private static void RunQueue()
        {
            Interlocked.Exchange(ref wakePending, 0);
            // Only what is queued now; work that keeps re-posting itself must not starve the windows.
            for (int n = queue.Count; n > 0 && queue.TryDequeue(out Action a); n--)
            {
                try { a(); } catch (Exception e) { Unhandled(e); }
            }
        }

        private static void Unhandled(Exception e)
        {
            if (ThreadException != null) ThreadException(null, new ThreadExceptionEventArgs(e));
            else Console.Error.WriteLine(e);
        }
        #endregion

        #region Message loop
        internal static Form ActiveModal => Modals.Count > 0 ? Modals[^1] : null;
        internal static bool IsBlocked(WindowHost host)
        {
            Form modal = ActiveModal;
            if (modal?.Host == null) return false;
            for (WindowHost h = host; h != null; h = h.IsPopup ? h.Owner : null) if (h == modal.Host) return false;
            return true;
        }

        public static void Run(Form form)
        {
            EnsureInitialized();
            form.Show();
            bool done = false;
            form.FormClosed += (_, _) => done = true;
            Loop(() => done || exiting);
            exiting = true;
            ApplicationExit?.Invoke(null, EventArgs.Empty);
            foreach (WindowHost h in WindowHost.All) h.Close();
            SDL_Quit();
        }

        internal static void Loop(Func<bool> until) { while (!until()) Step(true); }
        public static void DoEvents() { if (initialized && IsUIThread) Step(false); }
        public static void Exit() { exiting = true; Wake(); }
        public static void ExitThread() => Exit();

        private static unsafe void Step(bool wait)
        {
            int timeout = 0;
            if (wait)
            {
                timeout = Timer.NextDue();
                if (!queue.IsEmpty || WindowHost.AnyDirty) timeout = 0;
                timeout = Math.Min(timeout, FrameHook != null ? 5 : 100);
            }
            SDL_Event e;
            if (timeout > 0 ? SDL_WaitEventTimeout(&e, timeout) : SDL_PollEvent(&e))
            {
                do Guard(&e); while (SDL_PollEvent(&e));
            }
            RunQueue();
            Timer.RunDue();
            WindowHost.HoverHost?.Tick();
            FrameHook?.Invoke();
            Idle?.Invoke(null, EventArgs.Empty);
            WindowHost.PaintAll();
        }

        private static unsafe void Guard(SDL_Event* e)
        {
            try { Dispatch(e); } catch (Exception ex) { Unhandled(ex); }
        }

        private static readonly List<string> dropped = [];

        private static unsafe void Dispatch(SDL_Event* e)
        {
            switch (e->Type)
            {
                case SDL_EventType.SDL_EVENT_QUIT:
                    (Modals.Count == 0 ? OpenForms.Cast<Form>().FirstOrDefault() : null)?.Close();
                    break;
                case SDL_EventType.SDL_EVENT_WINDOW_CLOSE_REQUESTED:
                    if (WindowHost.ForWindow(e->window.windowID) is { } close && !IsBlocked(close)) (close.Root as Form)?.Close();
                    break;
                case SDL_EventType.SDL_EVENT_WINDOW_RESIZED:
                    if (WindowHost.ForWindow(e->window.windowID) is { } resized) { resized.Resized?.Invoke(e->window.data1, e->window.data2); resized.Invalidate(); }
                    break;
                case SDL_EventType.SDL_EVENT_WINDOW_MOVED:
                    if (WindowHost.ForWindow(e->window.windowID)?.Root is Form moved) moved.HostMoved(new Point(e->window.data1, e->window.data2));
                    break;
                case SDL_EventType.SDL_EVENT_WINDOW_EXPOSED:
                case SDL_EventType.SDL_EVENT_WINDOW_PIXEL_SIZE_CHANGED:
                case SDL_EventType.SDL_EVENT_WINDOW_DISPLAY_SCALE_CHANGED:
                    WindowHost.ForWindow(e->window.windowID)?.Invalidate();
                    break;
                case SDL_EventType.SDL_EVENT_WINDOW_FOCUS_GAINED:
                    WindowHost.ForWindow(e->window.windowID)?.ActiveChanged(true);
                    break;
                case SDL_EventType.SDL_EVENT_WINDOW_FOCUS_LOST:
                    if (WindowHost.ForWindow(e->window.windowID) is { } lost)
                    {
                        lost.ActiveChanged(false);
                        Post(() => { if (!WindowHost.All.Any(h => h.Active)) ToolStripDropDown.CloseAll(ToolStripDropDownCloseReason.AppFocusChange); });
                    }
                    break;
                case SDL_EventType.SDL_EVENT_WINDOW_MOUSE_LEAVE:
                    WindowHost.ForWindow(e->window.windowID)?.MouseLeft();
                    break;
                case SDL_EventType.SDL_EVENT_MOUSE_MOTION:
                    WindowHost.ForWindow(e->motion.windowID)?.MouseMoved(new Point((int)MathF.Floor(e->motion.x), (int)MathF.Floor(e->motion.y)));
                    break;
                case SDL_EventType.SDL_EVENT_MOUSE_BUTTON_DOWN:
                case SDL_EventType.SDL_EVENT_MOUSE_BUTTON_UP:
                    MouseButtons button = e->button.button switch { 1 => MouseButtons.Left, 2 => MouseButtons.Middle, 3 => MouseButtons.Right, 4 => MouseButtons.XButton1, _ => MouseButtons.XButton2 };
                    WindowHost.ForWindow(e->button.windowID)?.MouseButton(new Point((int)MathF.Floor(e->button.x), (int)MathF.Floor(e->button.y)), button, e->button.down, e->button.clicks);
                    break;
                case SDL_EventType.SDL_EVENT_MOUSE_WHEEL:
                    WindowHost.ForWindow(e->wheel.windowID)?.Wheel(new Point((int)e->wheel.mouse_x, (int)e->wheel.mouse_y), (int)MathF.Round(e->wheel.y * 120));
                    break;
                case SDL_EventType.SDL_EVENT_KEY_DOWN:
                case SDL_EventType.SDL_EVENT_KEY_UP:
                    WindowHost.Modifiers = KeyMap.Modifiers(e->key.mod);
                    Keys key = KeyMap.FromSdl(e->key.key, e->key.scancode);
                    WindowHost host = WindowHost.ForWindow(e->key.windowID);
                    if (host is { IsPopup: true }) while (host.IsPopup && host.Owner != null) host = host.Owner;
                    if (key != Keys.None) { if (e->key.down) host?.KeyDown(key | WindowHost.Modifiers, e->key.repeat); else host?.KeyUp(key | WindowHost.Modifiers); }
                    break;
                case SDL_EventType.SDL_EVENT_TEXT_INPUT:
                    WindowHost t = WindowHost.ForWindow(e->text.windowID);
                    if (t is { IsPopup: true }) while (t.IsPopup && t.Owner != null) t = t.Owner;
                    t?.TextInput(e->text.GetText());
                    break;
                case SDL_EventType.SDL_EVENT_DROP_BEGIN: dropped.Clear(); break;
                case SDL_EventType.SDL_EVENT_DROP_FILE: dropped.Add(e->drop.GetData()); break;
                case SDL_EventType.SDL_EVENT_DROP_COMPLETE:
                    if (dropped.Count > 0) WindowHost.ForWindow(e->drop.windowID)?.FileDrop(new Point((int)e->drop.x, (int)e->drop.y), [.. dropped]);
                    break;
                default:
                    ExtraEvents?.Invoke((IntPtr)e);
                    break;
            }
        }
        internal static Action<IntPtr> ExtraEvents;
        #endregion
    }

    public enum UnhandledExceptionMode { Automatic, ThrowException, CatchException }

    public class Timer : ComponentModel.Component
    {
        private static readonly List<Timer> active = [];
        private long due;
        public Timer() { }
        public Timer(ComponentModel.IContainer c) => c.Add(this);
        public int Interval { get; set; } = 100;
        public object Tag { get; set; }
        public bool Enabled
        {
            get => active.Contains(this);
            set { active.Remove(this); if (value) { due = Environment.TickCount64 + Interval; active.Add(this); } }
        }
        public void Start() => Enabled = true;
        public void Stop() => Enabled = false;
        public event EventHandler Tick;
        protected override void Dispose(bool disposing) { Stop(); base.Dispose(disposing); }
        internal static int NextDue() => active.Count == 0 ? 1000 : (int)Math.Clamp(active.Min(t => t.due) - Environment.TickCount64, 0, 1000);
        internal static void RunDue()
        {
            long now = Environment.TickCount64;
            foreach (Timer t in active.Where(t => t.due <= now).ToArray())
            {
                t.due = now + Math.Max(1, t.Interval);
                t.Tick?.Invoke(t, EventArgs.Empty);
            }
        }
    }

    internal static class KeyMap
    {
        private static readonly Dictionary<SDL_Keycode, Keys> map = Build();
        private static Dictionary<SDL_Keycode, Keys> Build()
        {
            var d = new Dictionary<SDL_Keycode, Keys>
            {
                [SDL_Keycode.SDLK_RETURN] = Keys.Enter, [SDL_Keycode.SDLK_KP_ENTER] = Keys.Enter, [SDL_Keycode.SDLK_ESCAPE] = Keys.Escape, [SDL_Keycode.SDLK_BACKSPACE] = Keys.Back,
                [SDL_Keycode.SDLK_TAB] = Keys.Tab, [SDL_Keycode.SDLK_SPACE] = Keys.Space, [SDL_Keycode.SDLK_COMMA] = Keys.Oemcomma, [SDL_Keycode.SDLK_MINUS] = Keys.OemMinus,
                [SDL_Keycode.SDLK_PERIOD] = Keys.OemPeriod, [SDL_Keycode.SDLK_SLASH] = Keys.OemQuestion, [SDL_Keycode.SDLK_SEMICOLON] = Keys.OemSemicolon, [SDL_Keycode.SDLK_EQUALS] = Keys.Oemplus,
                [SDL_Keycode.SDLK_PLUS] = Keys.Oemplus, [SDL_Keycode.SDLK_LEFTBRACKET] = Keys.OemOpenBrackets, [SDL_Keycode.SDLK_RIGHTBRACKET] = Keys.OemCloseBrackets, [SDL_Keycode.SDLK_BACKSLASH] = Keys.OemPipe,
                [SDL_Keycode.SDLK_GRAVE] = Keys.Oemtilde, [SDL_Keycode.SDLK_APOSTROPHE] = Keys.OemQuotes, [SDL_Keycode.SDLK_DELETE] = Keys.Delete, [SDL_Keycode.SDLK_CAPSLOCK] = Keys.CapsLock,
                [SDL_Keycode.SDLK_PRINTSCREEN] = Keys.PrintScreen, [SDL_Keycode.SDLK_SCROLLLOCK] = Keys.Scroll, [SDL_Keycode.SDLK_PAUSE] = Keys.Pause, [SDL_Keycode.SDLK_INSERT] = Keys.Insert,
                [SDL_Keycode.SDLK_HOME] = Keys.Home, [SDL_Keycode.SDLK_PAGEUP] = Keys.PageUp, [SDL_Keycode.SDLK_END] = Keys.End, [SDL_Keycode.SDLK_PAGEDOWN] = Keys.PageDown,
                [SDL_Keycode.SDLK_RIGHT] = Keys.Right, [SDL_Keycode.SDLK_LEFT] = Keys.Left, [SDL_Keycode.SDLK_DOWN] = Keys.Down, [SDL_Keycode.SDLK_UP] = Keys.Up,
                [SDL_Keycode.SDLK_NUMLOCKCLEAR] = Keys.NumLock, [SDL_Keycode.SDLK_KP_DIVIDE] = Keys.Divide, [SDL_Keycode.SDLK_KP_MULTIPLY] = Keys.Multiply, [SDL_Keycode.SDLK_KP_MINUS] = Keys.Subtract,
                [SDL_Keycode.SDLK_KP_PLUS] = Keys.Add, [SDL_Keycode.SDLK_KP_PERIOD] = Keys.Decimal, [SDL_Keycode.SDLK_KP_0] = Keys.NumPad0,
                [SDL_Keycode.SDLK_LCTRL] = Keys.ControlKey, [SDL_Keycode.SDLK_RCTRL] = Keys.ControlKey, [SDL_Keycode.SDLK_LSHIFT] = Keys.ShiftKey, [SDL_Keycode.SDLK_RSHIFT] = Keys.ShiftKey,
                [SDL_Keycode.SDLK_LALT] = Keys.Menu, [SDL_Keycode.SDLK_RALT] = Keys.Menu, [SDL_Keycode.SDLK_LGUI] = Keys.LWin, [SDL_Keycode.SDLK_RGUI] = Keys.RWin, [SDL_Keycode.SDLK_APPLICATION] = Keys.Apps,
                [SDL_Keycode.SDLK_MUTE] = Keys.VolumeMute, [SDL_Keycode.SDLK_VOLUMEUP] = Keys.VolumeUp, [SDL_Keycode.SDLK_VOLUMEDOWN] = Keys.VolumeDown,
                [SDL_Keycode.SDLK_MEDIA_NEXT_TRACK] = Keys.MediaNextTrack, [SDL_Keycode.SDLK_MEDIA_PREVIOUS_TRACK] = Keys.MediaPreviousTrack, [SDL_Keycode.SDLK_MEDIA_STOP] = Keys.MediaStop,
                [SDL_Keycode.SDLK_MEDIA_PLAY_PAUSE] = Keys.MediaPlayPause,
            };
            for (int i = 0; i < 26; i++) d[(SDL_Keycode)((uint)SDL_Keycode.SDLK_A + (uint)i)] = Keys.A + i;
            for (int i = 0; i < 10; i++) d[(SDL_Keycode)((uint)SDL_Keycode.SDLK_0 + (uint)i)] = Keys.D0 + i;
            for (int i = 0; i < 9; i++) d[(SDL_Keycode)((uint)SDL_Keycode.SDLK_KP_1 + (uint)i)] = Keys.NumPad1 + i;
            for (int i = 0; i < 12; i++) d[(SDL_Keycode)((uint)SDL_Keycode.SDLK_F1 + (uint)i)] = Keys.F1 + i;
            for (int i = 0; i < 12; i++) d[(SDL_Keycode)((uint)SDL_Keycode.SDLK_F13 + (uint)i)] = Keys.F13 + i;
            return d;
        }

        public static Keys FromSdl(SDL_Keycode key, SDL_Scancode scan)
        {
            if (scan == SDL_Scancode.SDL_SCANCODE_NONUSBACKSLASH) return Keys.OemBackslash;
            if (map.TryGetValue(key, out Keys k)) return k;
            // Layouts without Latin letters: fall back to the position on a US keyboard, as Windows does.
            return FromScancodeUs(scan);
        }

        private static Keys FromScancodeUs(SDL_Scancode s)
        {
            int n = (int)s;
            if (n is >= 4 and <= 29) return Keys.A + (n - 4);
            if (n is >= 30 and <= 38) return Keys.D1 + (n - 30);
            return s switch
            {
                SDL_Scancode.SDL_SCANCODE_0 => Keys.D0, SDL_Scancode.SDL_SCANCODE_MINUS => Keys.OemMinus, SDL_Scancode.SDL_SCANCODE_EQUALS => Keys.Oemplus,
                SDL_Scancode.SDL_SCANCODE_LEFTBRACKET => Keys.OemOpenBrackets, SDL_Scancode.SDL_SCANCODE_RIGHTBRACKET => Keys.OemCloseBrackets, SDL_Scancode.SDL_SCANCODE_BACKSLASH => Keys.OemPipe,
                SDL_Scancode.SDL_SCANCODE_SEMICOLON => Keys.OemSemicolon, SDL_Scancode.SDL_SCANCODE_APOSTROPHE => Keys.OemQuotes, SDL_Scancode.SDL_SCANCODE_GRAVE => Keys.Oemtilde,
                SDL_Scancode.SDL_SCANCODE_COMMA => Keys.Oemcomma, SDL_Scancode.SDL_SCANCODE_PERIOD => Keys.OemPeriod, SDL_Scancode.SDL_SCANCODE_SLASH => Keys.OemQuestion, _ => Keys.None
            };
        }

        /// <summary>The key a scancode produces on the current keyboard layout. Used by the global hotkeys.</summary>
        public static Keys FromScancode(SDL_Scancode s) => FromSdl(SDL_GetKeyFromScancode(s, SDL_Keymod.SDL_KMOD_NONE, false), s);

        public static Keys Modifiers(SDL_Keymod m)
        {
            Keys k = Keys.None;
            if ((m & SDL_Keymod.SDL_KMOD_CTRL) != 0) k |= Keys.Control;
            if ((m & SDL_Keymod.SDL_KMOD_SHIFT) != 0) k |= Keys.Shift;
            if ((m & SDL_Keymod.SDL_KMOD_ALT) != 0) k |= Keys.Alt;
            return k;
        }
    }
}
