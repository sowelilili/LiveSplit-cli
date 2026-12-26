using LiveSplit.Tui.Terminal;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace LiveSplit.Tui.Ui;

/// <summary>
/// Turns a page of Windows Forms controls into a terminal form. The pages stay in charge: they are still the ones that
/// load and store the values, decide what is enabled, and fill their lists. That's how every component has all of its settings.
/// </summary>
public static class ControlForm
{
    public static List<Field> Build(Control root)
    {
        // Pages rarely tell when a bound value was changed by something else.
        root.ReadBindings();
        var fields = new List<Field>();
        Walk(root, fields, 0, "");
        return fields;
    }

    private static bool IsVisible(Control c) => c.Visible;

    private static bool IsEnabled(Control c)
    {
        for (; c != null; c = c.Parent)
        {
            if (!c.Enabled)
            {
                return false;
            }
        }

        return true;
    }

    private static IEnumerable<List<Control>> Rows(Control parent)
    {
        List<Control> children = [.. parent.Controls.Where(IsVisible)];
        if (parent is TableLayoutPanel table)
        {
            return children
                .Where(x => table.GetRow(x) < 0 || table.GetRow(x) >= table.RowStyles.Count || table.RowStyles[table.GetRow(x)] is not { SizeType: SizeType.Absolute, Height: 0 })
                .GroupBy(x => table.GetRow(x)).OrderBy(x => x.Key < 0 ? int.MaxValue : x.Key)
                .Select(x => x.OrderBy(table.GetColumn).ToList());
        }

        if (parent is FlowLayoutPanel || children.All(x => x.Location == children[0].Location))
        {
            return children.Select(x => new List<Control> { x });
        }

        var rows = new List<List<Control>>();
        foreach (Control c in children.OrderBy(x => x.Top).ThenBy(x => x.Left))
        {
            if (rows.Count > 0 && c.Top - rows[^1][0].Top < 12)
            {
                rows[^1].Add(c);
            }
            else
            {
                rows.Add([c]);
            }
        }

        rows.ForEach(x => x.Sort((a, b) => a.Left.CompareTo(b.Left)));
        return rows;
    }

    private static string Clean(string text) => text.Replace("&&", "\0").Replace("&", "").Replace('\0', '&').Replace("\r", "").Replace('\n', ' ').Trim();

    private static void Walk(Control parent, List<Field> fields, int indent, string context)
    {
        var handledRadios = new HashSet<RadioButton>();
        foreach (List<Control> row in Rows(parent))
        {
            string label = "";
            bool labelUsed = false;
            void FlushLabel()
            {
                // Text that doesn't belong to any input.
                if (label.Length > 0 && !labelUsed)
                {
                    foreach (string line in TextWidth.Wrap(label, 68))
                    {
                        fields.Add(new Info { Label = line, Indent = indent });
                    }
                }

                label = "";
            }

            string Name(Control c)
            {
                // A color and its gradient, or two halves of a format, share one label.
                string text = label.Length > 0 ? label : context.Length > 0 ? context : c.Name;
                string suffix = !labelUsed ? "" : c is ComboBox && row.TakeWhile(x => x != c).OfType<Button>().Any() ? " Style" : " (2)";
                labelUsed = true;
                return text + suffix;
            }

            foreach (Control control in row)
            {
                bool enabled = IsEnabled(control);
                string help = control.AccessibleName;
                switch (control)
                {
                    case LinkLabel link:
                        fields.Add(new ActionField { Label = Clean(link.Text), Enabled = enabled, Indent = indent, Key = link, Run = _ => link.PerformClick() });
                        break;
                    case Label l when l.Text.Trim().Length > 0:
                        FlushLabel();
                        label = Clean(l.Text).TrimEnd(':');
                        labelUsed = false;
                        break;
                    case CheckBox check:
                        fields.Add(new Toggle { Label = check.Text.Trim().Length > 0 ? Clean(check.Text) : Name(check), Help = help, Enabled = enabled, Indent = indent, Key = check, Get = () => check.Checked, Set = v => { if (v != check.Checked) { check.PerformClick(); } } });
                        break;
                    case RadioButton radio:
                        if (handledRadios.Contains(radio))
                        {
                            break;
                        }

                        List<RadioButton> group = [.. parent.Controls.OfType<RadioButton>().Where(IsVisible).OrderBy(x => x.TabIndex)];
                        handledRadios.UnionWith(group);
                        fields.Add(new Choice { Label = Name(radio), Help = help, Enabled = enabled, Indent = indent, Key = radio, Options = () => [.. group.Select(x => Clean(x.Text))], Get = () => group.FindIndex(x => x.Checked), Set = i => group[i].PerformClick() });
                        break;
                    case ComboBox { DropDownStyle: ComboBoxStyle.DropDown } combo when combo.Items.Count == 0:
                        fields.Add(new TextField { Label = Name(combo), Help = help, Enabled = enabled, Indent = indent, Key = combo, Get = () => combo.Text, Set = combo.Type });
                        break;
                    case ComboBox combo:
                        fields.Add(new Choice { Label = Name(combo), Help = help, Enabled = enabled, Indent = indent, Key = combo, Options = () => [.. combo.Items.Select(x => combo.GetItemText(x).Trim())], Get = () => combo.SelectedIndex, Set = combo.Commit });
                        break;
                    case TextBoxBase text:
                        fields.Add(new TextField { Label = Name(text), Help = help, Enabled = enabled && !text.ReadOnly, Indent = indent, Key = text, IsSecret = text is TextBox { UseSystemPasswordChar: true }, Get = () => text.Text, Set = v => { text.PerformEnter(); text.Text = v; text.PerformLeave(); text.PerformKeyPress('\r'); } });
                        break;
                    case NumericUpDown number:
                        fields.Add(new Number { Label = Name(number), Help = help, Enabled = enabled, Indent = indent, Key = number, Min = (double)number.Minimum, Max = (double)number.Maximum, Step = (double)number.Increment, Decimals = number.DecimalPlaces, Get = () => (double)number.Value, Set = v => number.Value = (decimal)v });
                        break;
                    case TrackBar bar:
                        fields.Add(new Number { Label = Name(bar), Help = help, Enabled = enabled, Indent = indent, Key = bar, Slider = true, Min = bar.Minimum, Max = bar.Maximum, Step = Math.Max(1, bar.SmallChange), Get = () => bar.Value, Set = v => bar.Value = (int)v });
                        break;
                    case Button button when button.Text.Trim().Length == 0 && (button.DataBindings["BackColor"] != null || button.BackColor.A > 0):
                        // Buttons without a caption are always color swatches.
                        fields.Add(new ColorField { Label = Name(button), Help = help, Enabled = enabled, Indent = indent, Key = button, Get = () => button.BackColor, Open = button.PerformClick });
                        break;
                    case Button button when button.Text.Trim().Length > 0 || button.HasClickHandler:
                        string caption = button.Text.Trim().Length > 0 ? Clean(button.Text) : button.Name.Replace("btn", "").Replace("button", "");
                        string shown = label;
                        labelUsed = true;
                        fields.Add(new ActionField { Label = caption, Help = help, Enabled = enabled, Indent = indent, Key = button, Value = shown.Length > 0 ? () => shown : null, Run = _ => button.PerformClick() });
                        break;
                    case TreeView tree:
                        Nodes(tree, tree.Nodes, fields, indent);
                        break;
                    case GroupBox box:
                        FlushLabel();
                        fields.Add(new Section { Label = Clean(box.Text), Indent = indent });
                        Walk(box, fields, indent, Clean(box.Text));
                        break;
                    case TabPage tab:
                        fields.Add(new Section { Label = Clean(tab.Text), Indent = indent });
                        Walk(tab, fields, indent, Clean(tab.Text));
                        break;
                    case ProgressBar or PictureBox:
                        break;
                    default:
                        if (control.Controls.Count > 0)
                        {
                            FlushLabel();
                            Walk(control, fields, indent, context);
                        }

                        break;
                }
            }

            FlushLabel();
        }
    }

    private static void Nodes(TreeView tree, TreeNodeCollection nodes, List<Field> fields, int indent)
    {
        foreach (TreeNode node in nodes)
        {
            if (tree.CheckBoxes)
            {
                fields.Add(new Toggle
                {
                    Label = Clean(node.Text),
                    Help = node.ToolTipText,
                    Indent = indent,
                    Key = node,
                    Get = () => node.Checked,
                    Set = v =>
                    {
                        tree.Action = TreeViewAction.ByMouse;
                        node.Checked = v;
                        tree.Action = TreeViewAction.Unknown;
                    }
                });
            }
            else
            {
                fields.Add(new Info { Label = Clean(node.Text), Indent = indent });
            }

            Nodes(tree, node.Nodes, fields, indent + 1);
        }
    }
}
