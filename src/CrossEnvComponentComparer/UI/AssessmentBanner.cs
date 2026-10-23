using System.Drawing;
using System.Windows.Forms;
using CrossEnvComponentComparer.Core.Model;

namespace CrossEnvComponentComparer.UI
{
    /// <summary>Coloured strip with the overall assessment. Status is always spelled out, never colour-only.</summary>
    internal sealed class AssessmentBanner : Panel
    {
        private readonly Label icon;
        private readonly Label headline;
        private readonly Label detail;

        public AssessmentBanner()
        {
            Dock = DockStyle.Top;
            Height = 96;
            Padding = new Padding(12, 8, 12, 8);

            icon = new Label { Dock = DockStyle.Left, Width = 44, Font = new Font("Segoe UI Symbol", 22f), TextAlign = ContentAlignment.TopCenter };
            headline = new Label { Dock = DockStyle.Top, AutoSize = false, Height = 26, Font = new Font(SystemFonts.MessageBoxFont.FontFamily, 11.5f, FontStyle.Bold) };
            detail = new Label { Dock = DockStyle.Fill, AutoSize = false };
            var text = new Panel { Dock = DockStyle.Fill };
            text.Controls.Add(detail);
            text.Controls.Add(headline);
            Controls.Add(text);
            Controls.Add(icon);
            ShowIdle();
        }

        public void ShowIdle()
        {
            Apply(SystemColors.Control, SystemColors.ControlText, "ⓘ", "Ready to compare",
                "1. Choose a component type and name (or Search).  2. Tick two or more environments or groups.  3. Click Compare (F5).\n" +
                "The tool only reads metadata. It never changes an environment and sends no data anywhere.");
        }

        public void ShowRunning(int environments)
        {
            Apply(Theme.MutedBack, Theme.MutedFore, "⟳", $"Comparing {environments} environment(s)…",
                "Each environment is read in the background. You can keep working; click Cancel to stop.");
        }

        public void Show(Assessment a)
        {
            var qualifiers = a.Qualifiers.Count == 0 ? string.Empty : "\n" + string.Join(" · ", a.Qualifiers);
            switch (a.Status)
            {
                case OverallStatus.Aligned:
                    Apply(Theme.OkBack, Theme.OkFore, "✔", "ALIGNED – " + a.Headline, a.Detail + qualifiers);
                    break;
                case OverallStatus.Diverged when a.Level == DivergenceLevel.High:
                    Apply(Theme.BadBack, Theme.BadFore, "⚠", "DIVERGED – " + a.Headline, a.Detail + qualifiers);
                    break;
                case OverallStatus.Diverged:
                    Apply(Theme.WarnBack, Theme.WarnFore, "⚠", "DIVERGED – " + a.Headline, a.Detail + qualifiers);
                    break;
                default:
                    Apply(Theme.MutedBack, Theme.MutedFore, "?", a.Headline, a.Detail + qualifiers);
                    break;
            }
        }

        private void Apply(Color back, Color fore, string glyph, string title, string text)
        {
            BackColor = back;
            icon.ForeColor = fore;
            headline.ForeColor = fore;
            icon.Text = glyph;
            headline.Text = title;
            detail.Text = text;
            AccessibleName = title;
            AccessibleDescription = text;
        }
    }
}
