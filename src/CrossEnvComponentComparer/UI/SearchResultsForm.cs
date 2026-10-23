using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using CrossEnvComponentComparer.Core.Data;
using CrossEnvComponentComparer.Core.Export;

namespace CrossEnvComponentComparer.UI
{
    /// <summary>Lets the user pick one component from search results.</summary>
    internal sealed class SearchResultsForm : Form
    {
        private readonly IReadOnlyList<ComponentCandidate> candidates;
        private readonly ListView list;
        private readonly TextBox filter;

        public SearchResultsForm(string title, string environmentName, IReadOnlyList<ComponentCandidate> candidates, int max)
        {
            this.candidates = candidates;
            Text = title;
            StartPosition = FormStartPosition.CenterParent;
            Size = new Size(980, 560);
            MinimizeBox = false;
            MaximizeBox = false;
            ShowIcon = false;
            ShowInTaskbar = false;
            AutoScaleMode = AutoScaleMode.Font;

            var info = new Label
            {
                Dock = DockStyle.Top,
                Height = 40,
                Padding = new Padding(8, 6, 8, 0),
                Text = $"Found in '{environmentName}'. {(candidates.Count >= max ? $"Showing the first {max}; type more of the name to narrow down. " : string.Empty)}" +
                       "Double-click a row, or select it and click Use.",
            };
            filter = new TextBox { Dock = DockStyle.Top };
            Theme.SetCue(filter, "Filter these results");
            filter.TextChanged += (s, e) => Fill();

            list = Theme.DetailsList(("Name", 320), ("Table", 120), ("Type", 140), ("Description", 220), ("Modified", 110), ("Managed", 80));
            list.DoubleClick += (s, e) => Accept();

            var ok = new Button { Text = "Use", DialogResult = DialogResult.None, AutoSize = true };
            ok.Click += (s, e) => Accept();
            var cancel = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel, AutoSize = true };
            var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, FlowDirection = FlowDirection.RightToLeft, AutoSize = true, Padding = new Padding(6) };
            buttons.Controls.Add(cancel);
            buttons.Controls.Add(ok);
            AcceptButton = ok;
            CancelButton = cancel;

            Controls.Add(list);
            Controls.Add(filter);
            Controls.Add(info);
            Controls.Add(buttons);
            Fill();
        }

        public ComponentCandidate Selected { get; private set; }

        private void Fill()
        {
            var text = filter.Text.Trim();
            list.BeginUpdate();
            list.Items.Clear();
            foreach (var c in candidates.Where(c => text.Length == 0
                                                    || (c.Name ?? string.Empty).IndexOf(text, StringComparison.CurrentCultureIgnoreCase) >= 0
                                                    || (c.Table ?? string.Empty).IndexOf(text, StringComparison.CurrentCultureIgnoreCase) >= 0
                                                    || (c.Description ?? string.Empty).IndexOf(text, StringComparison.CurrentCultureIgnoreCase) >= 0))
            {
                list.Items.Add(new ListViewItem(new[]
                {
                    c.Name, c.Table ?? string.Empty, c.SubTypeLabel ?? string.Empty, c.Description ?? string.Empty,
                    ReportText.Date(c.ModifiedOn), ReportText.Managed(c.IsManaged),
                })
                { Tag = c });
            }

            list.EndUpdate();
            if (list.Items.Count > 0)
            {
                list.Items[0].Selected = true;
            }
        }

        private void Accept()
        {
            if (list.SelectedItems.Count != 1)
            {
                return;
            }

            Selected = (ComponentCandidate)list.SelectedItems[0].Tag;
            DialogResult = DialogResult.OK;
            Close();
        }
    }
}
