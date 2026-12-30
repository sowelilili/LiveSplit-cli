using System.ComponentModel;
using System.Drawing;

namespace System.Windows.Forms
{
    [Flags]
    public enum Keys
    {
        None = 0, LButton = 1, RButton = 2, Cancel = 3, MButton = 4, XButton1 = 5, XButton2 = 6, Back = 8, Tab = 9, LineFeed = 10, Clear = 12, Return = 13, Enter = 13,
        ShiftKey = 16, ControlKey = 17, Menu = 18, Pause = 19, Capital = 20, CapsLock = 20, KanaMode = 21, HanjaMode = 25, Escape = 27, IMEConvert = 28, IMENonconvert = 29,
        Space = 32, Prior = 33, PageUp = 33, Next = 34, PageDown = 34, End = 35, Home = 36, Left = 37, Up = 38, Right = 39, Down = 40,
        Select = 41, Print = 42, Execute = 43, Snapshot = 44, PrintScreen = 44, Insert = 45, Delete = 46, Help = 47,
        D0 = 48, D1, D2, D3, D4, D5, D6, D7, D8, D9,
        A = 65, B, C, D, E, F, G, H, I, J, K, L, M, N, O, P, Q, R, S, T, U, V, W, X, Y, Z,
        LWin = 91, RWin = 92, Apps = 93, Sleep = 95,
        NumPad0 = 96, NumPad1, NumPad2, NumPad3, NumPad4, NumPad5, NumPad6, NumPad7, NumPad8, NumPad9,
        Multiply = 106, Add = 107, Separator = 108, Subtract = 109, Decimal = 110, Divide = 111,
        F1 = 112, F2, F3, F4, F5, F6, F7, F8, F9, F10, F11, F12, F13, F14, F15, F16, F17, F18, F19, F20, F21, F22, F23, F24,
        NumLock = 144, Scroll = 145, LShiftKey = 160, RShiftKey = 161, LControlKey = 162, RControlKey = 163, LMenu = 164, RMenu = 165,
        BrowserBack = 166, BrowserForward, BrowserRefresh, BrowserStop, BrowserSearch, BrowserFavorites, BrowserHome,
        VolumeMute = 173, VolumeDown, VolumeUp, MediaNextTrack, MediaPreviousTrack, MediaStop, MediaPlayPause, LaunchMail, SelectMedia, LaunchApplication1, LaunchApplication2,
        OemSemicolon = 186, Oem1 = 186, Oemplus = 187, Oemcomma = 188, OemMinus = 189, OemPeriod = 190, OemQuestion = 191, Oem2 = 191, Oemtilde = 192, Oem3 = 192,
        OemOpenBrackets = 219, Oem4 = 219, OemPipe = 220, Oem5 = 220, OemCloseBrackets = 221, Oem6 = 221, OemQuotes = 222, Oem7 = 222, Oem8 = 223, OemBackslash = 226, Oem102 = 226,
        ProcessKey = 229, Packet = 231, Attn = 246, Crsel, Exsel, EraseEof, Play, Zoom, NoName, Pa1, OemClear,
        KeyCode = 65535, Shift = 65536, Control = 131072, Alt = 262144, Modifiers = -65536
    }

    [Flags] public enum AnchorStyles { None = 0, Top = 1, Bottom = 2, Left = 4, Right = 8 }
    public enum DockStyle { None, Top, Bottom, Left, Right, Fill }
    public enum AutoSizeMode { GrowAndShrink, GrowOnly }
    public enum AutoScaleMode { None, Font, Dpi, Inherit }
    public enum AutoValidate { Inherit = -1, Disable, EnablePreventFocusChange, EnableAllowFocusChange }
    public enum BorderStyle { None, FixedSingle, Fixed3D }
    public enum FlatStyle { Flat, Popup, Standard, System }
    public enum CheckState { Unchecked, Checked, Indeterminate }
    public enum Appearance { Normal, Button }
    public enum HorizontalAlignment { Left, Right, Center }
    public enum Orientation { Horizontal, Vertical }
    public enum FixedPanel { None, Panel1, Panel2 }
    public enum FlowDirection { LeftToRight, TopDown, RightToLeft, BottomUp }
    public enum SizeType { AutoSize, Absolute, Percent }
    public enum TickStyle { None, TopLeft, BottomRight, Both }
    public enum ScrollBars { None, Horizontal, Vertical, Both }
    public enum RichTextBoxScrollBars { None, Horizontal, Vertical, Both, ForcedHorizontal = 17, ForcedVertical = 18, ForcedBoth = 19 }
    public enum ImageLayout { None, Tile, Center, Stretch, Zoom }
    public enum PictureBoxSizeMode { Normal, StretchImage, AutoSize, CenterImage, Zoom }
    public enum ComboBoxStyle { Simple, DropDown, DropDownList }
    public enum SelectionMode { None, One, MultiSimple, MultiExtended }
    public enum DrawMode { Normal, OwnerDrawFixed, OwnerDrawVariable }
    [Flags] public enum DrawItemState { None = 0, Selected = 1, Grayed = 2, Disabled = 4, Checked = 8, Focus = 16, Default = 32 }
    public enum AutoCompleteMode { None, Suggest, Append, SuggestAppend }
    public enum AutoCompleteSource { FileSystem = 1, HistoryList = 2, RecentlyUsedList = 4, AllUrl = 6, AllSystemSources = 7, FileSystemDirectories = 32, CustomSource = 64, None = 128, ListItems = 256 }
    public enum RightToLeft { No, Yes, Inherit }
    public enum LinkBehavior { SystemDefault, AlwaysUnderline, HoverUnderline, NeverUnderline }
    public enum TabAlignment { Top, Bottom, Left, Right }
    public enum FormBorderStyle { None, FixedSingle, Fixed3D, FixedDialog, Sizable, FixedToolWindow, SizableToolWindow }
    public enum FormStartPosition { Manual, CenterScreen, WindowsDefaultLocation, WindowsDefaultBounds, CenterParent }
    public enum FormWindowState { Normal, Minimized, Maximized }
    public enum SizeGripStyle { Auto, Show, Hide }
    public enum CloseReason { None, WindowsShutDown, MdiFormClosing, UserClosing, TaskManagerClosing, FormOwnerClosing, ApplicationExitCall }
    public enum DialogResult { None, OK, Cancel, Abort, Retry, Ignore, Yes, No, TryAgain = 10, Continue }
    public enum MessageBoxButtons { OK, OKCancel, AbortRetryIgnore, YesNoCancel, YesNo, RetryCancel }
    public enum MessageBoxIcon { None = 0, Error = 16, Hand = 16, Stop = 16, Question = 32, Exclamation = 48, Warning = 48, Asterisk = 64, Information = 64 }
    public enum MessageBoxDefaultButton { Button1 = 0, Button2 = 256, Button3 = 512 }
    [Flags] public enum MouseButtons { None = 0, Left = 0x100000, Right = 0x200000, Middle = 0x400000, XButton1 = 0x800000, XButton2 = 0x1000000 }
    [Flags] public enum DragDropEffects { None = 0, Copy = 1, Move = 2, Link = 4, Scroll = -2147483648, All = -2147483645 }
    [Flags]
    public enum ControlStyles
    {
        ContainerControl = 1, UserPaint = 2, Opaque = 4, ResizeRedraw = 16, FixedWidth = 32, FixedHeight = 64, StandardClick = 256, Selectable = 512, UserMouse = 1024,
        SupportsTransparentBackColor = 2048, StandardDoubleClick = 4096, AllPaintingInWmPaint = 8192, CacheText = 16384, EnableNotifyMessage = 32768, DoubleBuffer = 65536, OptimizedDoubleBuffer = 131072
    }
    [Flags]
    public enum TextFormatFlags
    {
        Default = 0, Left = 0, Top = 0, HorizontalCenter = 1, Right = 2, VerticalCenter = 4, Bottom = 8, WordBreak = 16, SingleLine = 32, ExpandTabs = 64, NoClipping = 256, ExternalLeading = 512,
        NoPrefix = 2048, Internal = 4096, TextBoxControl = 8192, PathEllipsis = 16384, EndEllipsis = 32768, ModifyString = 65536, RightToLeft = 131072, WordEllipsis = 262144,
        NoFullWidthCharacterBreak = 524288, HidePrefix = 1048576, PrefixOnly = 2097152, PreserveGraphicsClipping = 16777216, PreserveGraphicsTranslateTransform = 33554432, GlyphOverhangPadding = 0,
        NoPadding = 268435456, LeftAndRightPadding = 536870912
    }
    public enum ToolStripItemDisplayStyle { None, Text, Image, ImageAndText }
    public enum ToolStripDropDownCloseReason { AppFocusChange, AppClicked, ItemClicked, Keyboard, CloseCalled }
    public enum ToolTipIcon { None, Info, Warning, Error }
    public enum DataSourceUpdateMode { OnValidation, OnPropertyChanged, Never }
    public enum ControlUpdateMode { OnPropertyChanged, Never }
    public enum BoundsSpecified { None = 0, X = 1, Y = 2, Location = 3, Width = 4, Height = 8, Size = 12, All = 15 }

    public struct Padding : IEquatable<Padding>
    {
        public static readonly Padding Empty = new(0);
        public int Left { get; set; }
        public int Top { get; set; }
        public int Right { get; set; }
        public int Bottom { get; set; }
        public Padding(int all) { Left = Top = Right = Bottom = all; }
        public Padding(int left, int top, int right, int bottom) { Left = left; Top = top; Right = right; Bottom = bottom; }
        public int All { readonly get => Left == Top && Top == Right && Right == Bottom ? Left : -1; set => Left = Top = Right = Bottom = value; }
        public readonly int Horizontal => Left + Right;
        public readonly int Vertical => Top + Bottom;
        public readonly Size Size => new(Horizontal, Vertical);
        public readonly bool Equals(Padding o) => Left == o.Left && Top == o.Top && Right == o.Right && Bottom == o.Bottom;
        public override readonly bool Equals(object obj) => obj is Padding p && Equals(p);
        public override readonly int GetHashCode() => HashCode.Combine(Left, Top, Right, Bottom);
        public static bool operator ==(Padding a, Padding b) => a.Equals(b);
        public static bool operator !=(Padding a, Padding b) => !a.Equals(b);
    }

    public interface IWin32Window { IntPtr Handle { get; } }
    public interface IButtonControl { DialogResult DialogResult { get; set; } void NotifyDefault(bool value); void PerformClick(); }
    public interface IContainerControl { Control ActiveControl { get; set; } }

    public struct Message
    {
        public IntPtr HWnd { get; set; }
        public int Msg { get; set; }
        public IntPtr WParam { get; set; }
        public IntPtr LParam { get; set; }
        public IntPtr Result { get; set; }
    }

    public class CreateParams { public int Style { get; set; } public int ExStyle { get; set; } public int ClassStyle { get; set; } public string Caption { get; set; } public IntPtr Parent { get; set; } }

    public class MouseEventArgs(MouseButtons button, int clicks, int x, int y, int delta) : EventArgs
    {
        public MouseButtons Button { get; } = button;
        public int Clicks { get; } = clicks;
        public int X { get; } = x;
        public int Y { get; } = y;
        public int Delta { get; } = delta;
        public Point Location => new(X, Y);
    }
    public class HandledMouseEventArgs(MouseButtons b, int c, int x, int y, int d) : MouseEventArgs(b, c, x, y, d) { public bool Handled { get; set; } }

    public class KeyEventArgs(Keys keyData) : EventArgs
    {
        public Keys KeyData { get; } = keyData;
        public Keys KeyCode => KeyData & Keys.KeyCode;
        public int KeyValue => (int)KeyCode;
        public Keys Modifiers => KeyData & Keys.Modifiers;
        public bool Shift => (KeyData & Keys.Shift) != 0;
        public bool Control => (KeyData & Keys.Control) != 0;
        public bool Alt => (KeyData & Keys.Alt) != 0;
        public bool Handled { get; set; }
        public bool SuppressKeyPress { get; set { field = value; if (value) Handled = true; } }
    }
    public class PreviewKeyDownEventArgs(Keys keyData) : KeyEventArgs(keyData) { public bool IsInputKey { get; set; } }
    public class KeyPressEventArgs(char c) : EventArgs { public char KeyChar { get; set; } = c; public bool Handled { get; set; } }

    public class PaintEventArgs(Graphics g, Rectangle clip) : EventArgs, IDisposable
    {
        public Graphics Graphics { get; } = g;
        public Rectangle ClipRectangle { get; } = clip;
        public void Dispose() { }
    }
    public class DrawItemEventArgs(Graphics g, Font font, Rectangle rect, int index, DrawItemState state, Color fore = default, Color back = default) : EventArgs
    {
        public Graphics Graphics { get; } = g;
        public Font Font { get; } = font;
        public Rectangle Bounds { get; } = rect;
        public int Index { get; } = index;
        public DrawItemState State { get; } = state;
        public Color ForeColor => (State & DrawItemState.Selected) != 0 ? SystemColors.HighlightText : fore.IsEmpty ? SystemColors.WindowText : fore;
        public Color BackColor => (State & DrawItemState.Selected) != 0 ? SystemColors.Highlight : back.IsEmpty ? SystemColors.Window : back;
        public void DrawBackground() => Graphics.FillRectangle(new SolidBrush(BackColor), Bounds);
        public void DrawFocusRectangle() { }
    }
    public class MeasureItemEventArgs(Graphics g, int index, int height) : EventArgs { public Graphics Graphics { get; } = g; public int Index { get; } = index; public int ItemHeight { get; set; } = height; public int ItemWidth { get; set; } }
    public class LayoutEventArgs(Control c, string p) : EventArgs { public Control AffectedControl { get; } = c; public string AffectedProperty { get; } = p; }
    public class ControlEventArgs(Control c) : EventArgs { public Control Control { get; } = c; }
    public class FormClosingEventArgs(CloseReason reason, bool cancel) : CancelEventArgs(cancel) { public CloseReason CloseReason { get; } = reason; }
    public class FormClosedEventArgs(CloseReason reason) : EventArgs { public CloseReason CloseReason { get; } = reason; }
    public class LinkClickedEventArgs(string text) : EventArgs { public string LinkText { get; } = text; }
    public class LinkLabelLinkClickedEventArgs(LinkLabel.Link link, MouseButtons button = MouseButtons.Left) : EventArgs { public LinkLabel.Link Link { get; } = link; public MouseButtons Button { get; } = button; }
    public class ItemCheckEventArgs(int index, CheckState value, CheckState current) : EventArgs { public int Index { get; } = index; public CheckState NewValue { get; set; } = value; public CheckState CurrentValue { get; } = current; }
    public class ListControlConvertEventArgs(object value, Type type, object item) : ConvertEventArgs(value, type) { public object ListItem { get; } = item; }
    public class ConvertEventArgs(object value, Type type) : EventArgs { public object Value { get; set; } = value; public Type DesiredType { get; } = type; }
    public class SplitterEventArgs(int x, int y) : EventArgs { public int X { get; } = x; public int Y { get; } = y; }
    public enum TabControlAction { Selecting, Selected, Deselecting, Deselected }
    public class TabControlEventArgs(TabPage page, int index, TabControlAction action) : EventArgs { public TabPage TabPage { get; } = page; public int TabPageIndex { get; } = index; public TabControlAction Action { get; } = action; }
    public class TabControlCancelEventArgs(TabPage page, int index, bool cancel, TabControlAction action) : CancelEventArgs(cancel) { public TabPage TabPage { get; } = page; public int TabPageIndex { get; } = index; public TabControlAction Action { get; } = action; }
    public class ToolStripItemClickedEventArgs(ToolStripItem item) : EventArgs { public ToolStripItem ClickedItem { get; } = item; }
    public class ToolStripDropDownClosedEventArgs(ToolStripDropDownCloseReason r) : EventArgs { public ToolStripDropDownCloseReason CloseReason { get; } = r; }
    public class DpiChangedEventArgs(int o, int n, Rectangle r) : CancelEventArgs { public int DeviceDpiOld { get; } = o; public int DeviceDpiNew { get; } = n; public Rectangle SuggestedRectangle { get; } = r; }
    public class DragEventArgs(IDataObject data, int keyState, int x, int y, DragDropEffects allowed, DragDropEffects effect) : EventArgs
    {
        public IDataObject Data { get; } = data;
        public int KeyState { get; } = keyState;
        public int X { get; } = x;
        public int Y { get; } = y;
        public DragDropEffects AllowedEffect { get; } = allowed;
        public DragDropEffects Effect { get; set; } = effect;
    }

    public delegate void MouseEventHandler(object sender, MouseEventArgs e);
    public delegate void KeyEventHandler(object sender, KeyEventArgs e);
    public delegate void PreviewKeyDownEventHandler(object sender, PreviewKeyDownEventArgs e);
    public delegate void KeyPressEventHandler(object sender, KeyPressEventArgs e);
    public delegate void PaintEventHandler(object sender, PaintEventArgs e);
    public delegate void DrawItemEventHandler(object sender, DrawItemEventArgs e);
    public delegate void MeasureItemEventHandler(object sender, MeasureItemEventArgs e);
    public delegate void LayoutEventHandler(object sender, LayoutEventArgs e);
    public delegate void ControlEventHandler(object sender, ControlEventArgs e);
    public delegate void FormClosingEventHandler(object sender, FormClosingEventArgs e);
    public delegate void FormClosedEventHandler(object sender, FormClosedEventArgs e);
    public delegate void LinkClickedEventHandler(object sender, LinkClickedEventArgs e);
    public delegate void LinkLabelLinkClickedEventHandler(object sender, LinkLabelLinkClickedEventArgs e);
    public delegate void ItemCheckEventHandler(object sender, ItemCheckEventArgs e);
    public delegate void ListControlConvertEventHandler(object sender, ListControlConvertEventArgs e);
    public delegate void ConvertEventHandler(object sender, ConvertEventArgs e);
    public delegate void SplitterEventHandler(object sender, SplitterEventArgs e);
    public delegate void TabControlEventHandler(object sender, TabControlEventArgs e);
    public delegate void TabControlCancelEventHandler(object sender, TabControlCancelEventArgs e);
    public delegate void ToolStripItemClickedEventHandler(object sender, ToolStripItemClickedEventArgs e);
    public delegate void ToolStripDropDownClosedEventHandler(object sender, ToolStripDropDownClosedEventArgs e);
    public delegate void DpiChangedEventHandler(object sender, DpiChangedEventArgs e);
    public delegate void DragEventHandler(object sender, DragEventArgs e);
    public delegate void MethodInvoker();
}
