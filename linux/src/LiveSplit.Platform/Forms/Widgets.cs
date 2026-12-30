using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;

namespace System.Windows.Forms
{
    public class Label : Control
    {
        public Label() { TabStop = false; }
        protected override Size DefaultSize => new(100, 23);
        protected override Padding DefaultMargin => new(3, 0, 3, 0);
        public ContentAlignment TextAlign { get; set { field = value; Invalidate(); } } = ContentAlignment.TopLeft;
        public bool UseMnemonic { get; set; } = true;
        public bool UseCompatibleTextRendering { get; set; }
        public bool AutoEllipsis { get; set; }
        public BorderStyle BorderStyle { get; set; }
        public FlatStyle FlatStyle { get; set; }
        public Image Image { get; set { field = value; Invalidate(); } }
        public ContentAlignment ImageAlign { get; set; }
        internal string Display => UseMnemonic ? TextRenderer.StripMnemonic(Text) : Text;
        public override Size GetPreferredSize(Size proposed)
        {
            bool wrap = MaximumSize.Width > 0 || (proposed.Width > 1 && this.Parent is TableLayoutPanel);
            int width = MaximumSize.Width > 0 ? MaximumSize.Width : proposed.Width;
            Size s = TextRenderer.MeasureText(Display, Font, new Size(width, 0), wrap ? TextFormatFlags.WordBreak : TextFormatFlags.Default);
            return Constrain(new Size(s.Width + Padding.Horizontal, Math.Max(s.Height, TextRenderer.LineHeight(Font)) + Padding.Vertical));
        }
        protected virtual Color TextColor => Enabled ? ForeColor : Theme.Disabled;
        protected override void OnPaint(PaintEventArgs e)
        {
            Rectangle r = Rectangle.FromLTRB(Padding.Left + 2, Padding.Top, Width - Padding.Right, Height - Padding.Bottom);
            if (Image != null) DrawImage(e.Graphics, Image, ClientRectangle, ImageLayout.Center);
            TextRenderer.DrawText(e.Graphics, Display, Font, r, TextColor, TextRenderer.Flags(TextAlign) | TextFormatFlags.WordBreak | (AutoEllipsis ? TextFormatFlags.EndEllipsis : 0));
            if (BorderStyle != BorderStyle.None) e.Graphics.DrawRectangle(new Pen(Theme.Border), 0, 0, Width - 1, Height - 1);
            base.OnPaint(e);
        }
    }

    public class LinkLabel : Label
    {
        public class Link { public object LinkData { get; set; } public int Start { get; set; } public int Length { get; set; } = -1; public bool Enabled { get; set; } = true; public bool Visited { get; set; } public string Description { get; set; } public string Name { get; set; } }
        public class LinkCollection : List<Link> { public Link Add(int start, int length, object data = null) { var l = new Link { Start = start, Length = length, LinkData = data }; Add(l); return l; } }
        public LinkLabel() => TabStop = true;
        public LinkCollection Links { get; } = [];
        public LinkArea LinkArea { get; set; }
        public Color LinkColor { get; set; } = Color.FromArgb(0, 90, 190);
        public Color ActiveLinkColor { get; set; } = Color.Red;
        public Color VisitedLinkColor { get; set; } = Color.Purple;
        public Color DisabledLinkColor { get; set; } = Theme.Disabled;
        public bool LinkVisited { get; set; }
        public LinkBehavior LinkBehavior { get; set; }
        internal override bool Selectable => true;
        public override Cursor Cursor { get => Cursors.Hand; set { } }
        public event LinkLabelLinkClickedEventHandler LinkClicked;
        protected override Color TextColor => Enabled ? LinkColor : DisabledLinkColor;
        protected virtual void OnLinkClicked(LinkLabelLinkClickedEventArgs e) => LinkClicked?.Invoke(this, e);
        protected override void OnClick(EventArgs e) { base.OnClick(e); OnLinkClicked(new LinkLabelLinkClickedEventArgs(Links.FirstOrDefault() ?? new Link())); }
        protected override void OnKeyDown(KeyEventArgs e) { base.OnKeyDown(e); if (e.KeyCode == Keys.Space) OnClick(EventArgs.Empty); }
        protected override void OnPaint(PaintEventArgs e)
        {
            Font f = Font;
            if (LinkBehavior is not (LinkBehavior.NeverUnderline or LinkBehavior.HoverUnderline)) f = new Font(f, f.Style | FontStyle.Underline);
            TextRenderer.DrawText(e.Graphics, Display, f, new Rectangle(2, 0, Width, Height), TextColor, TextRenderer.Flags(TextAlign) | TextFormatFlags.WordBreak);
        }
    }
    public struct LinkArea(int start, int length) { public int Start { get; set; } = start; public int Length { get; set; } = length; }

    public abstract class ButtonBase : Control
    {
        internal bool Hot, Down;
        protected override Size DefaultSize => new(75, 23);
        internal override bool Selectable => true;
        public FlatStyle FlatStyle { get; set; } = FlatStyle.Standard;
        public FlatButtonAppearance FlatAppearance { get; } = new();
        public bool UseVisualStyleBackColor { get; set; }
        public bool UseMnemonic { get; set; } = true;
        public bool UseCompatibleTextRendering { get; set; }
        public bool AutoEllipsis { get; set; }
        public Image Image { get; set { field = value; Invalidate(); } }
        public ContentAlignment ImageAlign { get; set; } = ContentAlignment.MiddleCenter;
        public virtual ContentAlignment TextAlign { get; set; } = ContentAlignment.MiddleCenter;
        public TextImageRelation TextImageRelation { get; set; }
        internal string Display => UseMnemonic ? TextRenderer.StripMnemonic(Text) : Text;
        protected override void OnMouseEnter(EventArgs e) { Hot = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { Hot = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) Down = true; Invalidate(); base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { Down = false; Invalidate(); base.OnMouseUp(e); }
        protected override void OnKeyDown(KeyEventArgs e) { base.OnKeyDown(e); if (!e.Handled && e.KeyCode == Keys.Space) { e.SuppressKeyPress = true; OnClick(EventArgs.Empty); } }
        internal void PaintFocus(Graphics g, Rectangle r) { if (Focused) g.DrawRectangle(new Pen(Color.FromArgb(120, Theme.Accent)) { DashStyle = DashStyle.Dot }, r); }
    }
    public enum TextImageRelation { Overlay, ImageAboveText, TextAboveImage, ImageBeforeText = 4, TextBeforeImage = 8 }
    public class FlatButtonAppearance { public int BorderSize { get; set; } = 1; public Color BorderColor { get; set; } public Color MouseOverBackColor { get; set; } public Color MouseDownBackColor { get; set; } public Color CheckedBackColor { get; set; } }

    public class Button : ButtonBase, IButtonControl
    {
        public DialogResult DialogResult { get; set; }
        public void NotifyDefault(bool value) { }
        public void PerformClick() { if (Enabled && Visible) OnClick(EventArgs.Empty); }
        public override Size GetPreferredSize(Size proposed)
        {
            Size s = TextRenderer.MeasureText(Display, Font);
            if (Image != null) s = new Size(Math.Max(s.Width, Image.Width), Math.Max(s.Height, Image.Height));
            return Constrain(new Size(s.Width + 10 + Padding.Horizontal, s.Height + 10 + Padding.Vertical));
        }
        protected override void OnClick(EventArgs e)
        {
            Form f = FindForm();
            if (f != null && DialogResult != DialogResult.None) f.DialogResult = DialogResult;
            base.OnClick(e);
        }
        protected override void OnPaintBackground(PaintEventArgs e) { }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            bool isDefault = FindForm()?.AcceptButton == this;
            // A button with its own colour is a colour swatch in LiveSplit's settings; it has to show exactly that colour.
            bool swatch = HasOwnBackColor && BackColor.ToArgb() != SystemColors.Control.ToArgb() && !UseVisualStyleBackColor || FlatStyle == FlatStyle.Flat;
            var r = new Rectangle(0, 0, Width, Height);
            if (swatch)
            {
                if (BackColor.A < 255) g.FillRectangle(new HatchBrush(HatchStyle.LargeCheckerBoard, Color.White, Color.LightGray), r);
                g.FillRectangle(new SolidBrush(BackColor), r);
            }
            else g.FillRectangle(new SolidBrush(!Enabled ? Color.FromArgb(204, 204, 204) : Down ? Theme.ButtonDown : Hot ? Theme.ButtonHot : Theme.Button), r);
            if (BackgroundImage != null) DrawImage(g, BackgroundImage, new Rectangle(3, 3, Width - 6, Height - 6), BackgroundImageLayout);
            if (FlatStyle != FlatStyle.Flat || FlatAppearance.BorderSize > 0) g.DrawRectangle(new Pen(!Enabled ? Color.FromArgb(191, 191, 191) : Hot || Focused || isDefault ? Theme.BorderHot : Theme.Border), 0, 0, Width - 1, Height - 1);
            if (Image != null) DrawImage(g, Image, ClientRectangle, ImageLayout.Center);
            TextRenderer.DrawText(g, Display, Font, new Rectangle(3, 1, Width - 6, Height - 2), Enabled ? ForeColor : Theme.Disabled, TextRenderer.Flags(TextAlign));
            base.OnPaint(e);
        }
    }

    public class CheckBox : ButtonBase
    {
        private CheckState state;
        protected override Size DefaultSize => new(104, 24);
        public bool AutoCheck { get; set; } = true;
        public bool ThreeState { get; set; }
        public Appearance Appearance { get; set; }
        public ContentAlignment CheckAlign { get; set; } = ContentAlignment.MiddleLeft;
        public override ContentAlignment TextAlign { get; set; } = ContentAlignment.MiddleLeft;
        public bool Checked { get => state != CheckState.Unchecked; set { if (value != Checked) CheckState = value ? CheckState.Checked : CheckState.Unchecked; } }
        public CheckState CheckState
        {
            get => state;
            set
            {
                if (state == value) return;
                bool before = Checked;
                state = value;
                if (before != Checked) OnCheckedChanged(EventArgs.Empty);
                OnCheckStateChanged(EventArgs.Empty);
                Invalidate();
            }
        }
        public event EventHandler CheckedChanged, CheckStateChanged;
        protected virtual void OnCheckedChanged(EventArgs e) => CheckedChanged?.Invoke(this, e);
        protected virtual void OnCheckStateChanged(EventArgs e) => CheckStateChanged?.Invoke(this, e);
        protected override void OnClick(EventArgs e) { if (AutoCheck) Checked = !Checked; base.OnClick(e); }
        public override Size GetPreferredSize(Size proposed) { Size s = TextRenderer.MeasureText(Display, Font); return Constrain(new Size(s.Width + 15 + Padding.Horizontal, Math.Max(s.Height, 14) + 3 + Padding.Vertical)); }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            bool right = CheckAlign is ContentAlignment.MiddleRight or ContentAlignment.TopRight or ContentAlignment.BottomRight;
            int y = (Height - 13) / 2, x = right ? Width - 14 : 0;
            Color c = !Enabled ? Color.FromArgb(190, 190, 190) : Hot ? Theme.Accent : Color.FromArgb(80, 80, 80);
            g.FillRectangle(new SolidBrush(Enabled ? Color.White : Color.FromArgb(240, 240, 240)), x, y, 13, 13);
            g.DrawRectangle(new Pen(c), x, y, 12, 12);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            if (state == CheckState.Checked) g.DrawLines(new Pen(c, 1.6f), [new PointF(x + 2.5f, y + 6.5f), new PointF(x + 5f, y + 9f), new PointF(x + 10f, y + 3.5f)]);
            else if (state == CheckState.Indeterminate) g.FillRectangle(new SolidBrush(c), x + 3, y + 3, 7, 7);
            g.SmoothingMode = SmoothingMode.None;
            var r = new Rectangle(right ? 0 : 17, 0, Width - 17, Height);
            TextRenderer.DrawText(g, Display, Font, r, Enabled ? ForeColor : Theme.Disabled, TextRenderer.Flags(TextAlign) | (AutoSize ? 0 : TextFormatFlags.WordBreak));
            if (Text.Length > 0) PaintFocus(g, new Rectangle(15, (Height / 2) - 8, Math.Min(Width - 16, TextRenderer.LineWidth(Display, Font) + 4), 15));
            base.OnPaint(e);
        }
    }

    public class RadioButton : ButtonBase
    {
        private bool isChecked;
        protected override Size DefaultSize => new(104, 24);
        public bool AutoCheck { get; set; } = true;
        public Appearance Appearance { get; set; }
        public ContentAlignment CheckAlign { get; set; } = ContentAlignment.MiddleLeft;
        public override ContentAlignment TextAlign { get; set; } = ContentAlignment.MiddleLeft;
        public bool Checked
        {
            get => isChecked;
            set
            {
                if (isChecked == value) return;
                isChecked = value;
                if (value && AutoCheck && Parent != null) foreach (RadioButton r in Parent.Controls.OfType<RadioButton>()) if (r != this && r.AutoCheck) r.Checked = false;
                OnCheckedChanged(EventArgs.Empty);
                Invalidate();
            }
        }
        public event EventHandler CheckedChanged;
        protected virtual void OnCheckedChanged(EventArgs e) => CheckedChanged?.Invoke(this, e);
        protected override void OnClick(EventArgs e) { if (AutoCheck) Checked = true; base.OnClick(e); }
        public void PerformClick() => OnClick(EventArgs.Empty);
        public override Size GetPreferredSize(Size proposed) { Size s = TextRenderer.MeasureText(Display, Font); return Constrain(new Size(s.Width + 15 + Padding.Horizontal, Math.Max(s.Height, 14) + 3 + Padding.Vertical)); }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            int y = (Height - 13) / 2;
            Color c = !Enabled ? Color.FromArgb(190, 190, 190) : Hot ? Theme.Accent : Color.FromArgb(80, 80, 80);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.FillEllipse(Brushes.White, 0, y, 12, 12);
            g.DrawEllipse(new Pen(c), 0, y, 12, 12);
            if (isChecked) g.FillEllipse(new SolidBrush(c), 3f, y + 3f, 6f, 6f);
            g.SmoothingMode = SmoothingMode.None;
            TextRenderer.DrawText(g, Display, Font, new Rectangle(17, 0, Width - 17, Height), Enabled ? ForeColor : Theme.Disabled, TextRenderer.Flags(TextAlign));
            PaintFocus(g, new Rectangle(15, (Height / 2) - 8, Math.Min(Width - 16, TextRenderer.LineWidth(Display, Font) + 4), 15));
            base.OnPaint(e);
        }
    }

    public class GroupBox : Control
    {
        protected override Size DefaultSize => new(200, 100);
        protected override Padding DefaultPadding => new(3);
        public FlatStyle FlatStyle { get; set; }
        public override Rectangle DisplayRectangle
        {
            get { int top = TextRenderer.LineHeight(Font); return new Rectangle(Padding.Left, Padding.Top + top, Math.Max(0, Width - Padding.Horizontal), Math.Max(0, Height - top - Padding.Vertical)); }
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            int h = TextRenderer.LineHeight(Font), w = TextRenderer.LineWidth(Text, Font);
            var pen = new Pen(Color.FromArgb(220, 220, 220));
            Graphics g = e.Graphics;
            int y = h / 2;
            g.DrawLine(pen, 0, y, 0, Height - 2); g.DrawLine(pen, 0, Height - 2, Width - 1, Height - 2); g.DrawLine(pen, Width - 1, Height - 2, Width - 1, y);
            if (Text.Length > 0) { g.DrawLine(pen, 0, y, 6, y); g.DrawLine(pen, w + 11, y, Width - 1, y); } else g.DrawLine(pen, 0, y, Width - 1, y);
            TextRenderer.DrawText(g, Text, Font, new Rectangle(9, 0, Width - 12, h), Enabled ? ForeColor : Theme.Disabled, TextFormatFlags.EndEllipsis);
            base.OnPaint(e);
        }
    }

    public class PictureBox : Control, ISupportInitialize
    {
        public PictureBox() => TabStop = false;
        protected override Size DefaultSize => new(100, 50);
        public Image Image { get; set { field = value; Invalidate(); } }
        public Image InitialImage { get; set; }
        public Image ErrorImage { get; set; }
        public string ImageLocation { get; set; }
        private static readonly Net.Http.HttpClient http = new() { Timeout = TimeSpan.FromSeconds(20) };
        public void LoadAsync(string url) { ImageLocation = url; LoadAsync(); }
        public async void LoadAsync()
        {
            string url = ImageLocation;
            try
            {
                byte[] data = url.StartsWith("http", StringComparison.OrdinalIgnoreCase) ? await http.GetByteArrayAsync(url).ConfigureAwait(true) : await IO.File.ReadAllBytesAsync(url).ConfigureAwait(true);
                if (!IsDisposed && url == ImageLocation) Image = Image.FromStream(new IO.MemoryStream(data));
            }
            catch (Exception e) when (e is Net.Http.HttpRequestException or IO.IOException or ArgumentException or Threading.Tasks.TaskCanceledException) { Image = ErrorImage; }
        }
        public PictureBoxSizeMode SizeMode { get; set; }
        public BorderStyle BorderStyle { get; set; }
        public void BeginInit() { }
        public void EndInit() { }
        protected override void OnPaint(PaintEventArgs e)
        {
            if (Image is { IsDisposed: false })
                DrawImage(e.Graphics, Image, ClientRectangle, SizeMode switch { PictureBoxSizeMode.Zoom => ImageLayout.Zoom, PictureBoxSizeMode.StretchImage => ImageLayout.Stretch, PictureBoxSizeMode.CenterImage => ImageLayout.Center, _ => ImageLayout.None });
            if (BorderStyle != BorderStyle.None) e.Graphics.DrawRectangle(new Pen(Theme.Border), 0, 0, Width - 1, Height - 1);
            base.OnPaint(e);
        }
    }

    public enum ProgressBarStyle { Blocks, Continuous, Marquee }
    public class ProgressBar : Control
    {
        public ProgressBar() => TabStop = false;
        protected override Size DefaultSize => new(100, 23);
        public int Minimum { get; set; }
        public int Maximum { get; set; } = 100;
        public int Value { get; set { field = value; Invalidate(); } }
        public int Step { get; set; } = 10;
        public int MarqueeAnimationSpeed { get; set; }
        public ProgressBarStyle Style { get; set; }
        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.FillRectangle(new SolidBrush(Color.FromArgb(230, 230, 230)), 0, 0, Width, Height);
            if (Style == ProgressBarStyle.Marquee) { int x = (int)(Environment.TickCount64 / 6 % (Width + 60)) - 60; e.Graphics.FillRectangle(new SolidBrush(Color.FromArgb(6, 176, 37)), x, 0, 60, Height); Invalidate(); }
            else if (Maximum > Minimum) e.Graphics.FillRectangle(new SolidBrush(Color.FromArgb(6, 176, 37)), 0f, 0, Width * (Value - Minimum) / (float)(Maximum - Minimum), Height);
            e.Graphics.DrawRectangle(new Pen(Color.FromArgb(188, 188, 188)), 0, 0, Width - 1, Height - 1);
        }
    }

    public class TrackBar : Control, ISupportInitialize
    {
        private int value, minimum, maximum = 10;
        private bool dragging;
        protected override Size DefaultSize => new(104, 45);
        internal override bool Selectable => true;
        public int Minimum { get => minimum; set { minimum = value; if (maximum < value) maximum = value; if (this.value < value) Value = value; Invalidate(); } }
        public int Maximum { get => maximum; set { maximum = value; if (minimum > value) minimum = value; if (this.value > value) Value = value; Invalidate(); } }
        public int Value
        {
            get => value;
            set { value = Math.Clamp(value, minimum, maximum); if (this.value == value) return; this.value = value; OnValueChanged(EventArgs.Empty); Invalidate(); }
        }
        public int SmallChange { get; set; } = 1;
        public int LargeChange { get; set; } = 5;
        public int TickFrequency { get; set; } = 1;
        public TickStyle TickStyle { get; set; } = TickStyle.BottomRight;
        public Orientation Orientation { get; set; }
        public event EventHandler ValueChanged, Scroll;
        protected virtual void OnValueChanged(EventArgs e) => ValueChanged?.Invoke(this, e);
        protected virtual void OnScroll(EventArgs e) => Scroll?.Invoke(this, e);
        public void BeginInit() { }
        public void EndInit() { }
        public void SetRange(int min, int max) { Minimum = min; Maximum = max; }
        private void Input(int v) { int before = value; Value = v; if (before != value) OnScroll(EventArgs.Empty); }
        private void Drag(int x) => Input(minimum + (int)MathF.Round((x - 8) * (maximum - minimum) / (float)Math.Max(1, Width - 16)));
        protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) { dragging = true; Drag(e.X); } base.OnMouseDown(e); }
        protected override void OnMouseMove(MouseEventArgs e) { if (dragging) Drag(e.X); base.OnMouseMove(e); }
        protected override void OnMouseUp(MouseEventArgs e) { dragging = false; base.OnMouseUp(e); }
        protected override bool IsInputKey(Keys k) => (k & Keys.KeyCode) is Keys.Left or Keys.Right or Keys.Up or Keys.Down;
        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            switch (e.KeyCode)
            {
                case Keys.Left or Keys.Down: Input(value - SmallChange); break;
                case Keys.Right or Keys.Up: Input(value + SmallChange); break;
                case Keys.PageDown: Input(value - LargeChange); break;
                case Keys.PageUp: Input(value + LargeChange); break;
                case Keys.Home: Input(minimum); break;
                case Keys.End: Input(maximum); break;
            }
        }
        protected override void OnMouseWheel(MouseEventArgs e) => base.OnMouseWheel(e);
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            int y = TickStyle == TickStyle.None ? Math.Min(Height / 2, 14) : Math.Min(Height / 2, 12);
            g.FillRectangle(new SolidBrush(Color.FromArgb(231, 234, 234)), 6, y - 2, Width - 12, 4);
            g.DrawRectangle(new Pen(Color.FromArgb(214, 214, 214)), 6, y - 2, Width - 12, 3);
            if (TickStyle != TickStyle.None && maximum > minimum)
                for (int v = minimum; v <= maximum; v += Math.Max(TickFrequency, (maximum - minimum) / 200 + 1)) { int tx = 8 + ((Width - 16) * (v - minimum) / (maximum - minimum)); g.DrawLine(new Pen(Color.FromArgb(180, 180, 180)), tx, y + 11, tx, y + 14); }
            float x = maximum > minimum ? (Width - 16) * (value - minimum) / (float)(maximum - minimum) : 0;
            g.FillRectangle(new SolidBrush(!Enabled ? Color.FromArgb(204, 204, 204) : dragging ? Color.FromArgb(60, 60, 60) : Theme.Accent), 4 + x, y - 9, 8, 18);
            PaintIfFocused(g);
            base.OnPaint(e);
        }
        private void PaintIfFocused(Graphics g) { if (Focused) g.DrawRectangle(new Pen(Color.FromArgb(120, Theme.Accent)) { DashStyle = DashStyle.Dot }, 0, 0, Width - 1, Height - 1); }
    }

    public class TabPage : Panel
    {
        public TabPage() { }
        public TabPage(string text) => Text = text;
        public bool UseVisualStyleBackColor { get; set; }
        public string ToolTipText { get; set; }
        public int ImageIndex { get; set; }
        public override string Text { get => base.Text; set { base.Text = value; Parent?.Invalidate(); } }
        protected override Color OwnBackColor => SystemColors.Control;
    }

    public class TabControl : Control
    {
        private int selected = -1, hot = -1;
        private const int Head = 22;
        public TabControl() => TabPages = new TabPageCollection(this);
        protected override Size DefaultSize => new(200, 100);
        internal override bool Selectable => true;
        public TabPageCollection TabPages { get; }
        public TabAlignment Alignment { get; set; }
        public Size ItemSize { get; set; }
        public new Point Padding { get; set; } = new(6, 3);
        public bool Multiline { get; set; }
        public int TabCount => TabPages.Count;
        public override Rectangle DisplayRectangle => new(4, Head, Math.Max(0, Width - 8), Math.Max(0, Height - Head - 4));
        public event EventHandler SelectedIndexChanged;
        public event TabControlEventHandler Selected, Deselected;
        public event TabControlCancelEventHandler Selecting, Deselecting;
        public int SelectedIndex
        {
            get => selected;
            set
            {
                if (value == selected || value >= TabPages.Count) return;
                if (selected >= 0 && Realized)
                {
                    TabPage old = SelectedTab;
                    var c = new TabControlCancelEventArgs(old, selected, false, TabControlAction.Deselecting);
                    Deselecting?.Invoke(this, c);
                    if (c.Cancel) return;
                    Deselected?.Invoke(this, new TabControlEventArgs(old, selected, TabControlAction.Deselected));
                    var n = new TabControlCancelEventArgs(value >= 0 ? TabPages[value] : null, value, false, TabControlAction.Selecting);
                    Selecting?.Invoke(this, n);
                    if (n.Cancel) return;
                }
                selected = value;
                Sync();
                if (!Realized) return;
                Selected?.Invoke(this, new TabControlEventArgs(SelectedTab, selected, TabControlAction.Selected));
                SelectedIndexChanged?.Invoke(this, EventArgs.Empty);
            }
        }
        public TabPage SelectedTab { get => selected >= 0 && selected < TabPages.Count ? TabPages[selected] : null; set => SelectedIndex = TabPages.IndexOf(value); }
        public void SelectTab(TabPage p) => SelectedTab = p;
        public void SelectTab(int i) => SelectedIndex = i;
        internal void Sync()
        {
            foreach (TabPage p in TabPages) { p.Dock = DockStyle.Fill; p.Visible = p == SelectedTab; }
            RevealTab();
            PerformLayout(); Invalidate();
        }
        protected override void OnControlAdded(ControlEventArgs e) { base.OnControlAdded(e); if (selected < 0 && TabPages.Count > 0) selected = 0; Sync(); }
        protected override void OnControlRemoved(ControlEventArgs e) { base.OnControlRemoved(e); if (selected >= TabPages.Count) selected = TabPages.Count - 1; Sync(); }
        private int scrollTab;                          // index of the first tab shown
        private const int Arrow = 18;
        private int TabWidth(TabPage p) => Math.Max(42, TextRenderer.LineWidth(p.Text, Font) + 14);
        private bool Overflows => TabPages.Sum(TabWidth) > Width - 4;
        private int Visible0 => Overflows ? Width - (2 * Arrow) - 4 : Width;
        private void RevealTab()
        {
            if (!Overflows) { scrollTab = 0; return; }
            if (selected < scrollTab) scrollTab = Math.Max(0, selected);
            while (scrollTab < selected && GetTabRect(selected).Right > Visible0) scrollTab++;
        }
        private void ScrollTabs(int d) { if (!Overflows) return; if (d < 0 || GetTabRect(TabPages.Count - 1).Right > Visible0) scrollTab = Math.Clamp(scrollTab + d, 0, TabPages.Count - 1); Invalidate(); }
        protected override void OnMouseWheel(MouseEventArgs e) { if (e.Y < Head && Overflows) ScrollTabs(e.Delta > 0 ? -1 : 1); else base.OnMouseWheel(e); }
        private IEnumerable<Rectangle> Tabs() { int x = 2 - TabPages.Take(scrollTab).Sum(TabWidth); foreach (TabPage p in TabPages) { int w = TabWidth(p); yield return new Rectangle(x, 0, w, Head - 1); x += w; } }
        public Rectangle GetTabRect(int i) => Tabs().ElementAt(i);
        private int At(Point p) { if (p.X >= Visible0) return -1; int i = 0; foreach (Rectangle r in Tabs()) { if (r.Contains(p)) return i; i++; } return -1; }
        protected override void OnMouseDown(MouseEventArgs e) { if (Overflows && e.Y < Head && e.X >= Width - (2 * Arrow)) ScrollTabs(e.X < Width - Arrow ? -1 : 1); int i = At(e.Location); if (i >= 0) SelectedIndex = i; base.OnMouseDown(e); }
        protected override void OnMouseMove(MouseEventArgs e) { int i = At(e.Location); if (i != hot) { hot = i; Invalidate(); } base.OnMouseMove(e); }
        protected override void OnMouseLeave(EventArgs e) { hot = -1; Invalidate(); base.OnMouseLeave(e); }
        protected override bool IsInputKey(Keys k) => (k & Keys.KeyCode) is Keys.Left or Keys.Right;
        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Left && selected > 0) SelectedIndex--;
            if (e.KeyCode == Keys.Right && selected < TabPages.Count - 1) SelectedIndex++;
            base.OnKeyDown(e);
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            var pen = new Pen(Color.FromArgb(217, 217, 217));
            g.FillRectangle(new SolidBrush(SystemColors.Control), 0, Head - 2, Width, Height - Head + 2);
            g.DrawRectangle(pen, 0, Head - 2, Width - 1, Height - Head + 1);
            int i = 0;
            foreach (Rectangle r in Tabs())
            {
                bool sel = i == selected;
                if (r.Right < 0 || r.X > Visible0) { i++; continue; }
                Rectangle t = sel ? new Rectangle(r.X - 2, 0, r.Width + 4, Head - 1) : new Rectangle(r.X, 2, r.Width, Head - 4);
                g.FillRectangle(new SolidBrush(sel ? SystemColors.Control : i == hot ? Color.FromArgb(216, 234, 249) : Color.FromArgb(225, 225, 225)), t);
                g.DrawLine(pen, t.X, t.Y, t.Right - 1, t.Y); g.DrawLine(pen, t.X, t.Y, t.X, Head - 3); g.DrawLine(pen, t.Right - 1, t.Y, t.Right - 1, Head - 3);
                TextRenderer.DrawText(g, TabPages[i].Text, Font, new Rectangle(t.X, t.Y, t.Width, t.Height), ForeColor, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                i++;
            }
            if (Overflows)
            {
                g.FillRectangle(new SolidBrush(SystemColors.Control), Visible0, 0, Width - Visible0, Head - 2);
                g.DrawLine(pen, Visible0, Head - 2, Width - 1, Head - 2);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                for (int k = 0; k < 2; k++)
                {
                    int ax = Width - ((2 - k) * Arrow);
                    g.FillRectangle(new SolidBrush(Theme.Button), ax, 2, Arrow - 1, Head - 6);
                    float m = ax + (Arrow / 2f) - 0.5f, h = (Head - 2) / 2f, d = k == 0 ? 2 : -2;
                    g.DrawLines(new Pen(Color.FromArgb(70, 70, 70), 1.3f), [new PointF(m + d, h - 4), new PointF(m - d, h), new PointF(m + d, h + 4)]);
                }
                g.SmoothingMode = SmoothingMode.None;
            }
            base.OnPaint(e);
        }

        public class TabPageCollection(TabControl owner) : IEnumerable<TabPage>
        {
            private IEnumerable<TabPage> Pages => owner.Controls.OfType<TabPage>();
            public int Count => Pages.Count();
            public TabPage this[int i] => Pages.ElementAt(i);
            public TabPage this[string key] => Pages.FirstOrDefault(p => p.Name == key);
            public void Add(TabPage p) => owner.Controls.Add(p);
            public void Add(string text) => Add(new TabPage(text));
            public void AddRange(TabPage[] ps) { foreach (TabPage p in ps) Add(p); }
            public void Insert(int i, TabPage p) { owner.Controls.Add(p); owner.Controls.SetChildIndex(p, i); owner.Sync(); }
            public void Remove(TabPage p) => owner.Controls.Remove(p);
            public void RemoveAt(int i) => Remove(this[i]);
            public void Clear() => owner.Controls.Clear();
            public bool Contains(TabPage p) => Pages.Contains(p);
            public int IndexOf(TabPage p) { int i = 0; foreach (TabPage x in Pages) { if (x == p) return i; i++; } return -1; }
            public IEnumerator<TabPage> GetEnumerator() => Pages.ToList().GetEnumerator();
            Collections.IEnumerator Collections.IEnumerable.GetEnumerator() => GetEnumerator();
        }
    }

    public class SplitterPanel : Panel { }
    public class SplitContainer : ContainerControl, ISupportInitialize
    {
        private int distance = 50;
        private bool dragging;
        private Size laidOut;
        public SplitContainer() { base.Controls.Add(Panel1); base.Controls.Add(Panel2); }
        protected override Size DefaultSize => new(150, 100);
        public SplitterPanel Panel1 { get; } = new();
        public SplitterPanel Panel2 { get; } = new();
        public int SplitterDistance { get => distance; set { distance = value; laidOut = Size; PerformLayout(); } }
        public int SplitterWidth { get; set; } = 4;
        public int Panel1MinSize { get; set; } = 25;
        public int Panel2MinSize { get; set; } = 25;
        public bool Panel1Collapsed { get; set { field = value; PerformLayout(); } }
        public bool Panel2Collapsed { get; set { field = value; PerformLayout(); } }
        public bool IsSplitterFixed { get; set; }
        public FixedPanel FixedPanel { get; set; }
        public Orientation Orientation { get; set; } = Orientation.Vertical;
        public BorderStyle BorderStyle { get; set; }
        public event SplitterEventHandler SplitterMoved;
        public void BeginInit() { }
        public void EndInit() => PerformLayout();
        protected override void OnLayout(LayoutEventArgs e)
        {
            bool vertical = Orientation == Orientation.Vertical;
            int total = vertical ? Width : Height, before = vertical ? laidOut.Width : laidOut.Height;
            if (before > 0 && total != before && FixedPanel != FixedPanel.Panel1) distance = FixedPanel == FixedPanel.Panel2 ? distance + total - before : (int)((long)distance * total / before);
            laidOut = Size;
            int d = Math.Clamp(distance, Panel1MinSize, Math.Max(Panel1MinSize, total - Panel2MinSize - SplitterWidth));
            if (Panel1Collapsed) d = -SplitterWidth;
            if (Panel2Collapsed) d = total;
            Panel1.LayoutBounds(vertical ? new Rectangle(0, 0, Math.Max(0, d), Height) : new Rectangle(0, 0, Width, Math.Max(0, d)));
            Panel2.LayoutBounds(vertical ? new Rectangle(d + SplitterWidth, 0, Math.Max(0, Width - d - SplitterWidth), Height) : new Rectangle(0, d + SplitterWidth, Width, Math.Max(0, Height - d - SplitterWidth)));
        }
        public override Cursor Cursor { get => IsSplitterFixed ? base.Cursor : Orientation == Orientation.Vertical ? Cursors.VSplit : Cursors.HSplit; set => base.Cursor = value; }
        protected override void OnControlAdded(ControlEventArgs e) { base.OnControlAdded(e); e.Control.Cursor = Cursors.Default; }
        protected override void OnMouseDown(MouseEventArgs e) { dragging = !IsSplitterFixed; base.OnMouseDown(e); }
        protected override void OnMouseMove(MouseEventArgs e) { if (dragging) SplitterDistance = Orientation == Orientation.Vertical ? e.X : e.Y; base.OnMouseMove(e); }
        protected override void OnMouseUp(MouseEventArgs e) { if (dragging) { dragging = false; SplitterMoved?.Invoke(this, new SplitterEventArgs(e.X, e.Y)); } base.OnMouseUp(e); }
    }

    public class AxHost : Control { public class State { public State(IO.Stream s = null, int a = 0, bool b = false, string c = null) { } } public State OcxState { get; set; } }

    public class ToolTip : Component
    {
        private static readonly List<WeakReference<ToolTip>> all = [];
        private static PopupHost current;
        private readonly Dictionary<Control, string> texts = [];
        public ToolTip() { all.Add(new WeakReference<ToolTip>(this)); }
        public ToolTip(IContainer c) : this() => c.Add(this);
        public int AutoPopDelay { get; set; } = 5000;
        public int InitialDelay { get; set; } = 500;
        public int ReshowDelay { get; set; } = 100;
        public int AutomaticDelay { get; set; }
        public bool ShowAlways { get; set; }
        public bool Active { get; set; } = true;
        public bool IsBalloon { get; set; }
        public string ToolTipTitle { get; set; } = "";
        public ToolTipIcon ToolTipIcon { get; set; }
        public void SetToolTip(Control c, string text) { if (string.IsNullOrEmpty(text)) texts.Remove(c); else texts[c] = text; }
        public string GetToolTip(Control c) => texts.GetValueOrDefault(c, "");
        public void RemoveAll() => texts.Clear();
        public void Show(string text, IWin32Window w, Point p, int duration = 5000) => Display(text, (Control)w, p);
        public void Show(string text, IWin32Window w, int x, int y, int duration = 5000) => Display(text, (Control)w, new Point(x, y));
        public void Hide(IWin32Window w) => HideAll();
        internal static void HideAll() { current?.Close(); current = null; }
        internal static void ShowFor(Control c, WindowHost host)
        {
            foreach (WeakReference<ToolTip> r in all)
                if (r.TryGetTarget(out ToolTip t) && t.Active && t.texts.TryGetValue(c, out string text))
                {
                    Point o = c.OriginInRoot();
                    t.Display(text, c, new Point(host.ClientPointer.X - o.X + 8, host.ClientPointer.Y - o.Y + 18));
                    return;
                }
        }
        private void Display(string text, Control c, Point p)
        {
            HideAll();
            if (c.FindHost() == null) return;
            if (ToolTipTitle.Length > 0) text = ToolTipTitle + "\n" + text;
            Size s = TextRenderer.MeasureText(text, SystemFonts.DefaultFont, new Size(420, 0), TextFormatFlags.WordBreak);
            var tip = new TipControl { Text = text, Size = new Size(Math.Min(s.Width, 420) + 4, s.Height + 6), BackColor = Color.FromArgb(255, 255, 255) };
            current = new PopupHost(tip, c, p, true);
        }
        private sealed class TipControl : Control
        {
            protected override void OnPaint(PaintEventArgs e)
            {
                e.Graphics.DrawRectangle(new Pen(Color.FromArgb(118, 118, 118)), 0, 0, Width - 1, Height - 1);
                TextRenderer.DrawText(e.Graphics, Text, Font, new Rectangle(4, 3, Width - 6, Height - 4), Color.FromArgb(70, 70, 70), TextFormatFlags.WordBreak);
            }
        }
    }
}
