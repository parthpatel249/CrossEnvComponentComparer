using System.Drawing;
using System.Windows.Forms;
using CrossEnvComponentComparer.Settings;

namespace CrossEnvComponentComparer.UI
{
    /// <summary>What counts as "the same" component, and how many environments are read at once.</summary>
    internal sealed class OptionsForm : Form
    {
        private readonly CheckBox maskLayout;
        private readonly CheckBox maskAll;
        private readonly CheckBox scriptWhitespace;
        private readonly CheckBox standardRibbon;
        private readonly NumericUpDown parallel;

        public OptionsForm(PluginSettings settings)
        {
            Text = "Comparison options";
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MinimizeBox = false;
            MaximizeBox = false;
            ShowIcon = false;
            ShowInTaskbar = false;
            AutoScaleMode = AutoScaleMode.Font;
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
            Padding = new Padding(12);

            var layout = new TableLayoutPanel { AutoSize = true, ColumnCount = 1, Dock = DockStyle.Fill };
            maskLayout = Option(layout, "Ignore generated layout ids", settings.MaskLayoutIds,
                "Form tab, section and cell ids, event handler ids and designer ids are created automatically and often differ between environments. Recommended.");
            maskAll = Option(layout, "Ignore all GUIDs (including references to records)", settings.MaskAllGuids,
                "Also ignores references to records such as the view used by a subgrid or a user in a filter. Turn on when those records were created separately in each environment.");
            scriptWhitespace = Option(layout, "Ignore whitespace-only changes in scripts", settings.IgnoreScriptWhitespace,
                "Indentation, blank lines and line endings in web resources do not count as differences.");
            standardRibbon = Option(layout, "Include standard (Mscrm.*) ribbon elements", settings.IncludeStandardRibbonElements,
                "By default only custom buttons, commands and rules are compared. Standard elements can differ just because environments are on different platform versions.");

            var parallelRow = new FlowLayoutPanel { AutoSize = true, Margin = new Padding(0, 10, 0, 0) };
            parallelRow.Controls.Add(new Label { Text = "Environments read at the same time:", AutoSize = true, Margin = new Padding(0, 6, 6, 0) });
            parallel = new NumericUpDown { Minimum = 1, Maximum = 8, Value = settings.MaxParallel < 1 ? 4 : settings.MaxParallel, Width = 60 };
            parallelRow.Controls.Add(parallel);
            layout.Controls.Add(parallelRow);

            var ok = new Button { Text = "OK", DialogResult = DialogResult.OK, AutoSize = true };
            var cancel = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel, AutoSize = true };
            var buttons = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.RightToLeft, Dock = DockStyle.Fill, Margin = new Padding(0, 12, 0, 0) };
            buttons.Controls.Add(cancel);
            buttons.Controls.Add(ok);
            layout.Controls.Add(buttons);
            AcceptButton = ok;
            CancelButton = cancel;
            Controls.Add(layout);
        }

        public void ApplyTo(PluginSettings settings)
        {
            settings.MaskLayoutIds = maskLayout.Checked;
            settings.MaskAllGuids = maskAll.Checked;
            settings.IgnoreScriptWhitespace = scriptWhitespace.Checked;
            settings.IncludeStandardRibbonElements = standardRibbon.Checked;
            settings.MaxParallel = (int)parallel.Value;
        }

        private static CheckBox Option(TableLayoutPanel layout, string text, bool value, string help)
        {
            var box = new CheckBox { Text = text, Checked = value, AutoSize = true, Margin = new Padding(0, 8, 0, 0), Font = new Font(SystemFonts.MessageBoxFont, FontStyle.Bold) };
            layout.Controls.Add(box);
            layout.Controls.Add(new Label { Text = help, AutoSize = true, MaximumSize = new Size(480, 0), ForeColor = Theme.MutedFore, Margin = new Padding(18, 0, 0, 0) });
            return box;
        }
    }
}
