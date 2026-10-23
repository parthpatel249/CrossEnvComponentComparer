using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using CrossEnvComponentComparer.Core.Data;
using CrossEnvComponentComparer.Core.Model;

namespace CrossEnvComponentComparer.UI
{
    /// <summary>"1. Component": type, table, sub-type and name, with Search.</summary>
    internal sealed class ComponentSelector : UserControl
    {
        private const string AnySubType = "(any)";

        private readonly ComboBox typeBox;
        private readonly Label tableLabel;
        private readonly TextBox tableBox;
        private readonly Label subTypeLabel;
        private readonly ComboBox subTypeBox;
        private readonly Label nameLabel;
        private readonly TextBox nameBox;
        private readonly Label description;
        private readonly Label warning;
        private readonly Label pickedLabel;
        private Guid? preferredId;
        private bool applying;

        public ComponentSelector(IEnumerable<IComponentProvider> providers)
        {
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
            Dock = DockStyle.Top;

            var layout = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 2, Padding = new Padding(0) };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

            typeBox = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Top, AccessibleName = "Component type" };
            typeBox.Items.AddRange(providers.Select(p => (object)p.Info).ToArray());
            typeBox.SelectedIndexChanged += (s, e) => OnTypeChanged();

            tableLabel = Theme.Caption("Table (logical name)");
            tableBox = new TextBox { Dock = DockStyle.Top, AccessibleName = "Table logical name" };
            Theme.SetCue(tableBox, "e.g. account");
            tableBox.TextChanged += (s, e) => ClearPick();

            subTypeLabel = Theme.Caption("Type");
            subTypeBox = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Top };
            subTypeBox.SelectedIndexChanged += (s, e) => ClearPick();

            nameLabel = Theme.Caption("Name");
            nameBox = new TextBox { Dock = DockStyle.Top, AccessibleName = "Component name" };
            nameBox.TextChanged += (s, e) => ClearPick();
            var searchButton = new Button { Text = "Search…", AutoSize = true, Margin = new Padding(4, 0, 0, 0) };
            searchButton.Click += (s, e) => SearchRequested?.Invoke(this, EventArgs.Empty);
            nameBox.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Enter && e.Control)
                {
                    SearchRequested?.Invoke(this, EventArgs.Empty);
                    e.SuppressKeyPress = true;
                }
            };

            pickedLabel = new Label { AutoSize = true, ForeColor = Theme.OkFore, Margin = new Padding(0, 2, 0, 0), Visible = false };
            description = Theme.Hint(string.Empty);
            warning = new Label { AutoSize = true, ForeColor = Theme.WarnFore, MaximumSize = new Size(340, 0), Margin = new Padding(0, 2, 0, 4), Visible = false };

            var row = 0;
            void Add(Control c, int span = 2)
            {
                layout.Controls.Add(c, 0, row);
                layout.SetColumnSpan(c, span);
                row++;
            }

            Add(Theme.Caption("Component type"));
            Add(typeBox);
            Add(description);
            Add(warning);
            Add(tableLabel);
            Add(tableBox);
            Add(subTypeLabel);
            Add(subTypeBox);
            Add(nameLabel);
            layout.Controls.Add(nameBox, 0, row);
            layout.Controls.Add(searchButton, 1, row);
            row++;
            Add(pickedLabel);

            Controls.Add(layout);
        }

        public event EventHandler SearchRequested;

        public ComponentTypeInfo SelectedInfo => typeBox.SelectedItem as ComponentTypeInfo;

        public void SetQuery(ComponentQuery query, bool picked = false)
        {
            applying = true;
            try
            {
                var info = typeBox.Items.Cast<ComponentTypeInfo>().FirstOrDefault(i => i.Type == query.Type) ?? typeBox.Items.Cast<ComponentTypeInfo>().First();
                typeBox.SelectedItem = info;
                OnTypeChanged();
                tableBox.Text = query.Table ?? string.Empty;
                nameBox.Text = query.Name ?? string.Empty;
                var option = subTypeBox.Items.OfType<SubTypeOption>().FirstOrDefault(o => o.Value == query.SubType);
                subTypeBox.SelectedItem = (object)option ?? AnySubType;
                preferredId = picked ? query.PreferredId : null;
                pickedLabel.Visible = preferredId.HasValue;
                pickedLabel.Text = preferredId.HasValue ? "✔ Picked from search: matched by id first, then by name." : string.Empty;
            }
            finally
            {
                applying = false;
            }
        }

        /// <summary>The query as entered; null with a message when something required is missing.</summary>
        public ComponentQuery GetQuery(out string problem)
        {
            problem = null;
            var info = SelectedInfo;
            var query = new ComponentQuery
            {
                Type = info.Type,
                Table = info.Table == TableRequirement.None ? null : NullIfEmpty(tableBox.Text),
                Name = NullIfEmpty(nameBox.Text),
                SubType = (subTypeBox.SelectedItem as SubTypeOption)?.Value,
                PreferredId = preferredId,
            };

            if (info.Table == TableRequirement.Required && string.IsNullOrEmpty(query.Table))
            {
                problem = $"Enter the table logical name for the {info.DisplayName.ToLowerInvariant()} (for example: account).";
            }
            else if (info.NameRequired && string.IsNullOrEmpty(query.Name))
            {
                problem = $"Enter the {info.NameLabel.ToLowerInvariant()}, or click Search to find it.";
            }

            return problem == null ? query : null;
        }

        /// <summary>Scope for Search: type, table and sub-type; the name box is the search text.</summary>
        public ComponentQuery GetSearchScope(out string text)
        {
            text = nameBox.Text.Trim();
            return new ComponentQuery
            {
                Type = SelectedInfo.Type,
                Table = SelectedInfo.Table == TableRequirement.None ? null : NullIfEmpty(tableBox.Text),
                SubType = (subTypeBox.SelectedItem as SubTypeOption)?.Value,
            };
        }

        private void OnTypeChanged()
        {
            var info = SelectedInfo;
            if (info == null)
            {
                return;
            }

            var showTable = info.Table != TableRequirement.None;
            tableLabel.Visible = tableBox.Visible = showTable;
            tableLabel.Text = info.Table == TableRequirement.Required ? "Table (logical name)" : "Table (logical name, optional)";

            subTypeBox.Items.Clear();
            subTypeBox.Items.Add(AnySubType);
            subTypeBox.Items.AddRange(info.SubTypes.Cast<object>().ToArray());
            subTypeBox.SelectedIndex = 0;
            subTypeLabel.Text = info.SubTypeLabel ?? "Type";
            subTypeLabel.Visible = subTypeBox.Visible = info.SubTypes.Count > 0;

            nameLabel.Text = info.NameLabel;
            Theme.SetCue(nameBox, info.NameHint);
            description.Text = info.Description;
            warning.Text = "⏱ " + info.SlowWarning;
            warning.Visible = !string.IsNullOrEmpty(info.SlowWarning);
            ClearPick();
        }

        private void ClearPick()
        {
            if (applying)
            {
                return;
            }

            preferredId = null;
            pickedLabel.Visible = false;
        }

        private static string NullIfEmpty(string text)
        {
            return string.IsNullOrWhiteSpace(text) ? null : text.Trim();
        }
    }
}
