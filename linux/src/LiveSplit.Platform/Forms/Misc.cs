using SDL;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using static SDL.SDL3;

namespace System.Windows.Forms
{
    /// <summary>A borderless popup window (menu, drop-down list, tooltip) positioned relative to a control.</summary>
    internal sealed unsafe class PopupHost
    {
        public WindowHost Host { get; }
        public Control Root { get; }
        public PopupHost(Control root, Control anchor, Point at, bool tooltip = false)
        {
            Root = root;
            WindowHost parent = anchor.FindHost();
            Point o = anchor.OriginInRoot();
            int x = o.X + at.X, y = o.Y + at.Y;
            if (!WindowHost.IsWayland)
            {
                // The compositor keeps popups on screen under Wayland; here it has to be done by hand.
                Point s = parent.ScreenPosition;
                Rectangle area = Screen.FromPoint(new Point(s.X + x, s.Y + y)).WorkingArea;
                x = Math.Max(area.X - s.X, Math.Min(x, area.Right - s.X - root.Width));
                y = Math.Max(area.Y - s.Y, Math.Min(y, area.Bottom - s.Y - root.Height));
            }
            SDL_WindowFlags flags = SDL_WindowFlags.SDL_WINDOW_HIDDEN | SDL_WindowFlags.SDL_WINDOW_OPENGL | SDL_WindowFlags.SDL_WINDOW_HIGH_PIXEL_DENSITY | (tooltip ? SDL_WindowFlags.SDL_WINDOW_TOOLTIP : SDL_WindowFlags.SDL_WINDOW_POPUP_MENU);
            if ((SDL_GetWindowFlags(parent.Window) & SDL_WindowFlags.SDL_WINDOW_OPENGL) == 0) flags &= ~SDL_WindowFlags.SDL_WINDOW_OPENGL;
            SDL_Window* w = SDL_CreatePopupWindow(parent.Window, x, y, Math.Max(1, root.Width), Math.Max(1, root.Height), flags);
            // Video drivers without popups, such as the one used for tests.
            if (w == null) w = SDL_CreateWindow("", Math.Max(1, root.Width), Math.Max(1, root.Height), (flags & ~(SDL_WindowFlags.SDL_WINDOW_TOOLTIP | SDL_WindowFlags.SDL_WINDOW_POPUP_MENU)) | SDL_WindowFlags.SDL_WINDOW_BORDERLESS);
            Host = new WindowHost(root, parent, w, true) { PopupOrigin = new Point(parent.ScreenPosition.X + x, parent.ScreenPosition.Y + y) };
            root.CreateControl();
            root.PerformLayout();
            Host.Show();
        }
        public void Close() { Root.NotShown(); Host.Close(); }
        public void Resize() => SDL_SetWindowSize(Host.Window, Root.Width, Root.Height);
    }

    public sealed unsafe class Cursor : IDisposable
    {
        internal readonly SDL_SystemCursor Kind;
        private SDL_Cursor* native;
        private static Cursor applied;
        internal Cursor(SDL_SystemCursor kind) => Kind = kind;
        public Cursor(IntPtr handle) => Kind = SDL_SystemCursor.SDL_SYSTEM_CURSOR_CROSSHAIR;
        public IntPtr Handle => (IntPtr)native;
        public static Cursor Current { get => applied ?? Cursors.Default; set => Apply(value ?? Cursors.Default); }
        public static Point Position
        {
            get
            {
                float x, y;
                if (WindowHost.IsWayland && WindowHost.HoverHost is { } h) { Point s = h.ScreenPosition; return new Point(s.X + h.ClientPointer.X, s.Y + h.ClientPointer.Y); }
                SDL_GetGlobalMouseState(&x, &y);
                return new Point((int)x, (int)y);
            }
            set { }
        }
        internal static void Apply(Cursor c)
        {
            if (applied == c || !Application.MessageLoop) return;
            applied = c;
            if (c.native == null) c.native = SDL_CreateSystemCursor(c.Kind);
            if (c.native != null) SDL_SetCursor(c.native);
        }
        public static void Show() { }
        public static void Hide() { }
        public void Dispose() { }
    }

    public static class Cursors
    {
        public static Cursor Default { get; } = new(SDL_SystemCursor.SDL_SYSTEM_CURSOR_DEFAULT);
        public static Cursor Arrow => Default;
        public static Cursor WaitCursor { get; } = new(SDL_SystemCursor.SDL_SYSTEM_CURSOR_WAIT);
        public static Cursor AppStarting => WaitCursor;
        public static Cursor Hand { get; } = new(SDL_SystemCursor.SDL_SYSTEM_CURSOR_POINTER);
        public static Cursor IBeam { get; } = new(SDL_SystemCursor.SDL_SYSTEM_CURSOR_TEXT);
        public static Cursor Cross { get; } = new(SDL_SystemCursor.SDL_SYSTEM_CURSOR_CROSSHAIR);
        public static Cursor SizeAll { get; } = new(SDL_SystemCursor.SDL_SYSTEM_CURSOR_MOVE);
        public static Cursor SizeNS { get; } = new(SDL_SystemCursor.SDL_SYSTEM_CURSOR_NS_RESIZE);
        public static Cursor SizeWE { get; } = new(SDL_SystemCursor.SDL_SYSTEM_CURSOR_EW_RESIZE);
        public static Cursor VSplit { get; } = new(SDL_SystemCursor.SDL_SYSTEM_CURSOR_COL_RESIZE);
        public static Cursor HSplit { get; } = new(SDL_SystemCursor.SDL_SYSTEM_CURSOR_ROW_RESIZE);
        public static Cursor No { get; } = new(SDL_SystemCursor.SDL_SYSTEM_CURSOR_NOT_ALLOWED);
    }

    public static class SystemInformation
    {
        public static int MouseWheelScrollLines => 3;
        public static int MouseWheelScrollDelta => 120;
        public static int VerticalScrollBarWidth => ScrollBarPainter.Width;
        public static int HorizontalScrollBarHeight => ScrollBarPainter.Width;
        public static int DoubleClickTime => 500;
        public static Size BorderSize => new(1, 1);
        public static bool TerminalServerSession => false;
    }

    public static class DataFormats
    {
        public const string Text = "Text", UnicodeText = "UnicodeText", FileDrop = "FileDrop", Bitmap = "Bitmap", StringFormat = "System.String", Html = "HTML Format";
    }

    public interface IDataObject
    {
        object GetData(string format);
        object GetData(string format, bool autoConvert);
        object GetData(Type format);
        bool GetDataPresent(string format);
        bool GetDataPresent(Type format);
        string[] GetFormats();
        void SetData(string format, object data);
        void SetData(object data);
    }

    public class DataObject : IDataObject
    {
        private readonly Dictionary<string, object> data = [];
        public DataObject() { }
        public DataObject(object o) => SetData(o);
        public DataObject(string format, object o) => SetData(format, o);
        private static string Normalize(string f) => f is DataFormats.UnicodeText or DataFormats.StringFormat ? DataFormats.Text : f;
        public object GetData(string format) => data.GetValueOrDefault(Normalize(format));
        public object GetData(string format, bool autoConvert) => GetData(format);
        public object GetData(Type t) => data.Values.FirstOrDefault(t.IsInstanceOfType);
        public bool GetDataPresent(string format) => data.ContainsKey(Normalize(format));
        public bool GetDataPresent(Type t) => GetData(t) != null;
        public string[] GetFormats() => [.. data.Keys];
        public void SetData(string format, object o) => data[Normalize(format)] = o;
        public void SetData(object o) => data[o is string ? DataFormats.Text : o is Image ? DataFormats.Bitmap : o.GetType().FullName] = o;
        public void SetImage(Image i) => SetData(i);
        public void SetText(string s) => SetData(s);
        public string GetText() => GetData(DataFormats.Text) as string ?? "";
    }

    public static unsafe class Clipboard
    {
        private static byte[] png;
        private static GCHandle pinned;
        public static void SetText(string text) { Application.EnsureInitialized(); SDL_SetClipboardText(text ?? ""); }
        public static string GetText() { Application.EnsureInitialized(); return SDL_GetClipboardText() ?? ""; }
        public static bool ContainsText() { Application.EnsureInitialized(); return SDL_HasClipboardText(); }
        public static bool ContainsImage() => GetImage() != null;
        public static Image GetImage()
        {
            Application.EnsureInitialized();
            UIntPtr size;
            IntPtr p = SDL_GetClipboardData("image/png", &size);
            if (p == IntPtr.Zero) return null;
            var bytes = new byte[(int)size];
            Marshal.Copy(p, bytes, 0, bytes.Length);
            SDL_free(p);
            try { return Image.FromBytes(bytes); } catch (ArgumentException) { return null; }
        }
        [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
        private static IntPtr Provide(IntPtr user, byte* mime, UIntPtr* size) { *size = (UIntPtr)(png?.Length ?? 0); return pinned.IsAllocated ? pinned.AddrOfPinnedObject() : IntPtr.Zero; }
        public static void SetImage(Image image)
        {
            Application.EnsureInitialized();
            byte[] data = image.ToBytes(Drawing.Imaging.ImageFormat.Png);
            if (pinned.IsAllocated) pinned.Free();
            png = data;
            pinned = GCHandle.Alloc(png, GCHandleType.Pinned);
            SDL_SetClipboardData(&Provide, null, IntPtr.Zero, "image/png");
        }
        public static void SetDataObject(object o) => SetDataObject(o, false);
        public static void SetDataObject(object o, bool copy)
        {
            if (o is DataObject d) { if (d.GetData(DataFormats.Bitmap) is Image i) SetImage(i); else SetText(d.GetText()); }
            else if (o is Image img) SetImage(img);
            else SetText(o?.ToString());
        }
        public static void SetDataObject(object o, bool copy, int retries, int delay) => SetDataObject(o, copy);
        public static IDataObject GetDataObject()
        {
            var d = new DataObject();
            if (ContainsText()) d.SetText(GetText()); else if (GetImage() is { } i) d.SetImage(i);
            return d;
        }
        public static void Clear() => SetText("");
    }

    public static class MessageBox
    {
        public static DialogResult Show(string text) => Show(null, text, "");
        public static DialogResult Show(string text, string caption, MessageBoxButtons b = MessageBoxButtons.OK, MessageBoxIcon i = MessageBoxIcon.None, MessageBoxDefaultButton d = MessageBoxDefaultButton.Button1) => Show(null, text, caption, b, i, d);
        public static DialogResult Show(IWin32Window owner, string text, string caption = "", MessageBoxButtons buttons = MessageBoxButtons.OK, MessageBoxIcon icon = MessageBoxIcon.None, MessageBoxDefaultButton def = MessageBoxDefaultButton.Button1)
        {
            if (!Application.IsUIThread) return (DialogResult)Application.Send(() => Show(owner, text, caption, buttons, icon, def), null);
            using var form = new Form { Text = caption, FormBorderStyle = FormBorderStyle.FixedDialog, StartPosition = FormStartPosition.CenterParent, BackColor = Color.White, Name = "MessageBox", MaximizeBox = false, MinimizeBox = false };
            (string, DialogResult)[] set = buttons switch
            {
                MessageBoxButtons.OKCancel => [("OK", DialogResult.OK), ("Cancel", DialogResult.Cancel)],
                MessageBoxButtons.YesNo => [("Yes", DialogResult.Yes), ("No", DialogResult.No)],
                MessageBoxButtons.YesNoCancel => [("Yes", DialogResult.Yes), ("No", DialogResult.No), ("Cancel", DialogResult.Cancel)],
                MessageBoxButtons.RetryCancel => [("Retry", DialogResult.Retry), ("Cancel", DialogResult.Cancel)],
                MessageBoxButtons.AbortRetryIgnore => [("Abort", DialogResult.Abort), ("Retry", DialogResult.Retry), ("Ignore", DialogResult.Ignore)],
                _ => [("OK", DialogResult.OK)]
            };
            int left = icon == MessageBoxIcon.None ? 14 : 58;
            Size s = TextRenderer.MeasureText(text, SystemFonts.DefaultFont, new Size(420, 0), TextFormatFlags.WordBreak);
            var label = new Label { Text = text, UseMnemonic = false, Location = new Point(left, 24), Size = new Size(s.Width + 4, s.Height) };
            int width = Math.Max(left + s.Width + 30, (set.Length * 84) + 30), bodyHeight = Math.Max(s.Height, icon == MessageBoxIcon.None ? 0 : 32) + 48;
            form.ClientSize = new Size(width, bodyHeight + 46);
            form.Controls.Add(label);
            if (icon != MessageBoxIcon.None)
                form.Controls.Add(new PictureBox
                {
                    Image = (icon switch { MessageBoxIcon.Error => SystemIcons.Error, MessageBoxIcon.Question => SystemIcons.Question, MessageBoxIcon.Warning => SystemIcons.Warning, _ => SystemIcons.Information }).ToBitmap(),
                    SizeMode = PictureBoxSizeMode.Zoom, Bounds = new Rectangle(14, 20, 32, 32)
                });
            var bar = new Panel { BackColor = SystemColors.Control, Bounds = new Rectangle(0, bodyHeight, width, 46) };
            form.Controls.Add(bar);
            for (int i = 0; i < set.Length; i++)
            {
                var b = new Button { Text = set[i].Item1, DialogResult = set[i].Item2, Bounds = new Rectangle(width - ((set.Length - i) * 84) - 8, 12, 76, 23), TabIndex = i };
                bar.Controls.Add(b);
                if (i == (int)def / 256) { form.AcceptButton = b; form.PendingFocus = b; }
                if (set[i].Item2 == DialogResult.Cancel || set.Length == 1) form.CancelButton = b;
            }
            DialogResult result = form.ShowDialog(owner);
            return result == DialogResult.Cancel && set.Length == 1 ? DialogResult.OK : result == DialogResult.Cancel && buttons == MessageBoxButtons.YesNo ? DialogResult.No : result;
        }
    }

    public abstract class CommonDialog : Component
    {
        public DialogResult ShowDialog() => ShowDialog(null);
        public abstract DialogResult ShowDialog(IWin32Window owner);
    }

    public abstract unsafe class FileDialog : CommonDialog
    {
        public string FileName { get; set; } = "";
        public string[] FileNames { get; private set; } = [];
        public string Filter { get; set; } = "";
        public int FilterIndex { get; set; } = 1;
        public string InitialDirectory { get; set; } = "";
        public string Title { get; set; } = "";
        public string DefaultExt { get; set; } = "";
        public bool AddExtension { get; set; } = true;
        public bool RestoreDirectory { get; set; }
        public bool CheckFileExists { get; set; }
        public bool CheckPathExists { get; set; }
        public bool ValidateNames { get; set; }
        public string SafeFileName => Path.GetFileName(FileName);
        public event CancelEventHandler FileOk;
        private protected abstract bool Saving { get; }
        private protected virtual bool Many => false;
        /// <summary>Answers file dialogs without a user; for tests.</summary>
        internal static Func<FileDialog, string> AutoAnswer;

        private static FileDialog pending;
        private static string[] answer;
        private static string error;
        [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
        private static void Done(IntPtr user, byte** files, int filter)
        {
            var list = new List<string>();
            if (files == null) error = SDL_GetError();
            else for (int i = 0; files[i] != null; i++) list.Add(Marshal.PtrToStringUTF8((IntPtr)files[i]));
            answer = [.. list];
            Application.Post(() => { });
        }

        public override DialogResult ShowDialog(IWin32Window owner)
        {
            Application.EnsureInitialized();
            string[] parts = Filter.Split('|', StringSplitOptions.RemoveEmptyEntries);
            string firstExt = parts.Length > 1 ? parts[1].Split(';')[0].Trim().TrimStart('*').TrimStart('.') : "";
            if (AutoAnswer != null) answer = AutoAnswer(this) is { } a ? [a] : [];
            else
            {
                Form f = (owner as Control)?.FindForm() ?? Application.ActiveModal ?? Form.ActiveForm;
                int count = parts.Length / 2;
                var memory = new List<IntPtr>();
                IntPtr Utf8(string s) { IntPtr p = Marshal.StringToCoTaskMemUTF8(s); memory.Add(p); return p; }
                var filters = (SDL_DialogFileFilter*)NativeMemory.AllocZeroed((nuint)Math.Max(1, count), (nuint)sizeof(SDL_DialogFileFilter));
                for (int i = 0; i < count; i++)
                {
                    string pattern = string.Join(';', parts[(i * 2) + 1].Split(';').Select(x => x.Trim()).Select(x => x is "*.*" or "*" ? "*" : x.TrimStart('*').TrimStart('.')));
                    filters[i].name = (byte*)Utf8(parts[i * 2]);
                    filters[i].pattern = (byte*)Utf8(pattern.Contains('*') ? "*" : pattern);
                }
                string start = !string.IsNullOrEmpty(InitialDirectory) && Directory.Exists(InitialDirectory) ? InitialDirectory + "/" : Directory.GetCurrentDirectory() == AppContext.BaseDirectory.TrimEnd('/') ? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) + "/" : null;
                if (Saving && !string.IsNullOrEmpty(FileName)) start = (start ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) + "/") + (Path.HasExtension(FileName) || firstExt.Length == 0 ? FileName : FileName + "." + firstExt);
                pending = this; answer = null; error = null;
                SDL_Window* w = f?.Host == null ? null : f.Host.Window;
                if (Saving) SDL_ShowSaveFileDialog(&Done, IntPtr.Zero, w, filters, count, start);
                else SDL_ShowOpenFileDialog(&Done, IntPtr.Zero, w, filters, count, start, Many);
                Application.Loop(() => answer != null);
                foreach (IntPtr p in memory) Marshal.FreeCoTaskMem(p);
                NativeMemory.Free(filters);
                if (error != null) MessageBox.Show(owner, "The file dialog could not be opened. Install xdg-desktop-portal or zenity.\n\n" + error, "LiveSplit", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            if (answer.Length == 0) return DialogResult.Cancel;
            if (Saving && AddExtension && !Path.HasExtension(answer[0]) && firstExt.Length > 0 && firstExt != "*") answer[0] += "." + firstExt;
            FileNames = answer;
            FileName = answer[0];
            var e = new CancelEventArgs();
            FileOk?.Invoke(this, e);
            return e.Cancel ? DialogResult.Cancel : DialogResult.OK;
        }
    }
    public sealed class OpenFileDialog : FileDialog { public bool Multiselect { get; set; } private protected override bool Saving => false; private protected override bool Many => Multiselect; public Stream OpenFile() => File.OpenRead(FileName); }
    public sealed class SaveFileDialog : FileDialog { public bool OverwritePrompt { get; set; } = true; public bool CreatePrompt { get; set; } private protected override bool Saving => true; public Stream OpenFile() => File.Create(FileName); }
}

namespace System.Media
{
    public class SystemSound { public void Play() { try { Console.Write('\a'); } catch (IOException) { } } }
    public static class SystemSounds { public static SystemSound Hand { get; } = new(); public static SystemSound Beep => Hand; public static SystemSound Asterisk => Hand; public static SystemSound Exclamation => Hand; public static SystemSound Question => Hand; }
}
