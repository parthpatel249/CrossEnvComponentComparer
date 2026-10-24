using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using CrossEnvComponentComparer.Core.Batch;
using CrossEnvComponentComparer.Core.Export;
using CrossEnvComponentComparer.Core.Model;

namespace CrossEnvComponentComparer.UI
{
    /// <summary>
    /// Right side in batch mode: what was detected ("Components to compare"), one result row per component
    /// ("Results") and a component × environment matrix ("Environment matrix").
    /// </summary>
    internal sealed class BatchView : UserControl
    {
        private const int DetectionTab = 0;
        private const int ResultsTab = 1;

        private readonly AssessmentBanner banner = new AssessmentBanner();
        private readonly TabControl tabs = new TabControl { Dock = DockStyle.Fill };
        private readonly ListView detectionList;
        private readonly ListView summaryList;
        private readonly DataGridView matrix;
        private readonly Dictionary<int, ListViewItem> summaryRows = new Dictionary<int, ListViewItem>();
        private readonly Dictionary<int, int> finishedEnvironments = new Dictionary<int, int>();
        private IReadOnlyList<EnvironmentRef> environments = new List<EnvironmentRef>();
        private bool filling;

        public BatchView()
        {
            Dock = DockStyle.Fill;

            // Components to compare
            detectionList = Theme.DetailsList(("Component", 300), ("Type", 230), ("Table", 110), ("Found in", 150), ("Notes", 520));
            detectionList.CheckBoxes = true;
            detectionList.ShowGroups = true;
            detectionList.ItemCheck += (s, e) =>
            {
                if (!filling && detectionList.Items[e.Index].Tag is TokenDetection)
                {
                    e.NewValue = CheckState.Unchecked;
                }
            };
            var detectionHint = new Label
            {
                Dock = DockStyle.Top,
                Height = 38,
                Padding = new Padding(4, 4, 4, 0),
                ForeColor = Theme.MutedFore,
                Text = "Each entry you typed and the component(s) it matched. Ticked rows are compared. When a name matches several components " +
                       "(for example a form and a view), the most likely one is ticked; tick others to compare them too. Then click Compare.",
            };
            var detectionTab = new TabPage("Components to compare");
            detectionTab.Controls.Add(detectionList);
            detectionTab.Controls.Add(detectionHint);

            // Results
            summaryList = Theme.DetailsList(("#", 34), ("Component", 230), ("Type", 190), ("Assessment", 130), ("Versions", 62), ("Different in", 190),
                ("Missing in", 150), ("Not verified", 120), ("Differences", 420));
            summaryList.DoubleClick += (s, e) => OpenSelected();
            var open = new Button { Text = "Open details…", AutoSize = true };
            open.Click += (s, e) => OpenSelected();
            var copy = new Button { Text = "Copy table", AutoSize = true };
            copy.Click += (s, e) => Theme.CopyListToClipboard(summaryList);
            var resultButtons = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true };
            resultButtons.Controls.Add(open);
            resultButtons.Controls.Add(copy);
            resultButtons.Controls.Add(new Label { Text = "Double-click a component to see its version groups, differences, side-by-side and deployment impact.", AutoSize = true, ForeColor = Theme.MutedFore, Margin = new Padding(8, 8, 0, 0) });
            var resultsTab = new TabPage("Results");
            resultsTab.Controls.Add(summaryList);
            resultsTab.Controls.Add(resultButtons);

            // Matrix
            matrix = new DataGridView
            {
                Dock = DockStyle.Fill,
                ReadOnly = true,
                AllowUserToAddRows = false,
                AllowUserToDeleteRows = false,
                AllowUserToResizeRows = false,
                RowHeadersVisible = false,
                SelectionMode = DataGridViewSelectionMode.CellSelect,
                BackgroundColor = SystemColors.Window,
                BorderStyle = BorderStyle.None,
                ShowCellToolTips = true,
                ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.AutoSize,
            };
            matrix.ColumnHeadersDefaultCellStyle.WrapMode = DataGridViewTriState.True;
            matrix.CellDoubleClick += (s, e) =>
            {
                if (e.RowIndex >= 0 && matrix.Rows[e.RowIndex].Tag is BatchItemResult r)
                {
                    Open(r);
                }
            };
            Theme.EnableDoubleBuffer(matrix);
            var legend = new Label
            {
                Dock = DockStyle.Bottom,
                Height = 24,
                Padding = new Padding(4, 4, 0, 0),
                ForeColor = Theme.MutedFore,
                Text = "Same letter = same version.   Green ✓ = baseline (majority)   Amber = different version   Grey — = not found   Red ✖ = could not be read.   Double-click a row for details.",
            };
            var matrixTab = new TabPage("Environment matrix");
            matrixTab.Controls.Add(matrix);
            matrixTab.Controls.Add(legend);

            tabs.TabPages.Add(detectionTab);
            tabs.TabPages.Add(resultsTab);
            tabs.TabPages.Add(matrixTab);
            Controls.Add(tabs);
            Controls.Add(banner);
            banner.ShowBatchIdle();
        }

        public IReadOnlyList<TokenDetection> Detections { get; private set; }

        public BatchResult Result { get; private set; }

        public void ShowIdle()
        {
            if (Result == null && Detections == null)
            {
                banner.ShowBatchIdle();
            }
        }

        public void ShowDetecting()
        {
            banner.ShowMessage("⟳", "Detecting component types…", "Each name is looked up in the ticked environments (first environment first).");
        }

        public void ShowDetection(IReadOnlyList<TokenDetection> detections)
        {
            Detections = detections;
            filling = true;
            detectionList.BeginUpdate();
            detectionList.Items.Clear();
            detectionList.Groups.Clear();
            foreach (var d in detections)
            {
                var status = d.Status == DetectionStatus.Unique ? "1 match"
                    : d.Status == DetectionStatus.Ambiguous ? $"{d.Candidates.Count} matches"
                    : d.Status == DetectionStatus.Explicit ? "type given"
                    : "not found";
                var group = new ListViewGroup($"{d.Token.Number}. {d.Token.Raw}   ({status})");
                detectionList.Groups.Add(group);
                if (d.Candidates.Count == 0)
                {
                    detectionList.Items.Add(new ListViewItem(new[] { d.Token.Name, "—", d.Token.Table ?? "", "", d.Message }, group)
                    {
                        Tag = d,
                        ForeColor = Theme.BadFore,
                    });
                    continue;
                }

                foreach (var c in d.Candidates)
                {
                    detectionList.Items.Add(new ListViewItem(new[] { c.Label, c.Description, c.Query.Table ?? "", c.FoundIn, c.NoteFor(d) }, group)
                    {
                        Tag = c,
                        Checked = c.Include,
                    });
                }
            }

            detectionList.EndUpdate();
            filling = false;
            tabs.SelectedIndex = DetectionTab;

            var found = detections.Count(d => d.Candidates.Count > 0);
            var ambiguous = detections.Count(d => d.Status == DetectionStatus.Ambiguous);
            var missing = detections.Count(d => d.Status == DetectionStatus.NotFound);
            banner.ShowMessage(missing > 0 ? "⚠" : "✔", $"{found} of {detections.Count} entries recognised",
                (ambiguous > 0 ? $"{ambiguous} matched more than one component: check the ticks. " : string.Empty) +
                (missing > 0 ? $"{missing} not found: check the name or add a type prefix. " : string.Empty) +
                "Click Compare to compare the ticked components.", missing > 0);
        }

        /// <summary>Ticked rows as batch items (updates each candidate's Include flag).</summary>
        public List<BatchItem> SelectedItems()
        {
            if (Detections == null)
            {
                return new List<BatchItem>();
            }

            foreach (ListViewItem row in detectionList.Items)
            {
                if (row.Tag is DetectedCandidate c)
                {
                    c.Include = row.Checked;
                }
            }

            return BatchItem.FromDetection(Detections);
        }

        public void ShowRunning(IReadOnlyList<BatchItem> items, IReadOnlyList<EnvironmentRef> environmentRefs)
        {
            Result = null;
            environments = environmentRefs;
            banner.ShowMessage("⟳", $"Comparing {items.Count} component(s) across {environmentRefs.Count} environment(s)…",
                "Components are compared one after the other; environments in parallel. You can keep working, or click Cancel to stop.");

            summaryRows.Clear();
            finishedEnvironments.Clear();
            summaryList.BeginUpdate();
            summaryList.Items.Clear();
            foreach (var item in items)
            {
                var row = new ListViewItem(new[] { item.Number.ToString(), item.Label, item.Description, "Waiting…", "", "", "", "", "" }) { ForeColor = Theme.MutedFore };
                summaryRows[item.Number] = row;
                summaryList.Items.Add(row);
            }

            summaryList.EndUpdate();

            matrix.SuspendLayout();
            matrix.Rows.Clear();
            matrix.Columns.Clear();
            matrix.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Component", Width = 240, Frozen = true });
            matrix.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Type", Width = 170 });
            foreach (var env in environmentRefs)
            {
                matrix.Columns.Add(new DataGridViewTextBoxColumn
                {
                    HeaderText = env.Name,
                    Width = 105,
                    ToolTipText = env.Url,
                    DefaultCellStyle = { Alignment = DataGridViewContentAlignment.MiddleCenter, Font = new Font(Font, FontStyle.Bold) },
                });
            }

            foreach (DataGridViewColumn column in matrix.Columns)
            {
                column.SortMode = DataGridViewColumnSortMode.NotSortable;
            }

            foreach (var item in items)
            {
                var index = matrix.Rows.Add(new object[] { item.Label, item.Description }.Concat(environmentRefs.Select(e => (object)"…")).ToArray());
                matrix.Rows[index].Tag = item.Number;
            }

            matrix.ResumeLayout();
            tabs.SelectedIndex = ResultsTab;
        }

        public void ShowProgress(BatchProgress p)
        {
            if (!summaryRows.TryGetValue(p.Item.Number, out var row))
            {
                return;
            }

            if (p.Finished != null)
            {
                Fill(row, p.Finished);
                FillMatrixRow(p.Finished);
                return;
            }

            if (p.Environment == null)
            {
                row.SubItems[3].Text = "Comparing…";
                row.ForeColor = SystemColors.WindowText;
                summaryList.EnsureVisible(row.Index);
                return;
            }

            if (p.Environment.Result != null)
            {
                finishedEnvironments.TryGetValue(p.Item.Number, out var done);
                finishedEnvironments[p.Item.Number] = ++done;
                row.SubItems[3].Text = $"Comparing… {done}/{environments.Count}";
            }
        }

        public void ShowResult(BatchResult result)
        {
            Result = result;
            environments = result.Environments;
            banner.ShowBatch(result);
            if (summaryRows.Count == 0)
            {
                ShowRunning(result.Items.Select(i => i.Item).ToList(), result.Environments);
            }

            foreach (var item in result.Items)
            {
                if (summaryRows.TryGetValue(item.Item.Number, out var row))
                {
                    Fill(row, item);
                }

                FillMatrixRow(item);
            }

            matrix.ClearSelection();
            foreach (var missing in result.NotDetected)
            {
                summaryList.Items.Add(new ListViewItem(new[] { "", missing.Token.Raw, "—", "Not recognised", "", "", "", "", missing.Message })
                {
                    ForeColor = Theme.BadFore,
                    BackColor = Theme.MutedBack,
                });
            }

            tabs.SelectedIndex = ResultsTab;
        }

        private static void Fill(ListViewItem row, BatchItemResult r)
        {
            var a = r.Result?.Assessment;
            row.Tag = r;
            row.SubItems[3].Text = r.StatusText;
            row.SubItems[4].Text = a == null ? string.Empty : a.VersionCount.ToString();
            row.SubItems[5].Text = string.Join(", ", r.DifferentIn);
            row.SubItems[6].Text = string.Join(", ", r.MissingIn);
            row.SubItems[7].Text = string.Join(", ", r.NotVerifiedIn);
            row.SubItems[8].Text = BatchMatrix.Differences(r);
            row.ToolTipText = r.Result?.Assessment.Headline ?? r.Error;
            row.ForeColor = SystemColors.WindowText;
            switch (r.Status)
            {
                case BatchItemStatus.Aligned:
                    row.BackColor = Theme.OkBack;
                    break;
                case BatchItemStatus.Diverged:
                    row.BackColor = a.Level == DivergenceLevel.High ? Theme.BadBack : Theme.WarnBack;
                    break;
                case BatchItemStatus.Failed:
                    row.BackColor = Theme.BadBack;
                    break;
                default:
                    row.BackColor = Theme.MutedBack;
                    break;
            }
        }

        private void FillMatrixRow(BatchItemResult item)
        {
            var row = matrix.Rows.Cast<DataGridViewRow>().FirstOrDefault(r => (r.Tag as int?) == item.Item.Number || (r.Tag as BatchItemResult)?.Item.Number == item.Item.Number);
            if (row == null)
            {
                return;
            }

            row.Tag = item;
            for (var i = 0; i < environments.Count; i++)
            {
                var cell = row.Cells[i + 2];
                var value = BatchMatrix.Cell(item, environments[i]);
                cell.Value = value.Short;
                cell.ToolTipText = value.Tooltip;
                cell.Style.BackColor = value.Kind == MatrixCellKind.Baseline ? Theme.OkBack
                    : value.Kind == MatrixCellKind.Other ? Theme.WarnBack
                    : value.Kind == MatrixCellKind.Missing ? Theme.MutedBack
                    : Theme.BadBack;
                cell.Style.ForeColor = value.Kind == MatrixCellKind.Error ? Theme.BadFore : value.Kind == MatrixCellKind.Missing ? Theme.MutedFore : SystemColors.WindowText;
            }
        }

        private void OpenSelected()
        {
            if (summaryList.SelectedItems.Count == 1 && summaryList.SelectedItems[0].Tag is BatchItemResult r)
            {
                Open(r);
            }
        }

        private void Open(BatchItemResult r)
        {
            if (r.Result == null)
            {
                MessageBox.Show(FindForm(), $"{r.Item.Label}: {r.StatusText}\n\n{r.Error}", "Component", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            using (var form = new ComponentDetailsForm(r.Result, $"{r.Item.Number}. {r.Item.Label} — {r.Item.Description}"))
            {
                form.ShowDialog(FindForm());
            }
        }
    }

    internal static class DetectedCandidateText
    {
        /// <summary>Notes column text for a candidate row.</summary>
        public static string NoteFor(this DetectedCandidate c, TokenDetection d)
        {
            if (c.DuplicateOf.HasValue)
            {
                return $"Same component as entry {c.DuplicateOf}: compared once";
            }

            if (d.Status == DetectionStatus.Explicit)
            {
                return d.Message;
            }

            return d.Status == DetectionStatus.Ambiguous ? (c.Include ? "Most likely match (ticked)" : "Also matches this name") : string.Empty;
        }
    }
}
