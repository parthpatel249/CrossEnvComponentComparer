using System;
using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;
using CrossEnvComponentComparer.Core.Export;
using CrossEnvComponentComparer.Core.Model;

namespace CrossEnvComponentComparer.UI
{
    /// <summary>Full single-component result (banner, version groups, environments, impact, side-by-side) opened from batch results.</summary>
    internal sealed class ComponentDetailsForm : Form
    {
        private readonly ComparisonResult result;
        private readonly ResultsView view;

        public ComponentDetailsForm(ComparisonResult result, string title)
        {
            this.result = result;
            Text = title;
            StartPosition = FormStartPosition.CenterParent;
            Size = new Size(1240, 780);
            MinimizeBox = false;
            ShowIcon = false;
            ShowInTaskbar = false;
            AutoScaleMode = AutoScaleMode.Font;
            KeyPreview = true;

            view = new ResultsView();
            var toolbar = new ToolStrip { GripStyle = ToolStripGripStyle.Hidden };
            var export = new ToolStripDropDownButton("Export this component");
            export.DropDownItems.Add("Excel workbook (.xlsx)…", null, (s, e) => Export("xlsx"));
            export.DropDownItems.Add("CSV (.csv)…", null, (s, e) => Export("csv"));
            export.DropDownItems.Add("HTML report (.html)…", null, (s, e) => Export("html"));
            var close = new ToolStripButton("Close");
            close.Click += (s, e) => Close();
            toolbar.Items.Add(close);
            toolbar.Items.Add(new ToolStripSeparator());
            toolbar.Items.Add(export);

            Controls.Add(view);
            Controls.Add(toolbar);
            Load += (s, e) => view.Show(result);
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.Escape)
            {
                Close();
                return true;
            }

            return base.ProcessCmdKey(ref msg, keyData);
        }

        private void Export(string extension)
        {
            var filter = extension == "xlsx" ? "Excel workbook (*.xlsx)|*.xlsx" : extension == "csv" ? "CSV file (*.csv)|*.csv" : "HTML report (*.html)|*.html";
            using (var dialog = new SaveFileDialog { Filter = filter, FileName = ReportText.DefaultFileName(result, extension) })
            {
                if (dialog.ShowDialog(this) != DialogResult.OK)
                {
                    return;
                }

                try
                {
                    switch (extension)
                    {
                        case "xlsx":
                            ExcelExporter.Export(result, dialog.FileName, view.ImpactSourceId);
                            break;
                        case "csv":
                            CsvExporter.Export(result, dialog.FileName);
                            break;
                        default:
                            HtmlReportExporter.Export(result, dialog.FileName, view.ImpactSourceId);
                            break;
                    }

                    if (MessageBox.Show(this, "Export saved. Open it now?", Text, MessageBoxButtons.YesNo, MessageBoxIcon.Information) == DialogResult.Yes)
                    {
                        Process.Start(new ProcessStartInfo(dialog.FileName) { UseShellExecute = true });
                    }
                }
                catch (Exception ex)
                {
                    MessageBox.Show(this, "Export failed: " + ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            }
        }
    }
}
