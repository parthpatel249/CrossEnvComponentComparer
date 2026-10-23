using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using CrossEnvComponentComparer.Core.Compare;
using CrossEnvComponentComparer.Core.Export;
using CrossEnvComponentComparer.Core.Model;

namespace CrossEnvComponentComparer.UI
{
    /// <summary>Right side: assessment banner and the Versions / Environments / Deployment impact tabs.</summary>
    internal sealed class ResultsView : UserControl
    {
        private readonly AssessmentBanner banner = new AssessmentBanner();
        private readonly TabControl tabs = new TabControl { Dock = DockStyle.Fill };
        private readonly ListView versionList;
        private readonly ListView differenceList;
        private readonly Label differenceTitle;
        private readonly ListView environmentList;
        private readonly ComboBox impactSource;
        private readonly ListView impactList;
        private readonly ListView impactChanges;
        private readonly Button sideBySideButton;
        private readonly Dictionary<Guid, ListViewItem> environmentRows = new Dictionary<Guid, ListViewItem>();

        public ResultsView()
        {
            Dock = DockStyle.Fill;

            // Versions tab
            versionList = Theme.DetailsList(("Version", 185), ("Id", 72), ("Environments", 230), ("#", 32), ("Differences from baseline", 260), ("Summary", 330));
            versionList.SelectedIndexChanged += (s, e) => ShowGroupDifferences();
            versionList.DoubleClick += (s, e) => OpenSideBySide();
            differenceList = Theme.DetailsList(("Change", 80), ("Kind", 120), ("Item", 300), ("Baseline", 260), ("This version", 260));
            differenceTitle = new Label { Dock = DockStyle.Top, Height = 22, Padding = new Padding(2, 4, 0, 0), Font = new Font(SystemFonts.MessageBoxFont, FontStyle.Bold) };
            sideBySideButton = new Button { Text = "Side-by-side…", AutoSize = true, Enabled = false };
            sideBySideButton.Click += (s, e) => OpenSideBySide();
            var copyDiffs = new Button { Text = "Copy", AutoSize = true };
            copyDiffs.Click += (s, e) => Theme.CopyListToClipboard(differenceList);
            var versionButtons = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true };
            versionButtons.Controls.Add(sideBySideButton);
            versionButtons.Controls.Add(copyDiffs);
            var lower = new Panel { Dock = DockStyle.Fill };
            lower.Controls.Add(differenceList);
            lower.Controls.Add(differenceTitle);
            lower.Controls.Add(versionButtons);
            var versionSplit = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Horizontal, SplitterDistance = 140 };
            versionSplit.Panel1.Controls.Add(versionList);
            versionSplit.Panel2.Controls.Add(lower);
            var versionsTab = new TabPage("Version groups");
            versionsTab.Controls.Add(versionSplit);

            // Environments tab
            environmentList = Theme.DetailsList(("", 24), ("Environment", 160), ("Groups", 90), ("State", 100), ("Version", 150), ("Last modified", 115),
                ("Modified by", 140), ("Managed", 80), ("Notes and guidance", 600), ("Seconds", 60));
            environmentList.DoubleClick += (s, e) => OpenEnvironment();
            var envMenu = new ContextMenuStrip();
            envMenu.Items.Add("Compare this environment's version with the baseline…", null, (s, e) => OpenEnvironment());
            envMenu.Items.Add("Sign in / connect to this environment…", null, (s, e) =>
            {
                if (environmentList.SelectedItems.Count == 1 && environmentList.SelectedItems[0].Tag is EnvironmentResult r)
                {
                    ConnectRequested?.Invoke(this, r.Environment);
                }
            });
            envMenu.Items.Add("Copy table", null, (s, e) => Theme.CopyListToClipboard(environmentList));
            environmentList.ContextMenuStrip = envMenu;
            var environmentsTab = new TabPage("Environments");
            environmentsTab.Controls.Add(environmentList);

            // Impact tab
            impactSource = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 260 };
            impactSource.SelectedIndexChanged += (s, e) => ShowImpact();
            var impactTop = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(2, 6, 2, 2) };
            impactTop.Controls.Add(new Label { Text = "If I deploy the version from:", AutoSize = true, Margin = new Padding(0, 6, 6, 0) });
            impactTop.Controls.Add(impactSource);
            impactList = Theme.DetailsList(("Target environment", 190), ("Outcome", 130), ("Summary", 640));
            impactList.SelectedIndexChanged += (s, e) => ShowImpactChanges();
            impactChanges = Theme.DetailsList(("Change", 80), ("Kind", 120), ("Item", 300), ("Target now", 260), ("After deployment", 260));
            var impactSplit = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Horizontal, SplitterDistance = 160 };
            impactSplit.Panel1.Controls.Add(impactList);
            impactSplit.Panel2.Controls.Add(impactChanges);
            var impactTab = new TabPage("Deployment impact");
            impactTab.Controls.Add(impactSplit);
            impactTab.Controls.Add(impactTop);

            tabs.TabPages.Add(versionsTab);
            tabs.TabPages.Add(environmentsTab);
            tabs.TabPages.Add(impactTab);
            Controls.Add(tabs);
            Controls.Add(banner);
        }

        public event EventHandler<EnvironmentRef> ConnectRequested;

        public ComparisonResult Result { get; private set; }

        /// <summary>Environment chosen as deployment source in the Impact tab (used by exports).</summary>
        public Guid? ImpactSourceId => (impactSource.SelectedItem as EnvironmentChoice)?.Result.Environment.Id;

        public void ShowIdle()
        {
            Result = null;
            banner.ShowIdle();
        }

        public void ShowRunning(IReadOnlyList<EnvironmentRef> environments)
        {
            Result = null;
            banner.ShowRunning(environments.Count);
            versionList.Items.Clear();
            differenceList.Items.Clear();
            differenceTitle.Text = string.Empty;
            impactList.Items.Clear();
            impactChanges.Items.Clear();
            impactSource.Items.Clear();
            sideBySideButton.Enabled = false;

            environmentList.BeginUpdate();
            environmentList.Items.Clear();
            environmentRows.Clear();
            foreach (var env in environments)
            {
                var item = new ListViewItem(new[] { "…", env.Name, string.Join(", ", env.Groups), "Waiting…", "", "", "", "", env.Url, "" });
                environmentRows[env.Id] = item;
                environmentList.Items.Add(item);
            }

            environmentList.EndUpdate();
            tabs.SelectedIndex = 1;
        }

        public void ShowProgress(EnvironmentProgress progress)
        {
            if (environmentRows.TryGetValue(progress.Environment.Id, out var item))
            {
                item.SubItems[3].Text = progress.Stage;
                if (progress.Result != null)
                {
                    item.SubItems[0].Text = Theme.StateGlyph(progress.Result.State);
                    item.ForeColor = Theme.StateFore(progress.Result.State);
                }
            }
        }

        public void Show(ComparisonResult result)
        {
            Result = result;
            banner.Show(result.Assessment);

            versionList.BeginUpdate();
            versionList.Items.Clear();
            foreach (var g in result.Groups)
            {
                var item = new ListViewItem(new[]
                {
                    g.Title, g.VersionId, string.Join(", ", g.Members.Select(m => m.Environment.Name)), g.Members.Count.ToString(),
                    g.IsBaseline ? "(baseline)" : SemanticDiff.Brief(g.DifferencesFromBaseline), g.Summary,
                })
                { Tag = g };
                if (g.IsBaseline)
                {
                    item.Font = new Font(versionList.Font, FontStyle.Bold);
                }

                versionList.Items.Add(item);
            }

            foreach (var r in result.Results.Where(r => r.State != ResultState.Found))
            {
                versionList.Items.Add(new ListViewItem(new[] { "— " + EnvironmentResult.Describe(r.State), "", r.Environment.Name, "", r.Message ?? "", r.Guidance ?? "" })
                {
                    ForeColor = Theme.StateFore(r.State),
                    Tag = r,
                });
            }

            versionList.EndUpdate();

            environmentList.BeginUpdate();
            environmentList.Items.Clear();
            environmentRows.Clear();
            foreach (var r in result.Results)
            {
                var group = result.GroupOf(r);
                var item = new ListViewItem(new[]
                {
                    Theme.StateGlyph(r.State), r.Environment.Name, string.Join(", ", r.Environment.Groups),
                    EnvironmentResult.Describe(r.State) + (r.IsAmbiguous ? " (ambiguous)" : string.Empty),
                    group == null ? string.Empty : $"{group.Label} · {group.VersionId}" + (group.IsBaseline ? " (baseline)" : string.Empty),
                    ReportText.Date(r.Definition?.Audit?.ModifiedOn), ReportText.ModifiedBy(r), ReportText.Managed(r.Definition?.Audit?.IsManaged),
                    ReportText.Notes(r), r.Duration.TotalSeconds.ToString("0.0"),
                })
                {
                    Tag = r,
                    ForeColor = Theme.StateFore(r.State),
                    BackColor = Theme.StateBack(r.State),
                    ToolTipText = r.Environment.Url,
                };
                environmentRows[r.Environment.Id] = item;
                environmentList.Items.Add(item);
            }

            environmentList.EndUpdate();

            impactSource.Items.Clear();
            foreach (var r in result.Results.Where(r => r.State == ResultState.Found))
            {
                impactSource.Items.Add(new EnvironmentChoice(r));
            }

            impactList.Items.Clear();
            impactChanges.Items.Clear();
            if (impactSource.Items.Count > 0)
            {
                var reference = impactSource.Items.Cast<EnvironmentChoice>()
                    .FirstOrDefault(c => result.ReferenceEnvironmentId.HasValue && c.Result.Environment.Id == result.ReferenceEnvironmentId.Value);
                impactSource.SelectedItem = reference ?? impactSource.Items[0];
            }

            tabs.SelectedIndex = result.Groups.Count > 0 ? 0 : 1;
            if (versionList.Items.Count > 0)
            {
                var first = versionList.Items.Cast<ListViewItem>().FirstOrDefault(i => i.Tag is VersionGroup g && !g.IsBaseline) ?? versionList.Items[0];
                first.Selected = true;
            }
        }

        private void ShowGroupDifferences()
        {
            differenceList.BeginUpdate();
            differenceList.Items.Clear();
            sideBySideButton.Enabled = Result != null && Result.Groups.Count > 0;
            if (versionList.SelectedItems.Count == 1 && versionList.SelectedItems[0].Tag is VersionGroup g && Result != null)
            {
                if (g.IsBaseline)
                {
                    differenceTitle.Text = $"{g.Title}: this is the baseline the other versions are compared with. Summary: {g.Summary}";
                }
                else
                {
                    differenceTitle.Text = $"{g.Title} compared with {Result.Baseline.Title}: {g.DifferencesFromBaseline.Count} difference(s), {g.ChangedLinesFromBaseline} changed line(s)";
                    foreach (var d in g.DifferencesFromBaseline)
                    {
                        differenceList.Items.Add(DifferenceItem(d));
                    }

                    if (g.DifferencesFromBaseline.Count == 0)
                    {
                        differenceList.Items.Add(new ListViewItem(new[] { "", "", "Differences are in the details only. Use Side-by-side to see them.", "", "" }));
                    }
                }
            }
            else if (versionList.SelectedItems.Count == 1 && versionList.SelectedItems[0].Tag is EnvironmentResult r)
            {
                differenceTitle.Text = $"{r.Environment.Name}: {EnvironmentResult.Describe(r.State)}";
                differenceList.Items.Add(new ListViewItem(new[] { "", "", r.Guidance ?? r.Message ?? string.Empty, "", "" }));
            }

            differenceList.EndUpdate();
        }

        private static ListViewItem DifferenceItem(Difference d)
        {
            var change = d.Change == ChangeKind.Added ? "+ Added" : d.Change == ChangeKind.Removed ? "− Removed" : "~ Changed";
            return new ListViewItem(new[] { change, d.Kind, d.Name, d.Opaque ? (d.Before == null ? "" : "(content)") : d.Before ?? "", d.Opaque ? (d.After == null ? "" : "(changed content)") : d.After ?? "" })
            {
                BackColor = d.Change == ChangeKind.Added ? Theme.AddedBack : d.Change == ChangeKind.Removed ? Theme.RemovedBack : Theme.ModifiedBack,
                ToolTipText = d.Describe(),
            };
        }

        private void ShowImpact()
        {
            impactList.BeginUpdate();
            impactList.Items.Clear();
            impactChanges.Items.Clear();
            if (Result != null && impactSource.SelectedItem is EnvironmentChoice choice)
            {
                foreach (var row in DeploymentImpactAnalyzer.Analyze(Result, choice.Result.Environment.Id))
                {
                    var item = new ListViewItem(new[] { row.Target.Environment.Name, ImpactRow.Describe(row.Outcome), row.Summary }) { Tag = row };
                    switch (row.Outcome)
                    {
                        case ImpactOutcome.WillUpdate:
                            item.BackColor = row.MayOverwriteLocalChanges ? Theme.BadBack : Theme.WarnBack;
                            break;
                        case ImpactOutcome.WillCreate:
                            item.BackColor = Theme.AddedBack;
                            break;
                        case ImpactOutcome.Unknown:
                            item.BackColor = Theme.MutedBack;
                            break;
                        case ImpactOutcome.Source:
                            item.Font = new Font(impactList.Font, FontStyle.Bold);
                            break;
                    }

                    impactList.Items.Add(item);
                }
            }

            impactList.EndUpdate();
        }

        private void ShowImpactChanges()
        {
            impactChanges.BeginUpdate();
            impactChanges.Items.Clear();
            if (impactList.SelectedItems.Count == 1 && impactList.SelectedItems[0].Tag is ImpactRow row)
            {
                foreach (var d in row.Changes)
                {
                    impactChanges.Items.Add(DifferenceItem(d));
                }
            }

            impactChanges.EndUpdate();
        }

        private void OpenSideBySide()
        {
            if (Result == null || Result.Groups.Count == 0)
            {
                return;
            }

            var selectedGroup = versionList.SelectedItems.Count == 1 ? versionList.SelectedItems[0].Tag as VersionGroup : null;
            var baseline = Result.Baseline;
            var right = selectedGroup != null && !selectedGroup.IsBaseline ? selectedGroup : Result.Groups.FirstOrDefault(g => !g.IsBaseline) ?? baseline;
            using (var form = new DiffViewerForm(Result, baseline, right))
            {
                form.ShowDialog(FindForm());
            }
        }

        private void OpenEnvironment()
        {
            if (Result == null || environmentList.SelectedItems.Count != 1 || !(environmentList.SelectedItems[0].Tag is EnvironmentResult r))
            {
                return;
            }

            var group = Result.GroupOf(r);
            if (group == null)
            {
                MessageBox.Show(FindForm(), $"{r.Environment.Name}: {EnvironmentResult.Describe(r.State)}\n\n{r.Message}\n\n{r.Guidance}",
                    "Environment details", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            using (var form = new DiffViewerForm(Result, Result.Baseline, group))
            {
                form.ShowDialog(FindForm());
            }
        }

        private sealed class EnvironmentChoice
        {
            public EnvironmentChoice(EnvironmentResult result)
            {
                Result = result;
            }

            public EnvironmentResult Result { get; }

            public override string ToString()
            {
                return $"{Result.Environment.Name} (version {Result.VersionId})";
            }
        }
    }
}
