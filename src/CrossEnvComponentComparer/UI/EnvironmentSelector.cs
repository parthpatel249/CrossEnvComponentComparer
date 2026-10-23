using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using CrossEnvComponentComparer.Connections;
using CrossEnvComponentComparer.Settings;

namespace CrossEnvComponentComparer.UI
{
    /// <summary>
    /// "2. Environments": the user's saved XrmToolBox connections organised by their own groups.
    /// A connection can be in several groups; ticking it anywhere ticks it everywhere.
    /// </summary>
    internal sealed class EnvironmentSelector : UserControl
    {
        private const string OtherNodeText = "Other connections";

        private readonly TreeView tree;
        private readonly TextBox filterBox;
        private readonly Label countLabel;
        private readonly HashSet<Guid> selected = new HashSet<Guid>();
        private IReadOnlyList<SavedConnection> connections = new List<SavedConnection>();
        private IReadOnlyList<EnvironmentGroup> groups = new List<EnvironmentGroup>();
        private bool updating;

        public EnvironmentSelector()
        {
            Dock = DockStyle.Fill;

            filterBox = new TextBox { Dock = DockStyle.Top, AccessibleName = "Filter environments" };
            Theme.SetCue(filterBox, "Filter by name or URL");
            filterBox.TextChanged += (s, e) => Rebuild();

            tree = new TreeView { Dock = DockStyle.Fill, CheckBoxes = true, HideSelection = false, ShowNodeToolTips = true, FullRowSelect = true };
            tree.AfterCheck += OnAfterCheck;
            Theme.EnableDoubleBuffer(tree);

            var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, WrapContents = true, Padding = new Padding(0, 4, 0, 0) };
            buttons.Controls.Add(MakeButton("All", (s, e) => SetAll(true)));
            buttons.Controls.Add(MakeButton("None", (s, e) => SetAll(false)));
            buttons.Controls.Add(MakeButton("Groups…", (s, e) => ManageGroupsRequested?.Invoke(this, EventArgs.Empty)));
            buttons.Controls.Add(MakeButton("Add connection…", (s, e) => AddConnectionRequested?.Invoke(this, EventArgs.Empty)));
            buttons.Controls.Add(MakeButton("Test", (s, e) => TestRequested?.Invoke(this, EventArgs.Empty)));

            countLabel = new Label { Dock = DockStyle.Bottom, AutoSize = false, Height = 20, ForeColor = Theme.MutedFore };

            Controls.Add(tree);
            Controls.Add(filterBox);
            Controls.Add(countLabel);
            Controls.Add(buttons);
        }

        public event EventHandler SelectionChanged;

        public event EventHandler ManageGroupsRequested;

        public event EventHandler AddConnectionRequested;

        public event EventHandler TestRequested;

        public IReadOnlyList<SavedConnection> Connections => connections;

        public IReadOnlyCollection<Guid> SelectedIds => selected;

        public List<SavedConnection> Selected => connections.Where(c => selected.Contains(c.Id)).ToList();

        public void SetData(IReadOnlyList<SavedConnection> allConnections, IReadOnlyList<EnvironmentGroup> allGroups, IEnumerable<Guid> selection)
        {
            connections = allConnections ?? new List<SavedConnection>();
            groups = allGroups ?? new List<EnvironmentGroup>();
            selected.Clear();
            foreach (var id in selection ?? Enumerable.Empty<Guid>())
            {
                if (connections.Any(c => c.Id == id))
                {
                    selected.Add(id);
                }
            }

            Rebuild();
        }

        public void Select(Guid id)
        {
            if (connections.Any(c => c.Id == id) && selected.Add(id))
            {
                Rebuild();
                SelectionChanged?.Invoke(this, EventArgs.Empty);
            }
        }

        /// <summary>Group names a connection belongs to.</summary>
        public IReadOnlyList<string> GroupsOf(SavedConnection connection)
        {
            return groups.Where(g => g.Contains(connection)).Select(g => g.Name).ToList();
        }

        private static Button MakeButton(string text, EventHandler onClick)
        {
            var button = new Button { Text = text, AutoSize = true, Margin = new Padding(0, 0, 4, 4) };
            button.Click += onClick;
            return button;
        }

        private void Rebuild()
        {
            var filter = filterBox.Text.Trim();
            bool Visible(SavedConnection c) => filter.Length == 0
                                               || c.Name.IndexOf(filter, StringComparison.CurrentCultureIgnoreCase) >= 0
                                               || (c.Url ?? string.Empty).IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0;

            updating = true;
            tree.BeginUpdate();
            try
            {
                tree.Nodes.Clear();
                foreach (var group in groups)
                {
                    var members = group.Resolve(connections).Where(Visible).ToList();
                    var node = new TreeNode($"{group.Name} ({members.Count})") { Tag = group, NodeFont = new Font(tree.Font, FontStyle.Bold) };
                    if (!string.IsNullOrEmpty(group.Color))
                    {
                        try
                        {
                            node.ForeColor = ColorTranslator.FromHtml(group.Color);
                        }
                        catch (Exception)
                        {
                            // Ignore invalid colours from imported files.
                        }
                    }

                    foreach (var c in members)
                    {
                        node.Nodes.Add(ConnectionNode(c));
                    }

                    node.Checked = members.Count > 0 && members.All(m => selected.Contains(m.Id));
                    tree.Nodes.Add(node);
                    node.Expand();
                }

                var others = connections.Where(c => !groups.Any(g => g.Contains(c))).Where(Visible).ToList();
                if (others.Count > 0 || groups.Count == 0)
                {
                    var node = new TreeNode(groups.Count == 0 ? $"All connections ({others.Count})" : $"{OtherNodeText} ({others.Count})")
                    {
                        Tag = OtherNodeText,
                        NodeFont = new Font(tree.Font, FontStyle.Bold),
                    };
                    foreach (var c in others)
                    {
                        node.Nodes.Add(ConnectionNode(c));
                    }

                    node.Checked = others.Count > 0 && others.All(o => selected.Contains(o.Id));
                    tree.Nodes.Add(node);
                    node.Expand();
                }

                if (connections.Count == 0)
                {
                    tree.Nodes.Add(new TreeNode("No saved connections yet. Click 'Add connection…'.") { ForeColor = Theme.MutedFore });
                }
            }
            finally
            {
                tree.EndUpdate();
                updating = false;
            }

            UpdateCount();
        }

        private TreeNode ConnectionNode(SavedConnection c)
        {
            return new TreeNode(c.Name)
            {
                Tag = c,
                Checked = selected.Contains(c.Id),
                ToolTipText = $"{c.Url}\nConnection file: {c.FileName}",
            };
        }

        private void OnAfterCheck(object sender, TreeViewEventArgs e)
        {
            if (updating)
            {
                return;
            }

            if (e.Node.Tag is SavedConnection connection)
            {
                if (e.Node.Checked)
                {
                    selected.Add(connection.Id);
                }
                else
                {
                    selected.Remove(connection.Id);
                }
            }
            else
            {
                foreach (TreeNode child in e.Node.Nodes)
                {
                    if (child.Tag is SavedConnection c)
                    {
                        if (e.Node.Checked)
                        {
                            selected.Add(c.Id);
                        }
                        else
                        {
                            selected.Remove(c.Id);
                        }
                    }
                }
            }

            SyncChecks();
            UpdateCount();
            SelectionChanged?.Invoke(this, EventArgs.Empty);
        }

        private void SyncChecks()
        {
            updating = true;
            try
            {
                foreach (TreeNode groupNode in tree.Nodes)
                {
                    var any = false;
                    var all = true;
                    foreach (TreeNode child in groupNode.Nodes)
                    {
                        if (child.Tag is SavedConnection c)
                        {
                            child.Checked = selected.Contains(c.Id);
                            any = true;
                            all &= child.Checked;
                        }
                    }

                    groupNode.Checked = any && all;
                }
            }
            finally
            {
                updating = false;
            }
        }

        private void SetAll(bool value)
        {
            var filter = filterBox.Text.Trim();
            foreach (var c in connections)
            {
                var visible = filter.Length == 0 || c.Name.IndexOf(filter, StringComparison.CurrentCultureIgnoreCase) >= 0
                                                 || (c.Url ?? string.Empty).IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0;
                if (!visible)
                {
                    continue;
                }

                if (value)
                {
                    selected.Add(c.Id);
                }
                else
                {
                    selected.Remove(c.Id);
                }
            }

            SyncChecks();
            UpdateCount();
            SelectionChanged?.Invoke(this, EventArgs.Empty);
        }

        private void UpdateCount()
        {
            countLabel.Text = $"{selected.Count} of {connections.Count} environment(s) selected";
        }
    }
}
