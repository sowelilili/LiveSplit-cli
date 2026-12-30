using System.Collections;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Reflection;

namespace System.Windows.Forms
{
    public class Binding
    {
        public Control Control { get; private set; }
        public string PropertyName { get; }
        public object DataSource { get; }
        public string BindingMember { get; }
        public bool FormattingEnabled { get; set; }
        public DataSourceUpdateMode DataSourceUpdateMode { get; set; }
        public ControlUpdateMode ControlUpdateMode { get; set; }
        public event ConvertEventHandler Format;
        public event ConvertEventHandler Parse;

        private PropertyInfo target;
        private bool busy, dirty;
        private readonly List<Action> detach = [];

        public Binding(string property, object source, string member, bool formatting = false, DataSourceUpdateMode mode = DataSourceUpdateMode.OnValidation)
        {
            PropertyName = property; DataSource = source; BindingMember = member; FormattingEnabled = formatting; DataSourceUpdateMode = mode;
        }

        internal void Attach(Control control)
        {
            Control = control;
            target = Find(control.GetType(), PropertyName) ?? throw new ArgumentException($"Cannot bind to the property '{PropertyName}' on {control.GetType().Name}.");
            Hook(control, PropertyName + "Changed", (_, _) =>
            {
                if (busy || !Active) return;
                dirty = true;
                if (DataSourceUpdateMode == DataSourceUpdateMode.OnPropertyChanged) WriteValue();
            });
            control.Validated += OnValidated;
            detach.Add(() => control.Validated -= OnValidated);
            if (BindingMember != null && DataSource != null) Hook(DataSource, BindingMember + "Changed", (_, _) => ReadValue());
            if (DataSource is INotifyPropertyChanged n)
            {
                PropertyChangedEventHandler h = (_, e) => { if (string.IsNullOrEmpty(e.PropertyName) || e.PropertyName == BindingMember) ReadValue(); };
                n.PropertyChanged += h;
                detach.Add(() => n.PropertyChanged -= h);
            }
            // Bindings made while the control is on screen work at once.
            if (control.DataBindings.Connected) { Active = true; ReadValue(); }
        }

        private void OnValidated(object sender, EventArgs e) { if (dirty && DataSourceUpdateMode != DataSourceUpdateMode.Never) WriteValue(); }
        internal void Detach() { foreach (Action a in detach) a(); detach.Clear(); }

        private void Hook(object o, string name, EventHandler handler)
        {
            EventInfo e = o.GetType().GetEvent(name);
            if (e?.EventHandlerType != typeof(EventHandler)) return;
            e.AddEventHandler(o, handler);
            detach.Add(() => e.RemoveEventHandler(o, handler));
        }

        private static PropertyInfo Find(Type t, string name)
        {
            for (; t != null; t = t.BaseType)
            {
                PropertyInfo p = t.GetProperty(name, BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly | BindingFlags.IgnoreCase);
                if (p != null) return p;
            }
            return null;
        }

        private static readonly object unavailable = new();
        private object Source
        {
            get
            {
                object s = DataSource is BindingSource bs ? bs.Current : DataSource;
                return s ?? unavailable;
            }
        }

        /// <summary>As in Windows Forms a binding only starts to work once its control is part of a visible window.</summary>
        internal bool Active;

        public void ReadValue()
        {
            if (busy || target == null || !Active) return;
            object source = Source;
            if (source == unavailable) return;
            object value = string.IsNullOrEmpty(BindingMember) ? source : Find(source.GetType(), BindingMember)?.GetValue(source);
            var args = new ConvertEventArgs(value, target.PropertyType);
            Format?.Invoke(this, args);
            busy = true;
            try { target.SetValue(Control, Change(args.Value, target.PropertyType)); }
            finally { busy = false; dirty = false; }
        }

        public void WriteValue()
        {
            if (busy || !Active || string.IsNullOrEmpty(BindingMember)) return;
            object source = Source;
            if (source == unavailable) return;
            PropertyInfo p = Find(source.GetType(), BindingMember);
            if (p?.CanWrite != true) return;
            busy = true;
            bool failed = false;
            try
            {
                var args = new ConvertEventArgs(target.GetValue(Control), p.PropertyType);
                Parse?.Invoke(this, args);
                p.SetValue(source, Change(args.Value, p.PropertyType));
                dirty = false;
            }
            catch (Exception ex) when (ex is FormatException or InvalidCastException or OverflowException or ArgumentException or NotSupportedException) { failed = true; }
            finally { busy = false; }
            if (failed || DataSourceUpdateMode == DataSourceUpdateMode.OnValidation) ReadValue();
        }

        private static object Change(object value, Type type)
        {
            if (value == null || value is DBNull) return type.IsValueType && Nullable.GetUnderlyingType(type) == null ? Activator.CreateInstance(type) : null;
            if (type.IsInstanceOfType(value)) return value;
            type = Nullable.GetUnderlyingType(type) ?? type;
            if (type == typeof(string)) return Convert.ToString(value, CultureInfo.CurrentCulture);
            if (type.IsEnum) return value is string s ? Enum.Parse(type, s) : Enum.ToObject(type, value);
            if (value is IConvertible && typeof(IConvertible).IsAssignableFrom(type)) return Convert.ChangeType(value, type, CultureInfo.CurrentCulture);
            TypeConverter c = TypeDescriptor.GetConverter(type);
            if (c.CanConvertFrom(value.GetType())) return c.ConvertFrom(value);
            throw new InvalidCastException($"Cannot convert {value.GetType()} to {type}");
        }
    }

    public class ControlBindingsCollection(Control owner) : Collection<Binding>
    {
        public Binding Add(string property, object source, string member) => Add(property, source, member, false);
        public Binding Add(string property, object source, string member, bool formatting, DataSourceUpdateMode mode = DataSourceUpdateMode.OnValidation)
        {
            var b = new Binding(property, source, member, formatting, mode);
            Add(b);
            return b;
        }
        public Binding this[string property] => this.FirstOrDefault(b => string.Equals(b.PropertyName, property, StringComparison.OrdinalIgnoreCase));
        protected override void InsertItem(int index, Binding item)
        {
            base.InsertItem(index, item);
            item.Attach(owner);
        }
        protected override void ClearItems() { foreach (Binding b in this) b.Detach(); base.ClearItems(); }
        protected override void RemoveItem(int index) { this[index].Detach(); base.RemoveItem(index); }
        internal bool Connected { get; private set; }
        internal void Connect() { Connected = true; foreach (Binding b in this.ToArray()) { b.Active = true; b.ReadValue(); } }
        internal void Disconnect() { Connected = false; foreach (Binding b in this) b.Active = false; }
    }

    public class BindingSource : Component, ISupportInitialize, IEnumerable
    {
        private object source;
        public BindingSource() { }
        public BindingSource(IContainer container) => container.Add(this);
        public BindingSource(object source, string member) { DataSource = source; }
        public string DataMember { get; set; }
        public object DataSource { get => source; set { source = value; DataSourceChanged?.Invoke(this, EventArgs.Empty); } }
        public IList List => source as IList ?? (source is IListSource ls ? ls.GetList() : source == null || source is Type ? Array.Empty<object>() : new[] { source });
        public int Position { get; set; }
        public object Current => List.Count > Position && Position >= 0 ? List[Position] : null;
        public int Count => List.Count;
        public event EventHandler DataSourceChanged;
        public void ResetBindings(bool metadataChanged) => DataSourceChanged?.Invoke(this, EventArgs.Empty);
        public IEnumerator GetEnumerator() => List.GetEnumerator();
        public void BeginInit() { }
        public void EndInit() { }
    }

    public class BindingContext { }
}
