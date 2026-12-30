using System.Diagnostics;
using System.Drawing;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace System.Windows.Forms
{
    public enum Border3DStyle { Flat, Raised, Sunken, Etched }
    public enum ButtonBorderStyle { None, Dotted, Dashed, Solid, Inset, Outset }
    public static class ControlPaint
    {
        public static void DrawFocusRectangle(Graphics g, Rectangle r) => g.DrawRectangle(new Pen(Color.FromArgb(140, 0, 0, 0)) { DashStyle = Drawing.Drawing2D.DashStyle.Dot }, r.X, r.Y, r.Width - 1, r.Height - 1);
        public static void DrawBorder(Graphics g, Rectangle r, Color c, ButtonBorderStyle s) => g.DrawRectangle(new Pen(c), r.X, r.Y, r.Width - 1, r.Height - 1);
        public static Color Light(Color c) => Mix(c, Color.White, 0.5f);
        public static Color Dark(Color c) => Mix(c, Color.Black, 0.3f);
        private static Color Mix(Color a, Color b, float t) => Color.FromArgb(a.A, (int)(a.R + ((b.R - a.R) * t)), (int)(a.G + ((b.G - a.G) * t)), (int)(a.B + ((b.B - a.B) * t)));
    }

    /// <summary>
    /// Picks a colour from anywhere on the screen. Applications cannot read foreign pixels under Wayland, so this asks one of the
    /// tools that can.
    /// </summary>
    public static class ScreenColorPicker
    {
        public static void Pick(Action<Color?> done) => Task.Run(() =>
        {
            Color? c = Run("niri", "msg pick-color") ?? Run("hyprpicker", "-f hex") ?? Run("xcolor", "--format hex");
            Application.Post(() => done(c));
        });

        private static Color? Run(string tool, string args)
        {
            try
            {
                using var p = Process.Start(new ProcessStartInfo(tool, args) { RedirectStandardOutput = true, RedirectStandardError = true });
                string output = p.StandardOutput.ReadToEnd();
                p.WaitForExit();
                Match m = Regex.Match(output, "#([0-9A-Fa-f]{6})");
                return p.ExitCode == 0 && m.Success ? Color.FromArgb(255, Color.FromArgb(Convert.ToInt32(m.Groups[1].Value, 16))) : null;
            }
            catch (ComponentModel.Win32Exception) { return null; }
        }
    }
}

namespace System.Windows.Forms
{
    // Only here because the localizer walks every kind of control that has texts.
    public class TreeNode { public string Text { get; set; } = ""; public TreeNodeCollection Nodes { get; } = []; public object Tag { get; set; } public string ToolTipText { get; set; } = ""; }
    public class TreeNodeCollection : Collections.ObjectModel.Collection<TreeNode>;
    public class TreeView : Control { public TreeNodeCollection Nodes { get; } = []; }
    public class ColumnHeader { public string Text { get; set; } = ""; public int Width { get; set; } }
    public class ListView : Control { public Collections.Generic.List<ColumnHeader> Columns { get; } = []; }
    public class DomainUpDown : Control;
    public enum DateTimePickerFormat { Long = 1, Short, Time = 4, Custom = 8 }
    public class DateTimePicker : UpDownBase
    {
        private DateTime value = DateTime.Today;
        public DateTimePicker() => Box.Text = value.ToString("yyyy-MM-dd");
        public DateTimePickerFormat Format { get; set; }
        public string CustomFormat { get; set; }
        public DateTime MinDate { get; set; } = new(1753, 1, 1);
        public DateTime MaxDate { get; set; } = new(9998, 12, 31);
        public event EventHandler ValueChanged;
        public DateTime Value { get { Commit(); return value; } set { this.value = value; Box.Text = value.ToString("yyyy-MM-dd"); Box.Modified = false; ValueChanged?.Invoke(this, EventArgs.Empty); } }
        public override void UpButton() => Value = Value.AddDays(1);
        public override void DownButton() => Value = Value.AddDays(-1);
        internal override void Commit() { if (!Box.Modified) return; Box.Modified = false; if (DateTime.TryParse(Box.Text, out DateTime d) && d >= MinDate && d <= MaxDate) Value = d; else Value = value; }
    }
    public class ToolStripTextBox : ToolStripItem;
    public class ToolStripComboBox : ToolStripItem { public ComboBox ComboBox { get; } = new(); }
}
