using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using CrossEnvComponentComparer.Core.Batch;
using CrossEnvComponentComparer.Core.Data;

namespace CrossEnvComponentComparer.UI
{
    /// <summary>Left side in batch mode: one text box with several components separated by ';'.</summary>
    internal sealed class BatchInputPanel : UserControl
    {
        private readonly IReadOnlyList<IComponentProvider> providers;
        private readonly TextBox input;
        private readonly Label count;

        public BatchInputPanel(IReadOnlyList<IComponentProvider> providers)
        {
            this.providers = providers;
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;

            var layout = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 1 };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

            var caption = Theme.Caption("Components (separate with ; or one per line)");
            input = new TextBox
            {
                Multiline = true,
                AcceptsReturn = true,
                ScrollBars = ScrollBars.Vertical,
                Height = 150,
                Dock = DockStyle.Top,
                AccessibleName = "Components to compare",
                WordWrap = true,
            };
            input.TextChanged += (s, e) =>
            {
                UpdateCount();
                InputChanged?.Invoke(this, EventArgs.Empty);
            };

            var hint = Theme.Hint("Example: Account; Active Accounts; new_/scripts/account.js; Salesperson; Account - Credit check\n" +
                                  "The type of each one is detected automatically. Optional: view:Active Accounts@account");
            count = new Label { AutoSize = true, ForeColor = Theme.Accent, Margin = new Padding(0, 2, 0, 2) };

            var help = new LinkLabel { Text = "Syntax and type prefixes…", AutoSize = true, Margin = new Padding(0, 2, 0, 4) };
            help.LinkClicked += (s, e) => MessageBox.Show(FindForm(), BatchParser.SyntaxHelp(providers), "Several components: syntax",
                MessageBoxButtons.OK, MessageBoxIcon.Information);

            var detect = new Button { Text = "Detect types", AutoSize = true, Margin = new Padding(0, 2, 0, 0) };
            detect.Click += (s, e) => DetectRequested?.Invoke(this, EventArgs.Empty);

            layout.Controls.Add(caption);
            layout.Controls.Add(input);
            layout.Controls.Add(count);
            layout.Controls.Add(hint);
            var row = new FlowLayoutPanel { AutoSize = true, Margin = new Padding(0) };
            row.Controls.Add(detect);
            row.Controls.Add(help);
            layout.Controls.Add(row);
            Controls.Add(layout);
            UpdateCount();
        }

        public event EventHandler DetectRequested;

        public event EventHandler InputChanged;

        public string InputText
        {
            get => input.Text;
            set => input.Text = value ?? string.Empty;
        }

        /// <summary>The entries as parsed, one per line: used to know whether detection is still current.</summary>
        public string Normalized => string.Join("\n", BatchParser.Parse(input.Text, providers).ConvertAll(t => t.Raw));

        private void UpdateCount()
        {
            var n = BatchParser.Parse(input.Text, providers).Count;
            count.Text = n == 0 ? "No components entered yet" : $"{n} component(s) entered";
            count.ForeColor = n == 0 ? Theme.MutedFore : Theme.Accent;
        }
    }
}
