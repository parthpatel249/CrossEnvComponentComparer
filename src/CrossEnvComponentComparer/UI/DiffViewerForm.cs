using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Text;
using System.Windows.Forms;
using CrossEnvComponentComparer.Core.Compare;
using CrossEnvComponentComparer.Core.Diff;
using CrossEnvComponentComparer.Core.Model;

namespace CrossEnvComponentComparer.UI
{
    /// <summary>Side-by-side view of any two versions, plus their semantic differences.</summary>
    internal sealed class DiffViewerForm : Form
    {
        private const int Context = 3;

        private readonly ComparisonResult result;
        private readonly ComboBox leftBox;
        private readonly ComboBox rightBox;
        private readonly CheckBox changesOnly;
        private readonly TextBox findBox;
        private readonly DataGridView grid;
        private readonly ListView semantic;
        private readonly Label stats;
        private List<DiffRow> allRows = new List<DiffRow>();
        private List<DiffRow> shown = new List<DiffRow>();

        public DiffViewerForm(ComparisonResult result, VersionGroup left, VersionGroup right)
        {
            this.result = result;
            Text = "Side-by-side: " + Core.Export.ReportText.Component(result);
            StartPosition = FormStartPosition.CenterParent;
            Size = new Size(1280, 800);
            MinimizeBox = false;
            ShowIcon = false;
            KeyPreview = true;
            AutoScaleMode = AutoScaleMode.Font;

            leftBox = VersionCombo(left);
            rightBox = VersionCombo(right);
            changesOnly = new CheckBox { Text = "Changes only (with context)", AutoSize = true, Checked = true, Margin = new Padding(12, 6, 0, 0) };
            changesOnly.CheckedChanged += (s, e) => Filter();
            findBox = new TextBox { Width = 180, Margin = new Padding(12, 3, 0, 0) };
            Theme.SetCue(findBox, "Find text (Enter)");
            findBox.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Enter)
                {
                    Find();
                    e.SuppressKeyPress = true;
                }
            };

            var prev = new Button { Text = "◀ Previous change", AutoSize = true };
            prev.Click += (s, e) => JumpToChange(-1);
            var next = new Button { Text = "Next change ▶", AutoSize = true };
            next.Click += (s, e) => JumpToChange(1);
            var copy = new Button { Text = "Copy as text", AutoSize = true };
            copy.Click += (s, e) => CopyAsText();

            var top = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(6), WrapContents = true };
            top.Controls.Add(new Label { Text = "Left:", AutoSize = true, Margin = new Padding(0, 6, 4, 0) });
            top.Controls.Add(leftBox);
            top.Controls.Add(new Label { Text = "Right:", AutoSize = true, Margin = new Padding(12, 6, 4, 0) });
            top.Controls.Add(rightBox);
            top.Controls.Add(changesOnly);
            top.Controls.Add(findBox);
            top.Controls.Add(prev);
            top.Controls.Add(next);
            top.Controls.Add(copy);

            stats = new Label { Dock = DockStyle.Bottom, Height = 24, Padding = new Padding(6, 4, 0, 0), ForeColor = Theme.MutedFore };

            grid = new DataGridView
            {
                Dock = DockStyle.Fill,
                VirtualMode = true,
                ReadOnly = true,
                AllowUserToAddRows = false,
                AllowUserToDeleteRows = false,
                AllowUserToResizeRows = false,
                RowHeadersVisible = false,
                SelectionMode = DataGridViewSelectionMode.FullRowSelect,
                BackgroundColor = SystemColors.Window,
                BorderStyle = BorderStyle.None,
                CellBorderStyle = DataGridViewCellBorderStyle.None,
                Font = Theme.Mono,
                AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.None,
            };
            grid.RowTemplate.Height = TextRenderer.MeasureText("Xg", Theme.Mono).Height + 2;
            grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "", Width = 26 });
            grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "#", Width = 52, DefaultCellStyle = { Alignment = DataGridViewContentAlignment.MiddleRight, ForeColor = Theme.MutedFore } });
            grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Left", AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill, FillWeight = 50 });
            grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "#", Width = 52, DefaultCellStyle = { Alignment = DataGridViewContentAlignment.MiddleRight, ForeColor = Theme.MutedFore } });
            grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Right", AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill, FillWeight = 50 });
            foreach (DataGridViewColumn column in grid.Columns)
            {
                column.SortMode = DataGridViewColumnSortMode.NotSortable;
            }

            grid.CellValueNeeded += OnCellValueNeeded;
            grid.RowPrePaint += OnRowPrePaint;
            Theme.EnableDoubleBuffer(grid);

            semantic = Theme.DetailsList(("Change", 90), ("Kind", 130), ("Item", 360), ("Left", 300), ("Right", 300));

            var tabs = new TabControl { Dock = DockStyle.Fill };
            var linesTab = new TabPage("Side by side");
            linesTab.Controls.Add(grid);
            var semanticTab = new TabPage("Differences");
            semanticTab.Controls.Add(semantic);
            tabs.TabPages.Add(linesTab);
            tabs.TabPages.Add(semanticTab);

            Controls.Add(tabs);
            Controls.Add(stats);
            Controls.Add(top);

            leftBox.SelectedIndexChanged += (s, e) => Recompute();
            rightBox.SelectedIndexChanged += (s, e) => Recompute();
            Recompute();
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            switch (keyData)
            {
                case Keys.Escape:
                    Close();
                    return true;
                case Keys.F8:
                    JumpToChange(1);
                    return true;
                case Keys.Shift | Keys.F8:
                    JumpToChange(-1);
                    return true;
                case Keys.Control | Keys.F:
                    findBox.Focus();
                    return true;
            }

            return base.ProcessCmdKey(ref msg, keyData);
        }

        private ComboBox VersionCombo(VersionGroup selected)
        {
            var box = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 250, DropDownWidth = 520 };
            foreach (var g in result.Groups)
            {
                box.Items.Add(new GroupChoice(g));
            }

            box.SelectedItem = box.Items.Cast<GroupChoice>().FirstOrDefault(c => c.Group == selected) ?? (box.Items.Count > 0 ? box.Items[0] : null);
            return box;
        }

        private void Recompute()
        {
            var left = (leftBox.SelectedItem as GroupChoice)?.Group;
            var right = (rightBox.SelectedItem as GroupChoice)?.Group;
            if (left == null || right == null)
            {
                return;
            }

            var l = left.Representative;
            var r = right.Representative;
            var diff = LineDiff.Compare(l.DisplayText, r.DisplayText, l.LineKey ?? r.LineKey);
            allRows = diff.Rows.ToList();
            grid.Columns[2].HeaderText = $"Version {left.Label} · {string.Join(", ", left.Members.Select(m => m.Environment.Name))}";
            grid.Columns[4].HeaderText = $"Version {right.Label} · {string.Join(", ", right.Members.Select(m => m.Environment.Name))}";
            stats.Text = left == right
                ? "Same version selected on both sides."
                : $"{diff.Added} line(s) added, {diff.Removed} removed, {diff.Modified} modified.   Keys: F8 next change, Shift+F8 previous, Ctrl+F find, Esc close.";

            semantic.BeginUpdate();
            semantic.Items.Clear();
            foreach (var d in SemanticDiff.Compare(l.Items, r.Items))
            {
                var change = d.Change == ChangeKind.Added ? "+ Added" : d.Change == ChangeKind.Removed ? "− Removed" : "~ Changed";
                semantic.Items.Add(new ListViewItem(new[] { change, d.Kind, d.Name, d.Opaque ? "" : d.Before ?? "", d.Opaque ? "(content changed)" : d.After ?? "" })
                {
                    BackColor = d.Change == ChangeKind.Added ? Theme.AddedBack : d.Change == ChangeKind.Removed ? Theme.RemovedBack : Theme.ModifiedBack,
                });
            }

            semantic.EndUpdate();
            Filter();
        }

        private void Filter()
        {
            if (!changesOnly.Checked || allRows.All(r => r.Kind == DiffRowKind.Same))
            {
                shown = allRows;
            }
            else
            {
                var keep = new bool[allRows.Count];
                for (var i = 0; i < allRows.Count; i++)
                {
                    if (allRows[i].Kind == DiffRowKind.Same)
                    {
                        continue;
                    }

                    for (var j = Math.Max(0, i - Context); j <= Math.Min(allRows.Count - 1, i + Context); j++)
                    {
                        keep[j] = true;
                    }
                }

                shown = new List<DiffRow>();
                var gap = false;
                for (var i = 0; i < allRows.Count; i++)
                {
                    if (!keep[i])
                    {
                        gap = true;
                        continue;
                    }

                    if (gap && shown.Count > 0)
                    {
                        shown.Add(null);
                    }

                    gap = false;
                    shown.Add(allRows[i]);
                }
            }

            grid.RowCount = 0;
            grid.RowCount = shown.Count;
            grid.Invalidate();
        }

        private void OnCellValueNeeded(object sender, DataGridViewCellValueEventArgs e)
        {
            if (e.RowIndex >= shown.Count)
            {
                return;
            }

            var row = shown[e.RowIndex];
            if (row == null)
            {
                e.Value = e.ColumnIndex == 2 ? "⋯" : string.Empty;
                return;
            }

            switch (e.ColumnIndex)
            {
                case 0:
                    e.Value = row.Kind == DiffRowKind.Added ? "+" : row.Kind == DiffRowKind.Removed ? "−" : row.Kind == DiffRowKind.Modified ? "~" : string.Empty;
                    break;
                case 1:
                    e.Value = row.LeftLine?.ToString();
                    break;
                case 2:
                    e.Value = row.LeftText;
                    break;
                case 3:
                    e.Value = row.RightLine?.ToString();
                    break;
                case 4:
                    e.Value = row.RightText;
                    break;
            }
        }

        private void OnRowPrePaint(object sender, DataGridViewRowPrePaintEventArgs e)
        {
            if (e.RowIndex >= shown.Count)
            {
                return;
            }

            var row = shown[e.RowIndex];
            var style = grid.Rows[e.RowIndex].DefaultCellStyle;
            style.BackColor = row == null ? Theme.MutedBack
                : row.Kind == DiffRowKind.Added ? Theme.AddedBack
                : row.Kind == DiffRowKind.Removed ? Theme.RemovedBack
                : row.Kind == DiffRowKind.Modified ? Theme.ModifiedBack
                : SystemColors.Window;
            style.SelectionBackColor = Color.FromArgb(204, 228, 247);
            style.SelectionForeColor = SystemColors.WindowText;
        }

        private void JumpToChange(int direction)
        {
            if (shown.Count == 0)
            {
                return;
            }

            var start = grid.CurrentCell?.RowIndex ?? -1;
            for (var i = start + direction; i >= 0 && i < shown.Count; i += direction)
            {
                var row = shown[i];
                var previous = i - direction >= 0 && i - direction < shown.Count ? shown[i - direction] : null;
                var isStart = row != null && row.Kind != DiffRowKind.Same && (previous == null || previous.Kind == DiffRowKind.Same);
                if (isStart)
                {
                    Select(i);
                    return;
                }
            }
        }

        private void Find()
        {
            var text = findBox.Text;
            if (string.IsNullOrEmpty(text) || shown.Count == 0)
            {
                return;
            }

            var start = grid.CurrentCell?.RowIndex ?? -1;
            for (var n = 1; n <= shown.Count; n++)
            {
                var i = (start + n) % shown.Count;
                var row = shown[i];
                if (row != null && ((row.LeftText ?? string.Empty).IndexOf(text, StringComparison.CurrentCultureIgnoreCase) >= 0
                                    || (row.RightText ?? string.Empty).IndexOf(text, StringComparison.CurrentCultureIgnoreCase) >= 0))
                {
                    Select(i);
                    return;
                }
            }

            stats.Text = $"'{text}' not found in the rows shown.";
        }

        private void Select(int index)
        {
            grid.ClearSelection();
            grid.CurrentCell = grid.Rows[index].Cells[2];
            grid.Rows[index].Selected = true;
            grid.FirstDisplayedScrollingRowIndex = Math.Max(0, index - 5);
        }

        private void CopyAsText()
        {
            var sb = new StringBuilder();
            sb.AppendLine($"--- {grid.Columns[2].HeaderText}");
            sb.AppendLine($"+++ {grid.Columns[4].HeaderText}");
            foreach (var row in shown)
            {
                if (row == null)
                {
                    sb.AppendLine("@@ … @@");
                    continue;
                }

                switch (row.Kind)
                {
                    case DiffRowKind.Same:
                        sb.AppendLine("  " + row.LeftText);
                        break;
                    case DiffRowKind.Removed:
                        sb.AppendLine("- " + row.LeftText);
                        break;
                    case DiffRowKind.Added:
                        sb.AppendLine("+ " + row.RightText);
                        break;
                    default:
                        sb.AppendLine("- " + row.LeftText);
                        sb.AppendLine("+ " + row.RightText);
                        break;
                }
            }

            Clipboard.SetText(sb.ToString());
            stats.Text = "Copied as unified text.";
        }

        private sealed class GroupChoice
        {
            public GroupChoice(VersionGroup group)
            {
                Group = group;
            }

            public VersionGroup Group { get; }

            public override string ToString()
            {
                return $"{Group.Title} · {Group.VersionId} · {string.Join(", ", Group.Members.Select(m => m.Environment.Name))}";
            }
        }
    }
}
