using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using CrossEnvComponentComparer.Connections;
using CrossEnvComponentComparer.Settings;

namespace CrossEnvComponentComparer.UI
{
    /// <summary>Create, rename, colour, fill, import and export environment groups (tags).</summary>
    internal sealed class GroupManagerForm : Form
    {
        private readonly IReadOnlyList<SavedConnection> connections;
        private readonly List<EnvironmentGroup> groups;
        private readonly ListBox groupList;
        private readonly CheckedListBox memberList;
        private readonly Label membersCaption;
        private bool loading;

        public GroupManagerForm(IReadOnlyList<SavedConnection> connections, IEnumerable<EnvironmentGroup> current)
        {
            this.connections = connections;
            groups = current.Select(Clone).ToList();

            Text = "Environment groups";
            StartPosition = FormStartPosition.CenterParent;
            Size = new Size(820, 520);
            MinimizeBox = false;
            MaximizeBox = false;
            ShowIcon = false;
            ShowInTaskbar = false;
            AutoScaleMode = AutoScaleMode.Font;

            var intro = new Label
            {
                Dock = DockStyle.Top,
                Height = 48,
                Padding = new Padding(8, 8, 8, 0),
                Text = "Group your environments any way you like: by stage (Dev, Test, Prod), client, region or business unit. " +
                       "An environment can be in several groups. Groups store only connection names and URLs, never credentials.",
            };

            groupList = new ListBox { Dock = DockStyle.Fill, IntegralHeight = false };
            groupList.SelectedIndexChanged += (s, e) => ShowMembers();
            var groupButtons = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true };
            groupButtons.Controls.Add(Button("New…", (s, e) => AddGroup()));
            groupButtons.Controls.Add(Button("Rename…", (s, e) => RenameGroup()));
            groupButtons.Controls.Add(Button("Colour…", (s, e) => ColourGroup()));
            groupButtons.Controls.Add(Button("Delete", (s, e) => DeleteGroup()));
            var left = new Panel { Dock = DockStyle.Left, Width = 260, Padding = new Padding(8, 0, 4, 0) };
            left.Controls.Add(groupList);
            left.Controls.Add(new Label { Text = "Groups", Dock = DockStyle.Top, Height = 20, Font = new Font(Font, FontStyle.Bold) });
            left.Controls.Add(groupButtons);

            memberList = new CheckedListBox { Dock = DockStyle.Fill, CheckOnClick = true, IntegralHeight = false };
            memberList.ItemCheck += OnMemberCheck;
            membersCaption = new Label { Text = "Members", Dock = DockStyle.Top, Height = 20, Font = new Font(Font, FontStyle.Bold) };
            var right = new Panel { Dock = DockStyle.Fill, Padding = new Padding(4, 0, 8, 0) };
            right.Controls.Add(memberList);
            right.Controls.Add(membersCaption);

            var import = Button("Import…", (s, e) => Import());
            var export = Button("Export…", (s, e) => Export());
            var ok = new Button { Text = "Save", DialogResult = DialogResult.OK, AutoSize = true };
            var cancel = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel, AutoSize = true };
            var bottom = new FlowLayoutPanel { Dock = DockStyle.Bottom, FlowDirection = FlowDirection.RightToLeft, AutoSize = true, Padding = new Padding(6) };
            bottom.Controls.Add(cancel);
            bottom.Controls.Add(ok);
            bottom.Controls.Add(export);
            bottom.Controls.Add(import);
            AcceptButton = ok;
            CancelButton = cancel;

            Controls.Add(right);
            Controls.Add(left);
            Controls.Add(intro);
            Controls.Add(bottom);

            RefreshGroups();
        }

        public List<EnvironmentGroup> Groups => groups;

        private static Button Button(string text, EventHandler onClick)
        {
            var b = new Button { Text = text, AutoSize = true, Margin = new Padding(0, 4, 4, 0) };
            b.Click += onClick;
            return b;
        }

        private static EnvironmentGroup Clone(EnvironmentGroup g)
        {
            return new EnvironmentGroup
            {
                Name = g.Name,
                Color = g.Color,
                Members = g.Members.Select(m => new ConnectionRef { ConnectionId = m.ConnectionId, Name = m.Name, Url = m.Url }).ToList(),
            };
        }

        private EnvironmentGroup Current => groupList.SelectedItem as EnvironmentGroup;

        private void RefreshGroups(EnvironmentGroup select = null)
        {
            groupList.Items.Clear();
            foreach (var g in groups.OrderBy(g => g.Name, StringComparer.CurrentCultureIgnoreCase))
            {
                groupList.Items.Add(g);
            }

            if (select != null)
            {
                groupList.SelectedItem = select;
            }
            else if (groupList.Items.Count > 0)
            {
                groupList.SelectedIndex = 0;
            }

            ShowMembers();
        }

        private void ShowMembers()
        {
            loading = true;
            memberList.Items.Clear();
            var group = Current;
            membersCaption.Text = group == null ? "Members (create a group first)" : $"Members of '{group.Name}'";
            memberList.Enabled = group != null;
            foreach (var c in connections)
            {
                memberList.Items.Add(new ConnectionChoice(c), group != null && group.Contains(c));
            }

            // Members that are not among this user's connections (e.g. imported from a teammate).
            foreach (var orphan in group?.Members.Where(m => !connections.Any(c => c.Id == m.ConnectionId ||
                                                                                   string.Equals(c.Url, m.Url, StringComparison.OrdinalIgnoreCase)))
                                   ?? Enumerable.Empty<ConnectionRef>())
            {
                memberList.Items.Add(new OrphanChoice(orphan), true);
            }

            loading = false;
        }

        private void OnMemberCheck(object sender, ItemCheckEventArgs e)
        {
            var group = Current;
            if (loading || group == null)
            {
                return;
            }

            switch (memberList.Items[e.Index])
            {
                case ConnectionChoice choice when e.NewValue == CheckState.Checked:
                    if (!group.Contains(choice.Connection))
                    {
                        group.Members.Add(ConnectionRef.From(choice.Connection));
                    }

                    break;
                case ConnectionChoice choice:
                    group.Members.RemoveAll(m => m.ConnectionId == choice.Connection.Id
                                                 || string.Equals(m.Url, choice.Connection.Url, StringComparison.OrdinalIgnoreCase));
                    break;
                case OrphanChoice orphan when e.NewValue == CheckState.Unchecked:
                    group.Members.Remove(orphan.Reference);
                    break;
            }
        }

        private void AddGroup()
        {
            var name = Prompt.Show(this, "New group", "Group name (for example: Prod, Client A, EMEA):", string.Empty);
            if (string.IsNullOrWhiteSpace(name))
            {
                return;
            }

            if (groups.Any(g => string.Equals(g.Name, name.Trim(), StringComparison.CurrentCultureIgnoreCase)))
            {
                MessageBox.Show(this, "A group with this name already exists.", Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            var group = new EnvironmentGroup { Name = name.Trim() };
            groups.Add(group);
            RefreshGroups(group);
        }

        private void RenameGroup()
        {
            var group = Current;
            if (group == null)
            {
                return;
            }

            var name = Prompt.Show(this, "Rename group", "New name:", group.Name);
            if (!string.IsNullOrWhiteSpace(name))
            {
                group.Name = name.Trim();
                RefreshGroups(group);
            }
        }

        private void ColourGroup()
        {
            var group = Current;
            if (group == null)
            {
                return;
            }

            using (var dialog = new ColorDialog { FullOpen = true })
            {
                if (dialog.ShowDialog(this) == DialogResult.OK)
                {
                    group.Color = ColorTranslator.ToHtml(dialog.Color);
                }
            }
        }

        private void DeleteGroup()
        {
            var group = Current;
            if (group != null && MessageBox.Show(this, $"Delete the group '{group.Name}'? The connections themselves are not affected.", Text,
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
            {
                groups.Remove(group);
                RefreshGroups();
            }
        }

        private void Import()
        {
            using (var dialog = new OpenFileDialog { Filter = "Environment groups (*.json)|*.json|All files (*.*)|*.*", Title = "Import environment groups" })
            {
                if (dialog.ShowDialog(this) != DialogResult.OK)
                {
                    return;
                }

                try
                {
                    var count = GroupFile.Merge(groups, GroupFile.Load(dialog.FileName));
                    RefreshGroups();
                    MessageBox.Show(this, $"{count} group(s) imported. Environments are matched to your own connections by URL.", Text,
                        MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
                catch (Exception ex)
                {
                    MessageBox.Show(this, "Could not import: " + ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            }
        }

        private void Export()
        {
            using (var dialog = new SaveFileDialog { Filter = "Environment groups (*.json)|*.json", FileName = "environment-groups.json", Title = "Export environment groups" })
            {
                if (dialog.ShowDialog(this) == DialogResult.OK)
                {
                    GroupFile.Save(dialog.FileName, groups);
                }
            }
        }

        private sealed class ConnectionChoice
        {
            public ConnectionChoice(SavedConnection connection)
            {
                Connection = connection;
            }

            public SavedConnection Connection { get; }

            public override string ToString()
            {
                return $"{Connection.Name}   ({Connection.Url})";
            }
        }

        private sealed class OrphanChoice
        {
            public OrphanChoice(ConnectionRef reference)
            {
                Reference = reference;
            }

            public ConnectionRef Reference { get; }

            public override string ToString()
            {
                return $"{Reference.Name}   ({Reference.Url}) – not in your saved connections";
            }
        }
    }

    /// <summary>Tiny text-input dialog.</summary>
    internal static class Prompt
    {
        public static string Show(IWin32Window owner, string title, string caption, string value)
        {
            using (var form = new Form
            {
                Text = title,
                StartPosition = FormStartPosition.CenterParent,
                FormBorderStyle = FormBorderStyle.FixedDialog,
                MinimizeBox = false,
                MaximizeBox = false,
                ShowIcon = false,
                ShowInTaskbar = false,
                ClientSize = new Size(420, 120),
                AutoScaleMode = AutoScaleMode.Font,
            })
            {
                var label = new Label { Text = caption, Left = 12, Top = 12, AutoSize = true };
                var box = new TextBox { Text = value, Left = 12, Top = 36, Width = 396 };
                var ok = new Button { Text = "OK", DialogResult = DialogResult.OK, Left = 252, Top = 76, Width = 75 };
                var cancel = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel, Left = 333, Top = 76, Width = 75 };
                form.Controls.AddRange(new Control[] { label, box, ok, cancel });
                form.AcceptButton = ok;
                form.CancelButton = cancel;
                return form.ShowDialog(owner) == DialogResult.OK ? box.Text : null;
            }
        }
    }
}
