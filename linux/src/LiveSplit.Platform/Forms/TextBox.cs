using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Text;

namespace System.Windows.Forms
{
    public enum CharacterCasing { Normal, Upper, Lower }
    public class AutoCompleteStringCollection : List<string> { public void AddRange(string[] s) => base.AddRange(s); }

    public abstract class TextBoxBase : Control, ITextInput
    {
        private int caret, anchor, scrollX, scrollLine;
        private bool dragging, readOnly;
        private readonly Stack<(string, int)> undo = new();
        internal List<(int start, int end)> Lines0 = [(0, 0)];

        protected override Size DefaultSize => new(100, 20);
        protected override Color OwnBackColor => readOnly || !Enabled ? SystemColors.Control : SystemColors.Window;
        protected override Color OwnForeColor => SystemColors.WindowText;
        public override Cursor Cursor { get => Cursors.IBeam; set => base.Cursor = value; }
        internal override bool Selectable => true;
        public virtual bool Multiline { get; set { field = value; Rebuild(); } }
        public bool WordWrap { get; set; } = true;
        public bool AcceptsTab { get; set; }
        public bool AcceptsReturn { get; set; }
        public bool HideSelection { get; set; } = true;
        public bool ShortcutsEnabled { get; set; } = true;
        public bool Modified { get; set; }
        public int MaxLength { get; set; } = 32767;
        public BorderStyle BorderStyle { get; set; } = BorderStyle.Fixed3D;
        public HorizontalAlignment TextAlign { get; set { field = value; Invalidate(); } }
        public bool ReadOnly { get => readOnly; set { readOnly = value; Invalidate(); } }
        public int PreferredHeight => TextRenderer.LineHeight(Font) + 7;
        public string[] Lines { get => Text.Replace("\r\n", "\n").Split('\n'); set => Text = string.Join(Environment.NewLine, value); }
        internal bool Borderless;
        protected virtual string Shown0 => Text;
        internal int LineHeight => TextRenderer.LineHeight(Font);
        private int VisibleLines => Math.Max(1, (Height - 6) / LineHeight);

        public int TextLength => Text.Length;
        public int SelectionStart { get => Math.Min(caret, anchor); set { anchor = caret = Math.Clamp(value, 0, Text.Length); Reveal(); } }
        public int SelectionLength { get => Math.Abs(caret - anchor); set { int s = SelectionStart; anchor = s; caret = Math.Clamp(s + value, 0, Text.Length); Reveal(); } }
        public string SelectedText { get => Text.Substring(SelectionStart, SelectionLength); set => Replace(value); }
        public void Select(int start, int length) { anchor = Math.Clamp(start, 0, Text.Length); caret = Math.Clamp(start + length, 0, Text.Length); Reveal(); }
        public void SelectAll() { anchor = 0; caret = Text.Length; Invalidate(); }
        public void DeselectAll() => SelectionLength = 0;
        public void Clear() => Text = "";
        public virtual void AppendText(string s) { Text += s; caret = anchor = Text.Length; ScrollToCaret(); }
        public void ScrollToCaret() => Reveal();
        public void Copy() { if (SelectionLength > 0) Clipboard.SetText(SelectedText); }
        public void Cut() { Copy(); if (!readOnly) Replace(""); }
        public void Paste() { string s = Clipboard.GetText(); if (!Multiline) s = s.Replace("\r", "").Replace("\n", ""); Replace(s); }
        public void Undo() { if (undo.TryPop(out (string text, int caret) u)) { base.Text = u.text; caret = anchor = Math.Min(u.caret, Text.Length); Reveal(); } }
        public bool CanUndo => undo.Count > 0;

        public override string Text
        {
            get => base.Text;
            set
            {
                value ??= "";
                if (value == base.Text) return;
                if (caret > value.Length) caret = value.Length;
                if (anchor > value.Length) anchor = value.Length;
                base.Text = value;
                Rebuild();
            }
        }

        private void Replace(string s)
        {
            if (readOnly && Realized) return;
            int start = SelectionStart, length = SelectionLength;
            if (MaxLength > 0 && Text.Length - length + s.Length > MaxLength) s = s[..Math.Max(0, MaxLength - Text.Length + length)];
            undo.Push((Text, caret));
            string next = Text.Remove(start, length).Insert(start, s);
            caret = anchor = start + s.Length;
            Modified = true;
            Rebuild(next);
            base.Text = next;
            Reveal();
        }

        void ITextInput.InsertChar(char c) { if (!readOnly && c >= ' ') Typed(c.ToString()); }
        internal virtual void Typed(string s) => Replace(s);

        internal void Rebuild(string text = null)
        {
            text ??= Text;
            Lines0 = [];
            if (!Multiline) { Lines0.Add((0, text.Length)); scrollLine = 0; return; }
            int width = Math.Max(20, Width - 8 - ScrollBarPainter.Width), start = 0;
            while (true)
            {
                int nl = text.IndexOf('\n', start);
                int end = nl < 0 ? text.Length : nl > start && text[nl - 1] == '\r' ? nl - 1 : nl;
                if (WordWrap)
                {
                    int s = start;
                    foreach (string piece in TextRenderer.Lines(text[start..end], Font, width, true)) { Lines0.Add((s, s + piece.Length)); s += piece.Length; }
                    if (s == start && end == start && (Lines0.Count == 0 || Lines0[^1].start != start)) Lines0.Add((start, start));
                }
                else Lines0.Add((start, end));
                if (nl < 0) break;
                start = nl + 1;
            }
            scrollLine = Math.Clamp(scrollLine, 0, Math.Max(0, Lines0.Count - VisibleLines));
        }

        protected override void OnSizeChanged(EventArgs e) { base.OnSizeChanged(e); if (Multiline) Rebuild(); }
        protected override void OnFontChanged(EventArgs e) { base.OnFontChanged(e); if (Lines0 != null) Rebuild(); }
        private int LineOf(int pos) { for (int i = Lines0.Count - 1; i >= 0; i--) if (pos >= Lines0[i].start) return i; return 0; }
        internal virtual int WidthOf(int from, int to) => TextRenderer.LineWidth(Shown0[from..to], Font);

        private void Reveal()
        {
            int line = LineOf(caret);
            if (Multiline)
            {
                if (line < scrollLine) scrollLine = line;
                else if (line >= scrollLine + VisibleLines) scrollLine = line - VisibleLines + 1;
            }
            else
            {
                int x = WidthOf(0, Math.Min(caret, Shown0.Length)), room = Math.Max(10, Width - 8);
                if (x - scrollX > room) scrollX = x - room;
                if (x < scrollX) scrollX = Math.Max(0, x - (room / 3));
                if (WidthOf(0, Shown0.Length) <= room) scrollX = 0;
            }
            Invalidate();
        }

        private int LineX(int i)
        {
            (int s, int e) = Lines0[i];
            int w = WidthOf(s, e), room = Width - 7;
            return TextAlign == HorizontalAlignment.Right && w < room ? Width - 4 - w : TextAlign == HorizontalAlignment.Center && w < room ? (Width - w) / 2 : 3 - scrollX;
        }
        private int TextTop => Multiline ? 3 : Math.Max(0, (Height - LineHeight) / 2);

        private int IndexAt(Point p)
        {
            int line = Math.Clamp(scrollLine + ((p.Y - TextTop) / LineHeight), 0, Lines0.Count - 1);
            (int s, int e) = Lines0[line];
            int x = LineX(line);
            for (int i = s; i < e; i++)
            {
                int w = WidthOf(i, i + 1);
                if (p.X < x + (w / 2)) return i;
                x += w;
            }
            return e;
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                if (Multiline && Lines0.Count > VisibleLines && e.X >= Width - ScrollBarPainter.Width - 1) { scrollDrag = true; ScrollTo(e.Y); }
                else
                {
                    caret = IndexAt(e.Location);
                    if ((ModifierKeys & Keys.Shift) == 0) anchor = caret;
                    dragging = true;
                    if (e.Clicks == 2) { anchor = WordEdge(caret, -1); caret = WordEdge(caret, 1); dragging = false; }
                }
                Invalidate();
            }
            else if (e.Button == MouseButtons.Right && ContextMenuStrip == null && ShortcutsEnabled)
            {
                var menu = new ContextMenuStrip();
                menu.Items.Add(new ToolStripMenuItem("Cut", null, (_, _) => Cut()) { Enabled = !readOnly && SelectionLength > 0 });
                menu.Items.Add(new ToolStripMenuItem("Copy", null, (_, _) => Copy()) { Enabled = SelectionLength > 0 });
                menu.Items.Add(new ToolStripMenuItem("Paste", null, (_, _) => Paste()) { Enabled = !readOnly && Clipboard.ContainsText() });
                menu.Items.Add(new ToolStripSeparator());
                menu.Items.Add(new ToolStripMenuItem("Select All", null, (_, _) => SelectAll()));
                Application.Post(() => menu.Show(this, e.Location));
            }
            base.OnMouseDown(e);
        }
        private bool scrollDrag;
        private void ScrollTo(int y) { scrollLine = Math.Clamp(ScrollBarPainter.ValueAt(y, Height, Lines0.Count, VisibleLines), 0, Math.Max(0, Lines0.Count - VisibleLines)); Invalidate(); }
        protected override void OnMouseMove(MouseEventArgs e) { if (scrollDrag) ScrollTo(e.Y); else if (dragging) { caret = IndexAt(e.Location); Reveal(); } base.OnMouseMove(e); }
        protected override void OnMouseUp(MouseEventArgs e) { dragging = scrollDrag = false; base.OnMouseUp(e); }
        protected override void OnMouseWheel(MouseEventArgs e)
        {
            if (Multiline && Lines0.Count > VisibleLines) { scrollLine = Math.Clamp(scrollLine - (e.Delta / 40), 0, Lines0.Count - VisibleLines); Invalidate(); if (e is HandledMouseEventArgs h) h.Handled = true; }
            else base.OnMouseWheel(e);
        }

        private int WordEdge(int i, int dir)
        {
            string t = Text;
            if (dir < 0) { while (i > 0 && char.IsWhiteSpace(t[i - 1])) i--; while (i > 0 && !char.IsWhiteSpace(t[i - 1])) i--; }
            else { while (i < t.Length && !char.IsWhiteSpace(t[i])) i++; while (i < t.Length && char.IsWhiteSpace(t[i]) && t[i] != '\n') i++; }
            return i;
        }

        protected override bool IsInputKey(Keys k)
        {
            Keys c = k & Keys.KeyCode;
            return c is Keys.Left or Keys.Right || (c is Keys.Up or Keys.Down) || (c == Keys.Enter && Multiline && AcceptsReturn) || (c == Keys.Tab && AcceptsTab);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.Handled) return;
            bool shift = e.Shift, ctrl = e.Control;
            void Go(int to) { caret = Math.Clamp(to, 0, Text.Length); if (!shift) anchor = caret; Reveal(); }
            int line = LineOf(caret);
            switch (e.KeyCode)
            {
                case Keys.Left: Go(!shift && SelectionLength > 0 && !ctrl ? SelectionStart : ctrl ? WordEdge(caret, -1) : caret - (caret > 1 && Text[caret - 1] == '\n' && Text[caret - 2] == '\r' ? 2 : 1)); break;
                case Keys.Right: Go(!shift && SelectionLength > 0 && !ctrl ? SelectionStart + SelectionLength : ctrl ? WordEdge(caret, 1) : caret + (caret + 1 < Text.Length && Text[caret] == '\r' ? 2 : 1)); break;
                case Keys.Up when Multiline: if (line > 0) Go(Math.Min(Lines0[line - 1].start + caret - Lines0[line].start, Lines0[line - 1].end)); break;
                case Keys.Down when Multiline: if (line < Lines0.Count - 1) Go(Math.Min(Lines0[line + 1].start + caret - Lines0[line].start, Lines0[line + 1].end)); break;
                case Keys.Home: Go(ctrl ? 0 : Lines0[line].start); break;
                case Keys.End: Go(ctrl ? Text.Length : Lines0[line].end); break;
                case Keys.Back when !readOnly:
                    if (SelectionLength == 0) anchor = ctrl ? WordEdge(caret, -1) : Math.Max(0, caret - (caret > 1 && Text[caret - 1] == '\n' && Text[caret - 2] == '\r' ? 2 : 1));
                    if (SelectionLength > 0) Replace("");
                    break;
                case Keys.Delete when !readOnly && !shift:
                    if (SelectionLength == 0) anchor = ctrl ? WordEdge(caret, 1) : Math.Min(Text.Length, caret + (caret + 1 < Text.Length && Text[caret] == '\r' ? 2 : 1));
                    if (SelectionLength > 0) Replace("");
                    break;
                case Keys.Enter when Multiline && !readOnly: Replace(Environment.NewLine); break;
                case Keys.A when ctrl && ShortcutsEnabled: SelectAll(); break;
                case Keys.C when ctrl && ShortcutsEnabled: Copy(); break;
                case Keys.X when ctrl && ShortcutsEnabled: Cut(); break;
                case Keys.V when ctrl && ShortcutsEnabled && !readOnly: Paste(); break;
                case Keys.Insert when shift && ShortcutsEnabled && !readOnly: Paste(); break;
                case Keys.Z when ctrl && ShortcutsEnabled && !readOnly: Undo(); break;
                default: return;
            }
        }

        public override Size GetPreferredSize(Size proposed) => new(Width, Multiline ? Height : PreferredHeight);

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            string text = Shown0;
            int first = Multiline ? scrollLine : 0, last = Multiline ? Math.Min(Lines0.Count, first + VisibleLines + 1) : 1;
            int selStart = SelectionStart, selEnd = selStart + SelectionLength;
            bool showSelection = selEnd > selStart && (Focused || !HideSelection);
            for (int i = first; i < last; i++)
            {
                (int s, int en) = Lines0[i];
                en = Math.Min(en, text.Length);
                int x = LineX(i), y = TextTop + ((i - first) * LineHeight);
                DrawSegment(g, text, s, en, x, y, Enabled ? ForeColor : Theme.Disabled);
                if (showSelection && selStart < Math.Max(en, s + 1) && selEnd > s)
                {
                    int a = Math.Max(s, selStart), b = Math.Min(en, selEnd);
                    int ax = x + WidthOf(s, a), bx = x + WidthOf(s, b);
                    g.FillRectangle(new SolidBrush(SystemColors.Highlight), ax, y, Math.Max(bx - ax, b == a ? 3 : 0), LineHeight);
                    TextRenderer.DrawLine(g, text[a..b], Font, ax, y, SystemColors.HighlightText);
                }
                if (Focused && !readOnly && LineOf(caret) == i && selEnd == selStart)
                {
                    int cx = x + WidthOf(s, Math.Min(caret, en));
                    if (Environment.TickCount64 / 530 % 2 == 0) g.FillRectangle(new SolidBrush(ForeColor), cx, y, 1, LineHeight);
                    CaretBlink.Request(this);
                }
            }
            if (Text.Length == 0 && PlaceholderText.Length > 0 && !Focused) TextRenderer.DrawLine(g, PlaceholderText, Font, 3, TextTop, Theme.Disabled);
            if (Multiline && Lines0.Count > VisibleLines) ScrollBarPainter.Draw(g, new Rectangle(Width - ScrollBarPainter.Width - 1, 1, ScrollBarPainter.Width, Height - 2), scrollLine, Lines0.Count, VisibleLines);
            if (BorderStyle != BorderStyle.None && !Borderless) g.DrawRectangle(new Pen(Focused ? Theme.BorderHot : Color.FromArgb(122, 122, 122)), 0, 0, Width - 1, Height - 1);
            base.OnPaint(e);
        }
        internal virtual void DrawSegment(Graphics g, string text, int s, int e, int x, int y, Color c) => TextRenderer.DrawLine(g, text[s..e], Font, x, y, c);
        public string PlaceholderText { get; set; } = "";
    }

    internal static class CaretBlink
    {
        private static Timer timer;
        private static WeakReference<Control> control = new(null);
        public static void Request(Control c)
        {
            control = new WeakReference<Control>(c);
            if (timer != null) return;
            timer = new Timer { Interval = 265 };
            timer.Tick += (_, _) => { if (control.TryGetTarget(out Control t) && t.Focused) t.Invalidate(); else { timer.Stop(); timer = null; } };
            timer.Start();
        }
    }

    public class TextBox : TextBoxBase
    {
        public bool UseSystemPasswordChar { get; set { field = value; Invalidate(); } }
        public char PasswordChar { get; set; }
        public ScrollBars ScrollBars { get; set; }
        public CharacterCasing CharacterCasing { get; set; }
        public AutoCompleteMode AutoCompleteMode { get; set; }
        public AutoCompleteSource AutoCompleteSource { get; set; }
        public AutoCompleteStringCollection AutoCompleteCustomSource { get; set; } = [];
        protected override string Shown0 => UseSystemPasswordChar || PasswordChar != 0 ? new string(PasswordChar != 0 ? PasswordChar : '●', Text.Length) : Text;
    }

    public class RichTextBox : TextBoxBase
    {
        private struct Style { public int Start; public Font Font; public Color Color, Back; }
        private readonly List<Style> styles = [];
        private Font selFont;
        private Color selColor, selBack;
        public RichTextBox() => base.Multiline = true;
        public RichTextBoxScrollBars ScrollBars { get; set; }
        public bool DetectUrls { get; set; } = true;
        public string Rtf { get => Text; set => Text = value; }
        public Font SelectionFont { get => selFont ?? Font; set => selFont = value; }
        public Color SelectionColor { get => selColor.IsEmpty ? ForeColor : selColor; set => selColor = value; }
        public Color SelectionBackColor { get => selBack; set => selBack = value; }
        public HorizontalAlignment SelectionAlignment { get; set; }
        public int ZoomFactor { get; set; } = 1;
        public event LinkClickedEventHandler LinkClicked;
        public override void AppendText(string s)
        {
            styles.Add(new Style { Start = Text.Length, Font = selFont, Color = selColor, Back = selBack });
            base.AppendText(s);
        }
        private int StyleAt(int i) { int n = styles.FindLastIndex(s => s.Start <= i); return n; }
        private (Font f, Color c, int until) At(int i, int end)
        {
            int n = StyleAt(i);
            if (n < 0) return (Font, Color.Empty, styles.Count > 0 ? Math.Min(end, styles[0].Start) : end);
            // The control lays out with one line height, so only the style of the font is honoured.
            Font f = styles[n].Font == null ? Font : new Font(Font, styles[n].Font.Style);
            return (f, styles[n].Color, n + 1 < styles.Count ? Math.Min(end, styles[n + 1].Start) : end);
        }
        internal override int WidthOf(int from, int to)
        {
            int w = 0;
            while (from < to) { (Font f, _, int until) = At(from, to); w += TextRenderer.LineWidth(Text[from..until], f); from = until; }
            return w;
        }
        internal override void DrawSegment(Graphics g, string text, int s, int e, int x, int y, Color c)
        {
            while (s < e)
            {
                (Font f, Color own, int until) = At(s, e);
                string part = text[s..until];
                TextRenderer.DrawLine(g, part, f, x, y, own.IsEmpty ? c : own);
                x += TextRenderer.LineWidth(part, f);
                s = until;
            }
        }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (!DetectUrls || LinkClicked == null || SelectionLength > 0) return;
            int i = SelectionStart, a = i, b = i;
            while (a > 0 && !char.IsWhiteSpace(Text[a - 1])) a--;
            while (b < Text.Length && !char.IsWhiteSpace(Text[b])) b++;
            string word = Text[a..b];
            if (word.StartsWith("http://") || word.StartsWith("https://")) LinkClicked(this, new LinkClickedEventArgs(word));
        }
    }

    public abstract class UpDownBase : ContainerControl
    {
        internal readonly TextBox Box = new() { Borderless = true, TabStop = true };
        private int repeat;
        private Timer timer;
        protected UpDownBase()
        {
            Controls.Add(Box);
            Box.KeyDown += (_, e) => { OnKeyDown(e); if (e.KeyCode == Keys.Up) { UpButton(); e.Handled = true; } if (e.KeyCode == Keys.Down) { DownButton(); e.Handled = true; } if (e.KeyCode == Keys.Enter) Commit(); };
            Box.KeyPress += (_, e) => OnTextBoxKeyPress(this, e);
            Box.Validating += (_, e) => { Commit(); OnValidating(e); };
            Box.Validated += (_, e) => OnValidated(e);
            Box.Enter += (_, e) => OnEnter(e);
            Box.Leave += (_, e) => OnLeave(e);
        }
        protected override Size DefaultSize => new(120, 20);
        public bool ReadOnly { get => Box.ReadOnly; set => Box.ReadOnly = value; }
        public bool InterceptArrowKeys { get; set; } = true;
        public HorizontalAlignment TextAlign { get => Box.TextAlign; set => Box.TextAlign = value; }
        public BorderStyle BorderStyle { get; set; }
        protected override Color OwnBackColor => SystemColors.Window;
        public override bool ContainsFocus => base.ContainsFocus;
        public abstract void UpButton();
        public abstract void DownButton();
        internal abstract void Commit();
        protected virtual void OnTextBoxKeyPress(object s, KeyPressEventArgs e) => OnKeyPress(e);
        public void Select(int start, int length) => Box.Select(start, length);
        protected override void OnLayout(LayoutEventArgs e) => Box?.LayoutBounds(new Rectangle(1, 1, Width - 18, Height - 2));
        private void Fire() { Commit(); if (repeat > 0) UpButton(); else DownButton(); }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            Box.Focus();
            repeat = e.Y < Height / 2 ? 1 : -1;
            Fire();
            timer = new Timer { Interval = 350 };
            timer.Tick += (_, _) => { timer.Interval = 50; Fire(); };
            timer.Start();
        }
        protected override void OnMouseUp(MouseEventArgs e) { timer?.Stop(); timer = null; base.OnMouseUp(e); }
        protected override void OnMouseWheel(MouseEventArgs e)
        {
            if (!Box.Focused) { base.OnMouseWheel(e); return; }
            if (e.Delta > 0) UpButton(); else DownButton();
            if (e is HandledMouseEventArgs h) h.Handled = true;
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            int x = Width - 17;
            g.FillRectangle(new SolidBrush(Color.FromArgb(240, 240, 240)), x, 1, 16, Height - 2);
            g.DrawRectangle(new Pen(Box.Focused ? Theme.BorderHot : Color.FromArgb(122, 122, 122)), 0, 0, Width - 1, Height - 1);
            g.SmoothingMode = Drawing.Drawing2D.SmoothingMode.AntiAlias;
            var b = new SolidBrush(Enabled ? Color.FromArgb(70, 70, 70) : Color.LightGray);
            float c = x + 8, q = Height / 4f;
            g.FillPolygon(b, [new PointF(c - 3, q + 1.5f), new PointF(c + 3, q + 1.5f), new PointF(c, q - 1.5f)]);
            g.FillPolygon(b, [new PointF(c - 3, (3 * q) - 1.5f), new PointF(c + 3, (3 * q) - 1.5f), new PointF(c, (3 * q) + 1.5f)]);
        }
    }

    public class NumericUpDown : UpDownBase, ISupportInitialize
    {
        private decimal value, minimum, maximum = 100;
        private int decimals;
        public NumericUpDown() => Display();
        public decimal Minimum { get => minimum; set { minimum = value; if (maximum < value) maximum = value; Value = Math.Clamp(this.value, minimum, maximum); } }
        public decimal Maximum { get => maximum; set { maximum = value; if (minimum > value) minimum = value; Value = Math.Clamp(this.value, minimum, maximum); } }
        public decimal Increment { get; set; } = 1;
        public int DecimalPlaces { get => decimals; set { decimals = value; Display(); } }
        public bool ThousandsSeparator { get; set; }
        public bool Hexadecimal { get; set; }
        private bool initializing;
        public decimal Value
        {
            get { if (Box.Focused && Box.Modified) Commit(); return value; }
            set
            {
                if (!initializing && (value < minimum || value > maximum)) throw new ArgumentOutOfRangeException(nameof(Value));
                bool changed = this.value != value;
                this.value = value;
                Display();
                if (changed) OnValueChanged(EventArgs.Empty);
            }
        }
        public override string Text { get => Box?.Text; set { if (Box != null) Box.Text = value; } }
        public event EventHandler ValueChanged;
        protected virtual void OnValueChanged(EventArgs e) => ValueChanged?.Invoke(this, e);
        private void Display() { Box.Text = value.ToString("F" + decimals, CultureInfo.CurrentCulture); Box.Modified = false; }
        internal override void Commit()
        {
            if (!Box.Modified) return;
            Box.Modified = false;
            if (decimal.TryParse(Box.Text, NumberStyles.Number, CultureInfo.CurrentCulture, out decimal v)) Value = Math.Clamp(v, minimum, maximum); else Display();
        }
        public override void UpButton() => Value = Math.Min(maximum, Value + Increment);
        public override void DownButton() => Value = Math.Max(minimum, Value - Increment);
        public void BeginInit() => initializing = true;
        public void EndInit() { initializing = false; value = Math.Clamp(value, minimum, maximum); Display(); }
    }
}
