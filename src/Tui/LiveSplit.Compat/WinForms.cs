// A headless object model of the Windows Forms controls LiveSplit's settings pages and dialogs are made of.
// Nothing in here draws. Controls keep their properties, bindings and events, which is all that's needed for the
// original pages to work, and for the terminal frontend to turn any control tree into a terminal form.

using System;
using System.Collections;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Reflection;

using LiveSplit.Compat;

namespace System.Windows.Forms
{
    public enum DialogResult { None, OK, Cancel, Abort, Retry, Ignore, Yes, No }
    public enum MessageBoxButtons { OK, OKCancel, AbortRetryIgnore, YesNoCancel, YesNo, RetryCancel }
    public enum MessageBoxIcon { None = 0, Hand = 16, Error = 16, Stop = 16, Question = 32, Warning = 48, Exclamation = 48, Information = 64, Asterisk = 64 }
    public enum MessageBoxDefaultButton { Button1, Button2, Button3 }
    public enum DockStyle { None, Top, Bottom, Left, Right, Fill }
    [Flags] public enum AnchorStyles { None = 0, Top = 1, Bottom = 2, Left = 4, Right = 8 }
    public enum AutoSizeMode { GrowAndShrink, GrowOnly }
    public enum AutoScaleMode { None, Font, Dpi, Inherit }
    public enum FlatStyle { Flat, Popup, Standard, System }
    public enum SizeType { AutoSize, Absolute, Percent }
    public enum ComboBoxStyle { Simple, DropDown, DropDownList }
    public enum CheckState { Unchecked, Checked, Indeterminate }
    public enum TickStyle { None, TopLeft, BottomRight, Both }
    public enum Orientation { Horizontal, Vertical }
    public enum RightToLeft { No, Yes, Inherit }
    public enum BorderStyle { None, FixedSingle, Fixed3D }
    public enum FormBorderStyle { None, FixedSingle, Fixed3D, FixedDialog, Sizable, FixedToolWindow, SizableToolWindow }
    public enum FormStartPosition { Manual, CenterScreen, WindowsDefaultLocation, WindowsDefaultBounds, CenterParent }
    public enum SizeGripStyle { Auto, Show, Hide }
    public enum FormWindowState { Normal, Minimized, Maximized }
    public enum PictureBoxSizeMode { Normal, StretchImage, AutoSize, CenterImage, Zoom }
    public enum FlowDirection { LeftToRight, TopDown, RightToLeft, BottomUp }
    public enum HorizontalAlignment { Left, Right, Center }
    public enum ScrollBars { None, Horizontal, Vertical, Both }
    public enum DataSourceUpdateMode { OnValidation, OnPropertyChanged, Never }
    public enum ImageLayout { None, Tile, Center, Stretch, Zoom }
    public enum AutoCompleteMode { None, Suggest, Append, SuggestAppend }
    public enum AutoCompleteSource { None, CustomSource, ListItems }
    public enum CloseReason { None, WindowsShutDown, MdiFormClosing, UserClosing, TaskManagerClosing, FormOwnerClosing, ApplicationExitCall }
    public enum ScrollEventType { SmallDecrement, SmallIncrement, ThumbPosition, EndScroll }
    [Flags] public enum MouseButtons { None = 0, Left = 0x100000, Right = 0x200000, Middle = 0x400000 }
    [Flags] public enum DragDropEffects { None = 0, Copy = 1, Move = 2, Link = 4, All = -2147483645 }
    [Flags] public enum TextFormatFlags { Default = 0, NoPadding = 0x10000000, WordBreak = 16, SingleLine = 32, VerticalCenter = 4, HorizontalCenter = 1, Right = 2, EndEllipsis = 32768 }
    public enum TreeViewAction { Unknown, ByKeyboard, ByMouse, Collapse, Expand }
    public enum TableLayoutPanelGrowStyle { FixedSize, AddRows, AddColumns }
    public enum TableLayoutPanelCellBorderStyle { None, Single }

    public delegate void KeyEventHandler(object sender, KeyEventArgs e);
    public delegate void KeyPressEventHandler(object sender, KeyPressEventArgs e);
    public delegate void MouseEventHandler(object sender, MouseEventArgs e);
    public delegate void PaintEventHandler(object sender, PaintEventArgs e);
    public delegate void DragEventHandler(object sender, DragEventArgs e);
    public delegate void FormClosingEventHandler(object sender, FormClosingEventArgs e);
    public delegate void FormClosedEventHandler(object sender, FormClosedEventArgs e);
    public delegate void LinkLabelLinkClickedEventHandler(object sender, LinkLabelLinkClickedEventArgs e);
    public delegate void ListControlConvertEventHandler(object sender, ListControlConvertEventArgs e);
    public delegate void TreeViewEventHandler(object sender, TreeViewEventArgs e);
    public delegate void TreeViewCancelEventHandler(object sender, TreeViewCancelEventArgs e);
    public delegate void TreeNodeMouseClickEventHandler(object sender, TreeNodeMouseClickEventArgs e);
    public delegate void ScrollEventHandler(object sender, ScrollEventArgs e);
    public delegate void LinkClickedEventHandler(object sender, LinkClickedEventArgs e);

    public class KeyPressEventArgs(char c) : EventArgs { public char KeyChar { get; set; } = c; public bool Handled { get; set; } }
    public class MouseEventArgs(MouseButtons button, int clicks, int x, int y, int delta) : EventArgs
    {
        public MouseButtons Button { get; } = button;
        public int Clicks { get; } = clicks;
        public int X { get; } = x;
        public int Y { get; } = y;
        public int Delta { get; } = delta;
        public Point Location => new(X, Y);
    }
    public class PaintEventArgs(Graphics g, Rectangle clip) : EventArgs { public Graphics Graphics { get; } = g; public Rectangle ClipRectangle { get; } = clip; }
    public interface IDataObject { object GetData(string format); object GetData(Type type); object GetData(string format, bool convert); bool GetDataPresent(string format); }
    public static class DataFormats { public const string FileDrop = "FileDrop", Text = "Text", Bitmap = "Bitmap"; }
    public class DragEventArgs : EventArgs { public IDataObject Data { get; init; } public DragDropEffects Effect { get; set; } public DragDropEffects AllowedEffect { get; init; } public int X { get; init; } public int Y { get; init; } }
    public class FormClosingEventArgs(CloseReason reason, bool cancel) : CancelEventArgs(cancel) { public CloseReason CloseReason { get; } = reason; }
    public class FormClosedEventArgs(CloseReason reason) : EventArgs { public CloseReason CloseReason { get; } = reason; }
    public class LinkLabelLinkClickedEventArgs(LinkLabel.Link link) : EventArgs { public LinkLabel.Link Link { get; } = link; public MouseButtons Button => MouseButtons.Left; }
    public class LinkClickedEventArgs(string text) : EventArgs { public string LinkText { get; } = text; }
    public class ListControlConvertEventArgs(object value, Type type, object item) : EventArgs { public object Value { get; set; } = value; public Type DesiredType { get; } = type; public object ListItem { get; } = item; }
    public class TreeViewEventArgs(TreeNode node, TreeViewAction action = 0) : EventArgs { public TreeNode Node { get; } = node; public TreeViewAction Action { get; } = action; }
    public class TreeViewCancelEventArgs(TreeNode node, bool cancel, TreeViewAction action) : CancelEventArgs(cancel) { public TreeNode Node { get; } = node; public TreeViewAction Action { get; } = action; }
    public class TreeNodeMouseClickEventArgs(TreeNode node, MouseButtons b, int c, int x, int y) : MouseEventArgs(b, c, x, y, 0) { public TreeNode Node { get; } = node; }
    public class ScrollEventArgs(ScrollEventType type, int value) : EventArgs { public ScrollEventType Type { get; } = type; public int NewValue { get; } = value; }

    public class KeyEventArgs(Keys data) : EventArgs
    {
        public Keys KeyData { get; } = data;
        public Keys KeyCode => KeyData & Keys.KeyCode;
        public Keys Modifiers => KeyData & Keys.Modifiers;
        public int KeyValue => (int)KeyCode;
        public bool Alt => KeyData.HasFlag(Keys.Alt);
        public bool Shift => KeyData.HasFlag(Keys.Shift);
        public bool Control => KeyData.HasFlag(Keys.Control);
        public bool Handled { get; set; }
        public bool SuppressKeyPress { get; set; }
    }

    public struct Padding(int left, int top, int right, int bottom)
    {
        public int Left = left, Top = top, Right = right, Bottom = bottom;
        public Padding(int all) : this(all, all, all, all) { }
        public readonly int Horizontal => Left + Right;
        public readonly int Vertical => Top + Bottom;
        public static readonly Padding Empty = new(0);
    }

    public sealed class Cursor { public static Cursor Current { get; set; } = new(); }
    public static class Cursors { public static Cursor Default { get; } = new(); public static Cursor WaitCursor => Default; public static Cursor Arrow => Default; public static Cursor Hand => Default; public static Cursor SizeAll => Default; }

    public interface IWin32Window { IntPtr Handle { get; } }
    public interface IContainerControl { }

    public sealed class Binding(string property, object source, string member)
    {
        public string PropertyName { get; } = property;
        public object DataSource { get; } = source;
        public string DataMember { get; } = member;
        public Binding(string property, object source, string member, bool formatting, DataSourceUpdateMode mode) : this(property, source, member) { }
        internal Control Control;

        public delegate void ConvertHandler(object sender, ConvertEventArgs e);
        public event ConvertEventHandler Format;
        public event ConvertEventHandler Parse;

        private PropertyInfo Source => Find(DataSource.GetType(), DataMember);

        /// <summary>Settings hide properties of the control they are on, like Height, so the most derived one counts.</summary>
        private static PropertyInfo Find(Type type, string name)
        {
            PropertyInfo property = null;
            for (; type != null && property == null; type = type.BaseType)
            {
                property = type.GetProperty(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly);
            }

            return property;
        }

        /// <summary>Source to control.</summary>
        public void ReadValue()
        {
            PropertyInfo target = Find(Control.GetType(), PropertyName);
            object value = Source?.GetValue(DataSource);
            if (Format != null)
            {
                var args = new ConvertEventArgs(value, target.PropertyType);
                Format(this, args);
                value = args.Value;
            }

            try
            {
                Control.Pulling++;
                target.SetValue(Control, Coerce(value, target.PropertyType));
            }
            finally
            {
                Control.Pulling--;
            }
        }

        /// <summary>Control to source.</summary>
        public void WriteValue()
        {
            PropertyInfo source = Source;
            if (source?.CanWrite != true)
            {
                return;
            }

            object value = Find(Control.GetType(), PropertyName).GetValue(Control);
            if (Parse != null)
            {
                var args = new ConvertEventArgs(value, source.PropertyType);
                Parse(this, args);
                value = args.Value;
            }

            try
            {
                source.SetValue(DataSource, Coerce(value, source.PropertyType));
            }
            catch (Exception ex) when (ex is FormatException or InvalidCastException or ArgumentException)
            {
                // The same thing happens in Windows Forms: invalid input never reaches the data source.
            }
        }

        private static object Coerce(object value, Type type)
        {
            if (value == null || type.IsInstanceOfType(value))
            {
                return value;
            }

            type = Nullable.GetUnderlyingType(type) ?? type;
            if (type == typeof(string))
            {
                return Convert.ToString(value, CultureInfo.CurrentCulture);
            }

            return type.IsEnum
                ? value is string s ? Enum.Parse(type, s) : Enum.ToObject(type, value)
                : Convert.ChangeType(value, type, CultureInfo.CurrentCulture);
        }
    }

    public delegate void ConvertEventHandler(object sender, ConvertEventArgs e);
    public class ConvertEventArgs(object value, Type desired) : EventArgs { public object Value { get; set; } = value; public Type DesiredType { get; } = desired; }

    public sealed class ControlBindingsCollection(Control owner) : IEnumerable<Binding>
    {
        private readonly List<Binding> list = [];
        public int Count => list.Count;
        public Binding this[string property] => list.FirstOrDefault(x => x.PropertyName == property);

        public Binding Add(Binding binding)
        {
            binding.Control = owner;
            list.Add(binding);
            try
            {
                binding.ReadValue();
            }
            catch (Exception)
            {
                // The source may not be ready until the page is actually shown, when it is read again.
            }

            return binding;
        }

        public Binding Add(string property, object source, string member) => Add(new Binding(property, source, member));
        public Binding Add(string property, object source, string member, bool formatting) => Add(property, source, member);
        public Binding Add(string property, object source, string member, bool formatting, DataSourceUpdateMode mode) => Add(property, source, member);
        public Binding Add(string property, object source, string member, bool formatting, DataSourceUpdateMode mode, object nullValue) => Add(property, source, member);
        public void Clear() => list.Clear();
        public void Remove(Binding binding) => list.Remove(binding);
        public IEnumerator<Binding> GetEnumerator() => list.GetEnumerator();
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }

    public class Control : Component, IWin32Window, ISynchronizeInvoke
    {
        internal int Pulling;

        public class ControlCollection(Control owner) : IList<Control>
        {
            protected readonly List<Control> list = [];
            public virtual void Add(Control control)
            {
                if (control == null)
                {
                    return;
                }

                control.Parent?.Controls.Remove(control);
                control.Parent = owner;
                list.Add(control);
            }
            public void AddRange(Control[] controls) { foreach (Control c in controls) { Add(c); } }
            public bool Remove(Control control) { if (list.Remove(control)) { control.Parent = null; return true; } return false; }
            public void RemoveAt(int index) => Remove(list[index]);
            public void Clear() { foreach (Control c in list) { c.Parent = null; } list.Clear(); }
            public bool Contains(Control control) => list.Contains(control);
            public int IndexOf(Control control) => list.IndexOf(control);
            public void Insert(int index, Control control) { control.Parent = owner; list.Insert(index, control); }
            public void CopyTo(Control[] array, int index) => list.CopyTo(array, index);
            public void SetChildIndex(Control control, int index) { if (list.Remove(control)) { list.Insert(Math.Min(index, list.Count), control); } }
            public int GetChildIndex(Control control) => list.IndexOf(control);
            public Control[] Find(string key, bool all) => [.. list.SelectMany(x => all ? x.Controls.Find(key, true).Prepend(x) : [x]).Where(x => x.Name == key)];
            public int Count => list.Count;
            public bool IsReadOnly => false;
            public Control this[int index] { get => list[index]; set => list[index] = value; }
            public Control this[string name] => list.FirstOrDefault(x => x.Name == name);
            public IEnumerator<Control> GetEnumerator() => list.GetEnumerator();
            IEnumerator IEnumerable.GetEnumerator() => list.GetEnumerator();
        }

        public Control()
        {
            Controls = CreateControlsInstance();
            DataBindings = new ControlBindingsCollection(this);
        }

        protected virtual ControlCollection CreateControlsInstance() => new(this);

        public ControlCollection Controls { get; }
        public ControlBindingsCollection DataBindings { get; }
        public Control Parent { get; set; }
        public string Name { get; set; } = "";
        public virtual string Text { get; set { value ??= ""; if (field != value) { field = value; OnTextChanged(EventArgs.Empty); Notify(nameof(Text)); } } } = "";
        public object Tag { get; set; }
        public bool Enabled { get; set { if (field != value) { field = value; EnabledChanged?.Invoke(this, EventArgs.Empty); } } } = true;
        public bool Visible { get; set { if (field != value) { field = value; VisibleChanged?.Invoke(this, EventArgs.Empty); } } } = true;
        public int TabIndex { get; set; }
        public bool TabStop { get; set; } = true;
        public virtual Color BackColor { get; set { if (field != value) { field = value; BackColorChanged?.Invoke(this, EventArgs.Empty); Notify(nameof(BackColor)); } } }
        public Color ForeColor { get; set { if (field != value) { field = value; Notify(nameof(ForeColor)); } } }
        public Image BackgroundImage { get; set; }
        public ImageLayout BackgroundImageLayout { get; set; }
        public Font Font { get; set; } = SystemFonts.DefaultFont;
        public Cursor Cursor { get; set; }
        public Point Location { get; set; }
        public Size Size { get; set { field = value; SizeChanged?.Invoke(this, EventArgs.Empty); } }
        public Size ClientSize { get => Size; set => Size = value; }
        public Size MinimumSize { get; set; }
        public Size MaximumSize { get; set; }
        public Size PreferredSize => Size;
        public Rectangle Bounds { get => new(Location, Size); set => (Location, Size) = (value.Location, value.Size); }
        public Rectangle ClientRectangle => new(Point.Empty, Size);
        public int Left { get => Location.X; set => Location = new Point(value, Location.Y); }
        public int Top { get => Location.Y; set => Location = new Point(Location.X, value); }
        public int Right => Left + Width;
        public int Bottom => Top + Height;
        public int Width { get => Size.Width; set => Size = new Size(value, Size.Height); }
        public int Height { get => Size.Height; set => Size = new Size(Size.Width, value); }
        public DockStyle Dock { get; set; }
        public AnchorStyles Anchor { get; set; } = AnchorStyles.Top | AnchorStyles.Left;
        public Padding Margin { get; set; } = new(3);
        public Padding Padding { get; set; }
        public bool AutoSize { get; set; }
        public RightToLeft RightToLeft { get; set; }
        public bool AllowDrop { get; set; }
        public bool Focused => false;
        public bool ContainsFocus => false;
        public bool Created => true;
        public bool IsHandleCreated => true;
        public IntPtr Handle => IntPtr.Zero;
        public int DeviceDpi => 96;
        public bool IsDisposed { get; private set; }
        public bool Disposing { get; private set; }
        public bool UseWaitCursor { get; set; }
        public bool DoubleBuffered { get; set; }
        public ContextMenuStrip ContextMenuStrip { get; set; }
        public string AccessibleName { get; set; }
        public ControlStyle Region { get; set; }
        public sealed class ControlStyle { }
        public static Point MousePosition => Point.Empty;
        public static Keys ModifierKeys => Keys.None;

        public event EventHandler Click, DoubleClick, TextChanged, EnabledChanged, VisibleChanged, BackColorChanged, SizeChanged, Resize, Enter, Leave, GotFocus, LostFocus, Validated, HandleCreated, HandleDestroyed, MouseEnter, MouseLeave, MouseHover, ParentChanged, FontChanged;
        public event CancelEventHandler Validating;
        public event KeyEventHandler KeyDown, KeyUp;
        public event KeyPressEventHandler KeyPress;
        public event MouseEventHandler MouseDown, MouseUp, MouseMove, MouseWheel, MouseClick, MouseDoubleClick;
        public event PaintEventHandler Paint;
        public event DragEventHandler DragDrop, DragEnter, DragOver;

        protected virtual void OnTextChanged(EventArgs e) => TextChanged?.Invoke(this, e);
        protected virtual void OnClick(EventArgs e) => Click?.Invoke(this, e);
        protected virtual void OnHandleCreated(EventArgs e) => HandleCreated?.Invoke(this, e);
        protected virtual void OnHandleDestroyed(EventArgs e) => HandleDestroyed?.Invoke(this, e);
        protected virtual void OnPaint(PaintEventArgs e) => Paint?.Invoke(this, e);
        protected virtual void WndProc(ref Message m) { }

        // Input coming from the terminal.
        public virtual void PerformClick() => OnClick(EventArgs.Empty);
        public void PerformEnter() { Enter?.Invoke(this, EventArgs.Empty); GotFocus?.Invoke(this, EventArgs.Empty); }
        public void PerformLeave() { Validating?.Invoke(this, new CancelEventArgs()); Validated?.Invoke(this, EventArgs.Empty); Leave?.Invoke(this, EventArgs.Empty); LostFocus?.Invoke(this, EventArgs.Empty); }
        public void PerformKeyDown(KeyEventArgs e) => KeyDown?.Invoke(this, e);
        public void PerformKeyPress(char c) => KeyPress?.Invoke(this, new KeyPressEventArgs(c));
        public bool HasKeyDownHandler => KeyDown != null;
        public bool HasClickHandler => Click != null;

        /// <summary>Pushes a changed property into whatever it is bound to.</summary>
        protected void Notify(string property)
        {
            if (Pulling == 0 && DataBindings != null)
            {
                foreach (Binding binding in DataBindings.Where(x => x.PropertyName == property).ToList())
                {
                    binding.WriteValue();
                }
            }
        }

        /// <summary>Reads every bound value of this control and everything inside of it again.</summary>
        public void ReadBindings()
        {
            foreach (Binding binding in DataBindings)
            {
                try
                {
                    binding.ReadValue();
                }
                catch (Exception ex)
                {
                    Diagnostics.Trace.TraceWarning($"{Name}.{binding.PropertyName}: {ex.InnerException?.Message ?? ex.Message}");
                }
            }

            foreach (Control child in Controls.ToList())
            {
                child.ReadBindings();
            }
        }

        public bool InvokeRequired => !UiHost.Current.IsUiThread;
        public object Invoke(Delegate method, params object[] args)
        {
            object result = null;
            if (!InvokeRequired)
            {
                return Call(method, args);
            }

            UiHost.Current.Send(() => result = Call(method, args));
            return result;
        }
        public object Invoke(Delegate method) => Invoke(method, null);
        public void Invoke(Action method) => Invoke((Delegate)method, null);
        public IAsyncResult BeginInvoke(Delegate method, params object[] args)
        {
            UiHost.Current.Post(() => Call(method, args));
            return Threading.Tasks.Task.CompletedTask;
        }
        public IAsyncResult BeginInvoke(Action method) => BeginInvoke((Delegate)method, null);
        public object EndInvoke(IAsyncResult result) => null;

        private static object Call(Delegate method, object[] args)
        {
            if (method is Action action)
            {
                action();
                return null;
            }

            return method.DynamicInvoke(args);
        }

        public void SuspendLayout() { }
        public void ResumeLayout() { }
        public void ResumeLayout(bool perform) { }
        public void PerformLayout() { }
        public void Refresh() { }
        public void Update() { }
        public void Invalidate() { }
        public void Invalidate(bool children) { }
        public void Invalidate(Rectangle rect) { }
        public void Invalidate(Region region) { }
        public bool Focus() => true;
        public void Select() { }
        public void BringToFront() { }
        public void SendToBack() { }
        public void Show() => Visible = true;
        public void Hide() => Visible = false;
        public void CreateControl() { }
        public Graphics CreateGraphics() => new();
        public Form FindForm() => this as Form ?? Parent?.FindForm();
        public Point PointToClient(Point p) => p;
        public Point PointToScreen(Point p) => p;
        public DragDropEffects DoDragDrop(object data, DragDropEffects effects) => DragDropEffects.None;
        public void SetBounds(int x, int y, int w, int h) => (Location, Size) = (new Point(x, y), new Size(w, h));
        protected void SetStyle(ControlStyles style, bool value) { }

        protected override void Dispose(bool disposing)
        {
            Disposing = false;
            IsDisposed = true;
            foreach (Control child in Controls.ToList())
            {
                child.Dispose();
            }

            base.Dispose(disposing);
        }
    }

    [Flags] public enum ControlStyles { UserPaint = 2, AllPaintingInWmPaint = 8192, OptimizedDoubleBuffer = 131072, SupportsTransparentBackColor = 2048, ResizeRedraw = 16 }
    public struct Message { public int Msg; public IntPtr HWnd, WParam, LParam, Result; }
    public class CreateParams { public int Style, ExStyle, ClassStyle; }
    public class NativeWindow { public IntPtr Handle => IntPtr.Zero; public virtual void CreateHandle(CreateParams cp) { } public virtual void DestroyHandle() { } protected virtual void WndProc(ref Message m) { } }

    public class ScrollableControl : Control { public bool AutoScroll { get; set; } public Size AutoScrollMinSize { get; set; } public Point AutoScrollPosition { get; set; } }

    public class ContainerControl : ScrollableControl, IContainerControl
    {
        public SizeF AutoScaleDimensions { get; set; }
        public AutoScaleMode AutoScaleMode { get; set; }
        public AutoSizeMode AutoSizeMode { get; set; }
        public Control ActiveControl { get; set; }
        public event EventHandler Load;
        private bool loaded;

        protected virtual void OnLoad(EventArgs e) => Load?.Invoke(this, e);

        /// <summary>Everything that happens when a page becomes visible: bind, let it initialize itself, bind again.</summary>
        public void PerformLoad()
        {
            ReadBindings();
            if (!loaded || this is UserControl)
            {
                loaded = true;
                LoadChildren(this);
                OnLoad(EventArgs.Empty);
            }

            ReadBindings();
        }

        private static void LoadChildren(Control parent)
        {
            foreach (Control child in parent.Controls.ToList())
            {
                if (child is UserControl page)
                {
                    page.PerformLoad();
                }
                else
                {
                    LoadChildren(child);
                }
            }
        }
    }

    public class UserControl : ContainerControl { public BorderStyle BorderStyle { get; set; } }
    public class Panel : ScrollableControl { public BorderStyle BorderStyle { get; set; } public AutoSizeMode AutoSizeMode { get; set; } }
    public class GroupBox : Control { public FlatStyle FlatStyle { get; set; } public AutoSizeMode AutoSizeMode { get; set; } }
    public class FlowLayoutPanel : Panel { public FlowDirection FlowDirection { get; set; } public bool WrapContents { get; set; } = true; public void SetFlowBreak(Control c, bool b) { } }
    public class SplitContainer : ContainerControl { public Panel Panel1 { get; } = new(); public Panel Panel2 { get; } = new(); }

    public abstract class TableLayoutStyle { public SizeType SizeType { get; set; } }
    public class RowStyle : TableLayoutStyle { public RowStyle() { } public RowStyle(SizeType type) { SizeType = type; } public RowStyle(SizeType type, float height) { SizeType = type; Height = height; } public float Height { get; set; } }
    public class ColumnStyle : TableLayoutStyle { public ColumnStyle() { } public ColumnStyle(SizeType type) { SizeType = type; } public ColumnStyle(SizeType type, float width) { SizeType = type; Width = width; } public float Width { get; set; } }
    public class TableLayoutStyleCollection<T> : List<T> { public new int Add(T item) { base.Add(item); return Count - 1; } }

    public class TableLayoutPanel : Panel
    {
        public class TableLayoutControlCollection(TableLayoutPanel owner) : ControlCollection(owner)
        {
            public void Add(Control control, int column, int row)
            {
                base.Add(control);
                owner.cells[control] = (column, row);
            }
            public override void Add(Control control)
            {
                base.Add(control);
                owner.cells.TryAdd(control, (-1, -1));
            }
        }

        private readonly Dictionary<Control, (int column, int row)> cells = [];
        private readonly Dictionary<Control, (int columns, int rows)> spans = [];

        protected override ControlCollection CreateControlsInstance() => new TableLayoutControlCollection(this);
        public new TableLayoutControlCollection Controls => (TableLayoutControlCollection)base.Controls;
        public int RowCount { get; set; }
        public int ColumnCount { get; set; }
        public TableLayoutPanelGrowStyle GrowStyle { get; set; }
        public TableLayoutPanelCellBorderStyle CellBorderStyle { get; set; }
        public TableLayoutStyleCollection<RowStyle> RowStyles { get; } = [];
        public TableLayoutStyleCollection<ColumnStyle> ColumnStyles { get; } = [];
        public void SetColumnSpan(Control c, int span) => spans[c] = (span, GetRowSpan(c));
        public void SetRowSpan(Control c, int span) => spans[c] = (GetColumnSpan(c), span);
        public int GetColumnSpan(Control c) => spans.TryGetValue(c, out var s) ? s.columns : 1;
        public int GetRowSpan(Control c) => spans.TryGetValue(c, out var s) ? s.rows : 1;
        public int GetRow(Control c) => cells.TryGetValue(c, out var p) ? p.row : -1;
        public int GetColumn(Control c) => cells.TryGetValue(c, out var p) ? p.column : -1;
        public void SetRow(Control c, int row) => cells[c] = (GetColumn(c), row);
        public void SetColumn(Control c, int column) => cells[c] = (column, GetRow(c));
        public Control GetControlFromPosition(int column, int row) => cells.FirstOrDefault(x => x.Value == (column, row)).Key;
    }

    public class Label : Control { public ContentAlignment TextAlign { get; set; } public ContentAlignment ImageAlign { get; set; } public bool AutoEllipsis { get; set; } public bool UseMnemonic { get; set; } public BorderStyle BorderStyle { get; set; } public FlatStyle FlatStyle { get; set; } public Image Image { get; set; } }

    public class LinkLabel : Label
    {
        public class Link { public object LinkData { get; set; } public bool Visited { get; set; } }
        public class LinkCollection : List<Link> { }
        public LinkCollection Links { get; } = [];
        public Color LinkColor { get; set; }
        public bool LinkVisited { get; set; }
        public event LinkLabelLinkClickedEventHandler LinkClicked;
        public override void PerformClick()
        {
            base.PerformClick();
            LinkClicked?.Invoke(this, new LinkLabelLinkClickedEventArgs(Links.FirstOrDefault() ?? new Link()));
        }
    }

    public abstract class ButtonBase : Control
    {
        public bool UseVisualStyleBackColor { get; set; }
        public FlatStyle FlatStyle { get; set; }
        public ContentAlignment TextAlign { get; set; }
        public ContentAlignment ImageAlign { get; set; }
        public Image Image { get; set; }
        public bool AutoEllipsis { get; set; }
        public FlatButtonAppearance FlatAppearance { get; } = new();
    }
    public class FlatButtonAppearance { public int BorderSize { get; set; } public Color BorderColor { get; set; } public Color MouseOverBackColor { get; set; } public Color MouseDownBackColor { get; set; } }

    public class Button : ButtonBase, IButtonControl
    {
        public DialogResult DialogResult { get; set; }
        public AutoSizeMode AutoSizeMode { get; set; }
        public override void PerformClick()
        {
            if (DialogResult != DialogResult.None && FindForm() is { } form)
            {
                form.DialogResult = DialogResult;
            }

            base.PerformClick();
        }
        public void NotifyDefault(bool value) { }
    }

    public class CheckBox : ButtonBase
    {
        public event EventHandler CheckedChanged, CheckStateChanged;
        public ContentAlignment CheckAlign { get; set; }
        public bool AutoCheck { get; set; } = true;
        public bool ThreeState { get; set; }
        public CheckState CheckState { get => Checked ? CheckState.Checked : CheckState.Unchecked; set => Checked = value != CheckState.Unchecked; }
        public bool Checked
        {
            get;
            set
            {
                if (field != value)
                {
                    field = value;
                    Notify(nameof(Checked));
                    CheckedChanged?.Invoke(this, EventArgs.Empty);
                    CheckStateChanged?.Invoke(this, EventArgs.Empty);
                }
            }
        }
        public override void PerformClick()
        {
            if (AutoCheck)
            {
                Checked = !Checked;
            }

            base.PerformClick();
        }
    }

    public class RadioButton : ButtonBase
    {
        public event EventHandler CheckedChanged;
        public bool AutoCheck { get; set; } = true;
        public bool Checked
        {
            get;
            set
            {
                if (field == value)
                {
                    return;
                }

                field = value;
                if (value && Parent != null)
                {
                    foreach (RadioButton other in Parent.Controls.OfType<RadioButton>().Where(x => x != this))
                    {
                        other.Checked = false;
                    }
                }

                Notify(nameof(Checked));
                CheckedChanged?.Invoke(this, EventArgs.Empty);
            }
        }
        public override void PerformClick()
        {
            Checked = true;
            base.PerformClick();
        }
    }

    public abstract class ListControl : Control
    {
        public string DisplayMember { get; set; } = "";
        public string ValueMember { get; set; } = "";
        public bool FormattingEnabled { get; set; }
        public event ListControlConvertEventHandler Format;
        public string GetItemText(object item)
        {
            if (item == null)
            {
                return "";
            }

            if (Format != null)
            {
                var args = new ListControlConvertEventArgs(item, typeof(string), item);
                Format(this, args);
                return args.Value?.ToString() ?? "";
            }

            object shown = DisplayMember.Length > 0 ? item.GetType().GetProperty(DisplayMember)?.GetValue(item) ?? item : item;
            return shown.ToString();
        }
    }

    public class ComboBox : ListControl
    {
        public class ObjectCollection(ComboBox owner) : List<object>
        {
            public new int Add(object item) { base.Add(item); return Count - 1; }
            public void AddRange(object[] items) => base.AddRange(items);
            public new void Clear() { base.Clear(); owner.Reset(); }
        }

        public ComboBox() { Items = new ObjectCollection(this); }
        public ObjectCollection Items { get; }
        public ComboBoxStyle DropDownStyle { get; set; } = ComboBoxStyle.DropDown;
        public int DropDownWidth { get; set; }
        public int DropDownHeight { get; set; }
        public int MaxDropDownItems { get; set; }
        public int ItemHeight { get; set; }
        public int MaxLength { get; set; }
        public bool IntegralHeight { get; set; }
        public bool Sorted { get; set; }
        public bool DroppedDown { get; set; }
        public FlatStyle FlatStyle { get; set; }
        public AutoCompleteMode AutoCompleteMode { get; set; }
        public AutoCompleteSource AutoCompleteSource { get; set; }
        public object DataSource
        {
            get;
            set
            {
                field = value;
                Items.Clear();
                if (value is IEnumerable list)
                {
                    Items.AddRange([.. list.Cast<object>()]);
                    SelectedIndex = Items.Count > 0 ? 0 : -1;
                }
            }
        }

        public event EventHandler SelectedIndexChanged, SelectedValueChanged, SelectionChangeCommitted, DropDown, DropDownClosed, TextUpdate;

        private int selectedIndex = -1;
        private void Reset() => selectedIndex = -1;

        public int SelectedIndex
        {
            get => selectedIndex < Items.Count ? selectedIndex : -1;
            set
            {
                if (value < -1 || value >= Items.Count)
                {
                    throw new ArgumentOutOfRangeException(nameof(value));
                }

                if (selectedIndex == value)
                {
                    return;
                }

                selectedIndex = value;
                if (value >= 0)
                {
                    base.Text = GetItemText(Items[value]);
                }

                Notify(nameof(SelectedItem));
                Notify(nameof(SelectedIndex));
                Notify(nameof(SelectedValue));
                SelectedIndexChanged?.Invoke(this, EventArgs.Empty);
                SelectedValueChanged?.Invoke(this, EventArgs.Empty);
            }
        }

        public object SelectedItem
        {
            get => SelectedIndex >= 0 ? Items[SelectedIndex] : null;
            set
            {
                int index = value == null ? -1 : Items.IndexOf(value);
                if (index >= 0 || value == null)
                {
                    SelectedIndex = index;
                }
            }
        }

        public object SelectedValue
        {
            get => ValueMember.Length > 0 && SelectedItem is { } item ? item.GetType().GetProperty(ValueMember)?.GetValue(item) : SelectedItem;
            set => SelectedIndex = Items.FindIndex(x => Equals(ValueMember.Length > 0 ? x.GetType().GetProperty(ValueMember)?.GetValue(x) : x, value));
        }

        public override string Text
        {
            get => base.Text;
            set
            {
                int index = Items?.FindIndex(x => GetItemText(x) == value) ?? -1;
                if (index >= 0)
                {
                    SelectedIndex = index;
                }

                base.Text = value;
            }
        }

        /// <summary>The user picked an entry.</summary>
        public void Commit(int index)
        {
            SelectedIndex = index;
            SelectionChangeCommitted?.Invoke(this, EventArgs.Empty);
        }

        /// <summary>The user typed something that isn't necessarily an entry.</summary>
        public void Type(string text)
        {
            Text = text;
            TextUpdate?.Invoke(this, EventArgs.Empty);
        }

        public void PerformDropDown() => DropDown?.Invoke(this, EventArgs.Empty);
        public int FindStringExact(string s) => Items.FindIndex(x => GetItemText(x) == s);
        public void BeginUpdate() { }
        public void EndUpdate() { }
    }

    public class ListBox : ListControl
    {
        public class ObjectCollection : List<object> { public new int Add(object item) { base.Add(item); return Count - 1; } public void AddRange(object[] items) => base.AddRange(items); }
        public ObjectCollection Items { get; } = [];
        public object DataSource
        {
            get;
            set
            {
                field = value;
                Items.Clear();
                Items.AddRange([.. (value as IEnumerable)?.Cast<object>() ?? []]);
            }
        }
        public int SelectedIndex { get; set { field = value; SelectedIndexChanged?.Invoke(this, EventArgs.Empty); } } = -1;
        public object SelectedItem { get => SelectedIndex >= 0 && SelectedIndex < Items.Count ? Items[SelectedIndex] : null; set => SelectedIndex = Items.IndexOf(value); }
        public BorderStyle BorderStyle { get; set; }
        public event EventHandler SelectedIndexChanged;
        public void BeginUpdate() { }
        public void EndUpdate() { }
    }

    public abstract class TextBoxBase : Control
    {
        public bool ReadOnly { get; set; }
        public bool Multiline { get; set; }
        public bool WordWrap { get; set; } = true;
        public int MaxLength { get; set; } = 32767;
        public int SelectionStart { get; set; }
        public int SelectionLength { get; set; }
        public BorderStyle BorderStyle { get; set; }
        public string[] Lines { get => Text.Split('\n'); set => Text = string.Join("\n", value); }
        public void SelectAll() { }
        public void AppendText(string text) => Text += text;
        public void ScrollToCaret() { }
        public void Clear() => Text = "";
        public void Select(int start, int length) { }
    }

    public class TextBox : TextBoxBase
    {
        public bool UseSystemPasswordChar { get; set; }
        public char PasswordChar { get; set; }
        public ScrollBars ScrollBars { get; set; }
        public HorizontalAlignment TextAlign { get; set; }
        public string PlaceholderText { get; set; }
        public AutoCompleteMode AutoCompleteMode { get; set; }
        public AutoCompleteSource AutoCompleteSource { get; set; }
    }

    public enum RichTextBoxScrollBars { None, Horizontal, Vertical, Both }
    public class RichTextBox : TextBoxBase
    {
        public bool DetectUrls { get; set; }
        public string Rtf { get; set; }
        public Color SelectionColor { get; set; }
        public Font SelectionFont { get; set; }
        public RichTextBoxScrollBars ScrollBars { get; set; }
        public event LinkClickedEventHandler LinkClicked;
    }

    public class NumericUpDown : Control, ISupportInitialize
    {
        public decimal Minimum { get; set; }
        public decimal Maximum { get; set; } = 100;
        public decimal Increment { get; set; } = 1;
        public int DecimalPlaces { get; set; }
        public bool ThousandsSeparator { get; set; }
        public HorizontalAlignment TextAlign { get; set; }
        public event EventHandler ValueChanged;
        public decimal Value
        {
            get;
            set
            {
                value = Math.Clamp(value, Minimum, Math.Max(Minimum, Maximum));
                if (field != value)
                {
                    field = value;
                    Notify(nameof(Value));
                    ValueChanged?.Invoke(this, EventArgs.Empty);
                }
            }
        }
        public void BeginInit() { }
        public void EndInit() { }
    }

    public class TrackBar : Control, ISupportInitialize
    {
        public int Minimum { get; set; }
        public int Maximum { get; set; } = 10;
        public int SmallChange { get; set; } = 1;
        public int LargeChange { get; set; } = 5;
        public int TickFrequency { get; set; }
        public TickStyle TickStyle { get; set; }
        public Orientation Orientation { get; set; }
        public event EventHandler ValueChanged, Scroll;
        public int Value
        {
            get;
            set
            {
                value = Math.Clamp(value, Minimum, Math.Max(Minimum, Maximum));
                if (field != value)
                {
                    field = value;
                    Notify(nameof(Value));
                    ValueChanged?.Invoke(this, EventArgs.Empty);
                    if (Pulling == 0)
                    {
                        Scroll?.Invoke(this, EventArgs.Empty);
                    }
                }
            }
        }
        public void SetRange(int min, int max) => (Minimum, Maximum) = (min, max);
        public void BeginInit() { }
        public void EndInit() { }
    }

    public enum ProgressBarStyle { Blocks, Continuous, Marquee }
    public class ProgressBar : Control { public int Minimum { get; set; } public int Maximum { get; set; } = 100; public int Value { get; set; } public ProgressBarStyle Style { get; set; } public int MarqueeAnimationSpeed { get; set; } }

    public class PictureBox : Control, ISupportInitialize { public Image Image { get; set; } public PictureBoxSizeMode SizeMode { get; set; } public BorderStyle BorderStyle { get; set; } public void BeginInit() { } public void EndInit() { } public void LoadAsync(string url) { } public string ImageLocation { get; set; } }

    public class TabPage : Panel { public TabPage() { } public TabPage(string text) { Text = text; } public bool UseVisualStyleBackColor { get; set; } }
    public class TabControl : Control
    {
        public class TabPageCollection(TabControl owner) : IEnumerable<TabPage>
        {
            public void Add(TabPage page) => owner.Controls.Add(page);
            public int Count => owner.Controls.Count;
            public void Clear() => owner.Controls.Clear();
            public TabPage this[int i] => (TabPage)owner.Controls[i];
            public IEnumerator<TabPage> GetEnumerator() => owner.Controls.OfType<TabPage>().GetEnumerator();
            IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
        }
        public TabControl() { TabPages = new TabPageCollection(this); }
        public TabPageCollection TabPages { get; }
        public int SelectedIndex { get; set { field = value; SelectedIndexChanged?.Invoke(this, EventArgs.Empty); } }
        public TabPage SelectedTab => TabPages[SelectedIndex];
        public event EventHandler SelectedIndexChanged;
    }

    public class TreeNode
    {
        public TreeNode() { Nodes = new TreeNodeCollection(this, null); }
        public TreeNode(string text) : this() { Text = text; }
        public TreeNode(string text, TreeNode[] children) : this(text) { Nodes.AddRange(children); }
        public string Text { get; set; } = "";
        public string Name { get; set; } = "";
        public string ToolTipText { get; set; } = "";
        public object Tag { get; set; }
        public Color ForeColor { get; set; }
        public Color BackColor { get; set; }
        public bool IsExpanded { get; private set; } = true;
        public bool IsSelected => TreeView?.SelectedNode == this;
        public TreeNode Parent { get; internal set; }
        public TreeNodeCollection Nodes { get; }
        public ContextMenuStrip ContextMenuStrip { get; set; }
        internal TreeView view;
        public TreeView TreeView => view ?? Parent?.TreeView;
        public bool Checked
        {
            get;
            set
            {
                if (field == value || (TreeView?.RaiseBeforeCheck(this) ?? false))
                {
                    return;
                }

                field = value;
                TreeView?.RaiseAfterCheck(this);
            }
        }
        public void Expand() => IsExpanded = true;
        public void Collapse() => IsExpanded = false;
        public void Collapse(bool ignoreChildren) => IsExpanded = false;
        public void Toggle() => IsExpanded = !IsExpanded;
        public void ExpandAll() { Expand(); foreach (TreeNode n in Nodes) { n.ExpandAll(); } }
        public void EnsureVisible() { }
        public void Remove() => (Parent?.Nodes ?? TreeView?.Nodes)?.Remove(this);
    }

    public class TreeNodeCollection(TreeNode parent, TreeView view) : IEnumerable<TreeNode>
    {
        private readonly List<TreeNode> list = [];
        public int Count => list.Count;
        public TreeNode this[int i] => list[i];
        public TreeNode this[string key] => list.FirstOrDefault(x => x.Name == key);
        public int Add(TreeNode node) { node.Parent = parent; node.view = view; list.Add(node); return list.Count - 1; }
        public TreeNode Add(string text) { var n = new TreeNode(text); Add(n); return n; }
        public TreeNode Add(string key, string text) { var n = new TreeNode(text) { Name = key }; Add(n); return n; }
        public void AddRange(TreeNode[] nodes) { foreach (TreeNode n in nodes) { Add(n); } }
        public void Remove(TreeNode node) => list.Remove(node);
        public void Clear() => list.Clear();
        public IEnumerator<TreeNode> GetEnumerator() => list.GetEnumerator();
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }

    public class TreeView : Control
    {
        public TreeView() { Nodes = new TreeNodeCollection(null, this); }
        public TreeNodeCollection Nodes { get; }
        public TreeNode SelectedNode { get; set; }
        public bool CheckBoxes { get; set; }
        public bool ShowNodeToolTips { get; set; }
        public bool ShowLines { get; set; }
        public bool ShowRootLines { get; set; }
        public bool HideSelection { get; set; }
        public int ItemHeight { get; set; }
        public int Indent { get; set; }
        public BorderStyle BorderStyle { get; set; }
        public event TreeViewEventHandler AfterCheck, AfterSelect, AfterExpand, AfterCollapse;
        public event TreeViewCancelEventHandler BeforeCheck;
        public event TreeNodeMouseClickEventHandler NodeMouseClick, NodeMouseDoubleClick;
        // Toggling from code and by hand looks the same to every known handler except for the action.
        public TreeViewAction Action { get; set; } = TreeViewAction.Unknown;
        internal bool RaiseBeforeCheck(TreeNode n) { var e = new TreeViewCancelEventArgs(n, false, Action); BeforeCheck?.Invoke(this, e); return e.Cancel; }
        internal void RaiseAfterCheck(TreeNode n) => AfterCheck?.Invoke(this, new TreeViewEventArgs(n, Action));
        public void PerformNodeClick(TreeNode n, MouseButtons b) => NodeMouseClick?.Invoke(this, new TreeNodeMouseClickEventArgs(n, b, 1, 0, 0));
        public void BeginUpdate() { }
        public void EndUpdate() { }
        public void ExpandAll() { foreach (TreeNode n in Nodes) { n.ExpandAll(); } }
        public void CollapseAll() { foreach (TreeNode n in Nodes) { n.Collapse(); } }
        public TreeNode GetNodeAt(Point p) => SelectedNode;
    }

    public class ToolTip : Component
    {
        private readonly Dictionary<Control, string> tips = [];
        public ToolTip() { }
        public ToolTip(IContainer container) { }
        public int InitialDelay { get; set; }
        public int ReshowDelay { get; set; }
        public int AutoPopDelay { get; set; }
        public int AutomaticDelay { get; set; }
        public bool ShowAlways { get; set; }
        public bool Active { get; set; }
        public string ToolTipTitle { get; set; }
        public void SetToolTip(Control c, string text) { tips[c] = text; c.AccessibleName = text; }
        public string GetToolTip(Control c) => tips.GetValueOrDefault(c, "");
        public void RemoveAll() => tips.Clear();
        public void Show(string text, IWin32Window window) { }
        public void Show(string text, IWin32Window window, int x, int y) { }
        public void Show(string text, IWin32Window window, int x, int y, int duration) { }
        public void Hide(IWin32Window window) { }
    }

    public class ToolStripItem : Component
    {
        public virtual string Text { get; set; } = "";
        public string Name { get; set; } = "";
        public object Tag { get; set; }
        public bool Enabled { get; set; } = true;
        public bool Visible { get; set; } = true;
        public Size Size { get; set; }
        public Image Image { get; set; }
        public string ToolTipText { get; set; }
        public event EventHandler Click;
        public void PerformClick() => Click?.Invoke(this, EventArgs.Empty);
    }
    public class ToolStripSeparator : ToolStripItem { }
    public class ToolStripItemCollection : List<ToolStripItem>
    {
        public new int Add(ToolStripItem item) { base.Add(item); return Count - 1; }
        public ToolStripItem Add(string text) { var i = new ToolStripMenuItem(text); Add(i); return i; }
        public void AddRange(ToolStripItem[] items) => base.AddRange(items);
    }
    public class ToolStripDropDownItem : ToolStripItem { public ToolStripItemCollection DropDownItems { get; } = []; }
    public class ToolStripMenuItem : ToolStripDropDownItem
    {
        public ToolStripMenuItem() { }
        public ToolStripMenuItem(string text) { Text = text; }
        public ToolStripMenuItem(string text, Image image, EventHandler click) { Text = text; Click += click; }
        public bool Checked { get; set; }
        public bool CheckOnClick { get; set; }
        public Keys ShortcutKeys { get; set; }
    }
    public class ToolStrip : ScrollableControl { public ToolStripItemCollection Items { get; } = []; }
    public class ToolStripDropDown : ToolStrip { public event CancelEventHandler Opening; public void RaiseOpening() => Opening?.Invoke(this, new CancelEventArgs()); }
    public class ToolStripDropDownMenu : ToolStripDropDown { }
    public class ContextMenuStrip : ToolStripDropDownMenu
    {
        public ContextMenuStrip() { }
        public ContextMenuStrip(IContainer container) { }
        public void Show(Control control, Point p) { }
        public void Show(Control control, int x, int y) { }
        public void Show(Point p) { }
    }

    public class ToolStripTextBox : ToolStripItem { }
    public class ToolStripComboBox : ToolStripItem { public ComboBox ComboBox { get; } = new(); public ComboBox.ObjectCollection Items => ComboBox.Items; public ComboBoxStyle DropDownStyle { get; set; } }
    public class ColumnHeader { public string Text { get; set; } }
    public class ListView : Control { public List<ColumnHeader> Columns { get; } = []; public List<object> Items { get; } = []; }
    public class DomainUpDown : Control { }
    public class DateTimePicker : Control { }

    public class DataGridViewColumn { public string HeaderText { get; set; } public string Name { get; set; } }
    public class DataGridView : Control { public List<DataGridViewColumn> Columns { get; } = []; }

    /// <summary>Raises its event on the UI thread, like the original.</summary>
    public class Timer : Component
    {
        private readonly Threading.Timer timer;
        private int queued;
        private bool disposed;

        public Timer() { timer = new Threading.Timer(_ => Fire(), null, Threading.Timeout.Infinite, Threading.Timeout.Infinite); }
        public Timer(IContainer container) : this() { }

        public event EventHandler Tick;
        public object Tag { get; set; }
        public int Interval { get; set { field = Math.Max(1, value); Schedule(); } } = 100;
        public bool Enabled { get; set { field = value; Schedule(); } }
        public void Start() => Enabled = true;
        public void Stop() => Enabled = false;

        private void Schedule()
        {
            if (!disposed)
            {
                timer.Change(Enabled ? Interval : Threading.Timeout.Infinite, Enabled ? Interval : Threading.Timeout.Infinite);
            }
        }

        private void Fire()
        {
            // Never let ticks pile up when the UI thread is busy.
            if (Threading.Interlocked.Exchange(ref queued, 1) == 0)
            {
                UiHost.Current.Post(() =>
                {
                    queued = 0;
                    if (Enabled && !disposed)
                    {
                        Tick?.Invoke(this, EventArgs.Empty);
                    }
                });
            }
        }

        protected override void Dispose(bool disposing)
        {
            disposed = true;
            timer.Dispose();
            base.Dispose(disposing);
        }
    }

    public class Form : ContainerControl
    {
        public DialogResult DialogResult { get; set { field = value; if (value != DialogResult.None && modal) { Close(); } } }
        public IButtonControl AcceptButton { get; set; }
        public IButtonControl CancelButton { get; set; }
        public FormBorderStyle FormBorderStyle { get; set; }
        public FormStartPosition StartPosition { get; set; }
        public FormWindowState WindowState { get; set; }
        public SizeGripStyle SizeGripStyle { get; set; }
        public bool MaximizeBox { get; set; }
        public bool MinimizeBox { get; set; }
        public bool ShowIcon { get; set; }
        public bool ShowInTaskbar { get; set; }
        public bool ControlBox { get; set; }
        public bool TopMost { get; set; }
        public bool TopLevel { get; set; }
        public bool KeyPreview { get; set; }
        public double Opacity { get; set; } = 1;
        public Icon Icon { get; set; }
        public Form Owner { get; set; }
        public MenuStrip MainMenuStrip { get; set; }
        public static Form ActiveForm { get; set; }
        private bool modal;

        public event FormClosingEventHandler FormClosing;
        public event FormClosedEventHandler FormClosed;
        public event EventHandler Shown, Activated, Deactivate;

        protected virtual void OnShown(EventArgs e) => Shown?.Invoke(this, e);
        protected virtual void OnFormClosing(FormClosingEventArgs e) => FormClosing?.Invoke(this, e);
        protected virtual void OnFormClosed(FormClosedEventArgs e) => FormClosed?.Invoke(this, e);
        public void PerformShown() { OnShown(EventArgs.Empty); Activated?.Invoke(this, EventArgs.Empty); }

        public DialogResult ShowDialog() => ShowDialog(null);
        public DialogResult ShowDialog(IWin32Window owner)
        {
            modal = true;
            DialogResult = DialogResult.None;
            try
            {
                DialogResult result = UiHost.Ask(x => x.ShowDialog(this));
                return result == DialogResult.None ? DialogResult.Cancel : result;
            }
            finally
            {
                modal = false;
            }
        }

        public new void Show() => UiHost.Current.Show(this);
        public void Show(IWin32Window owner) => Show();
        public void Activate() { }

        public void Close()
        {
            var e = new FormClosingEventArgs(CloseReason.UserClosing, false);
            OnFormClosing(e);
            if (e.Cancel)
            {
                DialogResult = DialogResult.None;
                return;
            }

            UiHost.Current.Close(this);
            OnFormClosed(new FormClosedEventArgs(CloseReason.UserClosing));
        }
    }

    public interface IButtonControl { DialogResult DialogResult { get; set; } void PerformClick(); void NotifyDefault(bool value); }
    public class MenuStrip : ToolStrip { }

    public static class MessageBox
    {
        public static DialogResult Show(string text) => Show(text, "");
        public static DialogResult Show(string text, string caption) => Show(text, caption, MessageBoxButtons.OK);
        public static DialogResult Show(string text, string caption, MessageBoxButtons buttons) => Show(text, caption, buttons, MessageBoxIcon.None);
        public static DialogResult Show(string text, string caption, MessageBoxButtons buttons, MessageBoxIcon icon) => UiHost.Ask(x => x.ShowMessage(text, caption, buttons, icon));
        public static DialogResult Show(string text, string caption, MessageBoxButtons buttons, MessageBoxIcon icon, MessageBoxDefaultButton button) => Show(text, caption, buttons, icon);
        public static DialogResult Show(IWin32Window owner, string text) => Show(text);
        public static DialogResult Show(IWin32Window owner, string text, string caption) => Show(text, caption);
        public static DialogResult Show(IWin32Window owner, string text, string caption, MessageBoxButtons buttons) => Show(text, caption, buttons);
        public static DialogResult Show(IWin32Window owner, string text, string caption, MessageBoxButtons buttons, MessageBoxIcon icon) => Show(text, caption, buttons, icon);
    }

    public abstract class CommonDialog : Component
    {
        public object Tag { get; set; }
        public DialogResult ShowDialog() => RunDialog() ? DialogResult.OK : DialogResult.Cancel;
        public DialogResult ShowDialog(IWin32Window owner) => ShowDialog();
        protected abstract bool RunDialog();
    }

    public abstract class FileDialog : CommonDialog
    {
        public string FileName { get; set; } = "";
        public string[] FileNames => FileName.Length > 0 ? [FileName] : [];
        public string Filter { get; set; } = "";
        public int FilterIndex { get; set; } = 1;
        public string InitialDirectory { get; set; } = "";
        public string Title { get; set; } = "";
        public string DefaultExt { get; set; } = "";
        public bool AddExtension { get; set; } = true;
        public bool CheckFileExists { get; set; }
        public bool RestoreDirectory { get; set; }
        public bool Multiselect { get; set; }

        /// <summary>The extensions that are offered by default, like ".lss". Empty if everything is.</summary>
        public string[] Extensions
        {
            get
            {
                string[] parts = Filter.Split('|');
                return parts.Length < 2 ? [] : [.. parts[1].Split(';').Select(x => x.Trim().TrimStart('*')).Where(x => x.Length > 1 && x != ".*")];
            }
        }

        protected override bool RunDialog()
        {
            string path = UiHost.Ask(x => x.PickFile(this, this is SaveFileDialog));
            if (path == null)
            {
                return false;
            }

            FileName = path;
            return true;
        }
    }

    public sealed class OpenFileDialog : FileDialog { }
    public sealed class SaveFileDialog : FileDialog { public bool OverwritePrompt { get; set; } = true; }
    public sealed class FolderBrowserDialog : CommonDialog
    {
        public string SelectedPath { get; set; } = "";
        public string Description { get; set; }
        protected override bool RunDialog()
        {
            string path = UiHost.Ask(x => x.PickFolder(SelectedPath));
            SelectedPath = path ?? SelectedPath;
            return path != null;
        }
    }

    public static class TextRenderer
    {
        public static Size MeasureText(string text, Font font) => new((int)((text ?? "").Length * Graphics.CellWidth), (int)Graphics.CellHeight);
        public static Size MeasureText(string text, Font font, Size size) => MeasureText(text, font);
        public static Size MeasureText(string text, Font font, Size size, TextFormatFlags flags) => MeasureText(text, font);
        public static Size MeasureText(Graphics g, string text, Font font) => MeasureText(text, font);
        public static Size MeasureText(Graphics g, string text, Font font, Size size, TextFormatFlags flags) => MeasureText(text, font);
    }

    public static class Clipboard
    {
        public static void SetText(string text) => UiHost.Current.CopyText(text);
        public static string GetText() => "";
        public static bool ContainsText() => false;
        public static void SetImage(Image image) => UiHost.Current.CopyImage(image);
        public static void SetDataObject(object data)
        {
            if (data is Image image)
            {
                SetImage(image);
            }
            else
            {
                SetText(data?.ToString() ?? "");
            }
        }
        public static void SetDataObject(object data, bool copy) => SetDataObject(data);
    }

    public static class Application
    {
        public static string ExecutablePath => Environment.ProcessPath;
        public static string StartupPath => AppContext.BaseDirectory;
        public static string ProductVersion => "1.0";
        public static List<Form> OpenForms { get; } = [];
        public static void DoEvents() { }
        public static void Exit() => Environment.Exit(0);
        public static void EnableVisualStyles() { }
        public static void SetCompatibleTextRenderingDefault(bool value) { }
        public static void Run(Form form) => form.ShowDialog();
    }

    public sealed class Screen
    {
        public static Screen[] AllScreens => [PrimaryScreen];
        public static Screen PrimaryScreen { get; } = new();
        public Rectangle Bounds => new(0, 0, 1920, 1080);
        public Rectangle WorkingArea => Bounds;
        public static Screen FromControl(Control c) => PrimaryScreen;
        public static Screen FromRectangle(Rectangle r) => PrimaryScreen;
    }

    public static class SystemInformation { public static int DoubleClickTime => 500; public static bool TerminalServerSession => false; }
}

namespace System.Media
{
    public sealed class SystemSound { public void Play() { } }
    public static class SystemSounds { public static SystemSound Exclamation { get; } = new(); public static SystemSound Beep => Exclamation; public static SystemSound Hand => Exclamation; public static SystemSound Asterisk => Exclamation; public static SystemSound Question => Exclamation; }
}

namespace System.Windows.Input
{
    [Flags] public enum ModifierKeys { None = 0, Alt = 1, Control = 2, Shift = 4, Windows = 8 }
}

namespace System.Windows
{
    // Some of the sharing code uses WPF's clipboard instead of the one from Windows Forms.
    public static class Clipboard
    {
        public static void SetText(string text) => UiHost.Current.CopyText(text);
    }
}

namespace Fetze.WinFormsColor
{
    public class ColorPickerDialog : System.Windows.Forms.CommonDialog
    {
        public event EventHandler SelectedColorChanged;
        public Color OldColor { get; set; }
        public Color SelectedColor { get; set { field = value; SelectedColorChanged?.Invoke(this, EventArgs.Empty); } }
        public bool AlphaEnabled { get; set; } = true;
        protected override bool RunDialog()
        {
            Color? picked = UiHost.Ask(x => x.PickColor(SelectedColor));
            SelectedColor = picked ?? OldColor;
            return picked != null;
        }
    }
}

namespace CustomFontDialog
{
    public class FontChangedEventArgs(Font font) : EventArgs { public Font NewFont { get; } = font; }
    public class FontDialog : System.Windows.Forms.CommonDialog
    {
        public Font OriginalFont { get; set; }
        public Font Font { get; set; }
        public int MinSize { get; set; }
        public int MaxSize { get; set; }
        public event EventHandler<FontChangedEventArgs> FontChanged;
        protected override bool RunDialog()
        {
            Font picked = UiHost.Ask(x => x.PickFont(OriginalFont));
            if (picked == null)
            {
                return false;
            }

            Font = picked;
            FontChanged?.Invoke(this, new FontChangedEventArgs(picked));
            return true;
        }
    }
}
