using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using CrossEnvComponentComparer.Core.Batch;
using CrossEnvComponentComparer.Core.Compare;
using CrossEnvComponentComparer.Core.Model;

namespace CrossEnvComponentComparer.Core.Export
{
    public enum MatrixCellKind
    {
        Baseline,
        Other,
        Missing,
        Error,
    }

    public sealed class MatrixCell
    {
        public MatrixCellKind Kind { get; internal set; }

        /// <summary>Short text for the on-screen grid ("A", "—", "✖").</summary>
        public string Short { get; internal set; }

        /// <summary>Text for exports ("A ✓ baseline", "Not found", "No access").</summary>
        public string Text { get; internal set; }

        public string Tooltip { get; internal set; }
    }

    /// <summary>Component × environment matrix: which version each environment has.</summary>
    public static class BatchMatrix
    {
        public static MatrixCell Cell(BatchItemResult item, EnvironmentRef environment)
        {
            if (item.Result == null)
            {
                return new MatrixCell
                {
                    Kind = MatrixCellKind.Error,
                    Short = item.Status == BatchItemStatus.Cancelled ? "–" : "✖",
                    Text = item.StatusText,
                    Tooltip = item.Error ?? item.StatusText,
                };
            }

            var r = item.Result.Results.FirstOrDefault(x => x.Environment.Id == environment.Id);
            if (r == null)
            {
                return new MatrixCell { Kind = MatrixCellKind.Missing, Short = "", Text = "", Tooltip = "Not part of this comparison" };
            }

            switch (r.State)
            {
                case ResultState.Found:
                    var group = item.Result.GroupOf(r);
                    var modified = r.Definition.Audit.Available
                        ? $"\nModified {ReportText.Date(r.Definition.Audit.ModifiedOn)} by {r.Definition.Audit.ModifiedBy}"
                        : string.Empty;
                    return new MatrixCell
                    {
                        Kind = group.IsBaseline ? MatrixCellKind.Baseline : MatrixCellKind.Other,
                        Short = group.Label + (group.IsBaseline ? " ✓" : string.Empty),
                        Text = group.Label + (group.IsBaseline ? " (baseline)" : string.Empty),
                        Tooltip = $"Version {group.Label} · {group.VersionId}{(group.IsBaseline ? " (baseline)" : string.Empty)}{modified}",
                    };
                case ResultState.NotFound:
                case ResultState.Cancelled:
                    return new MatrixCell { Kind = MatrixCellKind.Missing, Short = "—", Text = EnvironmentResult.Describe(r.State), Tooltip = r.Message };
                default:
                    return new MatrixCell
                    {
                        Kind = MatrixCellKind.Error,
                        Short = "✖",
                        Text = EnvironmentResult.Describe(r.State),
                        Tooltip = $"{EnvironmentResult.Describe(r.State)}: {r.Message}",
                    };
            }
        }

        public static string Differences(BatchItemResult item, int maxParts = 6)
        {
            if (item.Result == null)
            {
                return item.Error ?? string.Empty;
            }

            return string.Join(" | ", item.Result.Groups.Where(g => !g.IsBaseline)
                .Select(g => $"{g.Label}: {SemanticDiff.Brief(g.DifferencesFromBaseline, maxParts)}"));
        }

        public static string BatchStatus(BatchResult batch)
        {
            switch (batch.OverallStatus)
            {
                case OverallStatus.Aligned:
                    return "Aligned";
                case OverallStatus.Diverged:
                    return "Diverged";
                default:
                    return "No data";
            }
        }

        public static string DefaultFileName(BatchResult batch, string extension)
        {
            return $"Batch_{batch.Items.Count}-components_{DateTime.Now:yyyyMMdd-HHmm}.{extension.TrimStart('.')}";
        }
    }

    public static class BatchExcelExporter
    {
        public static void Export(BatchResult batch, string path)
        {
            var xlsx = new XlsxWriter();
            var summary = xlsx.AddSheet("Summary", new[] { "Item", "Value" }, 28, 110);
            summary.KeyValue = true;
            summary.AddRow("Compared on", ReportText.Date(batch.StartedOn))
                .AddRow("Duration", $"{batch.Duration.TotalSeconds:0.0} s")
                .AddRow("Assessment", BatchMatrix.BatchStatus(batch))
                .AddRow("Headline", batch.Headline)
                .AddRow("Details", string.Join("; ", batch.Qualifiers))
                .AddRow("Components", batch.Items.Count)
                .AddRow("Aligned", batch.Count(BatchItemStatus.Aligned))
                .AddRow("Diverged", batch.Count(BatchItemStatus.Diverged))
                .AddRow("Not found anywhere", batch.Count(BatchItemStatus.NotFound))
                .AddRow("Could not be checked / failed", batch.Count(BatchItemStatus.NoData) + batch.Count(BatchItemStatus.Failed))
                .AddRow("Environments", string.Join(", ", batch.Environments.Select(e => e.Name)))
                .AddRow("Normalization", batch.Options.Describe())
                .AddRow("Tool", "Cross-Environment Component Comparer for XrmToolBox (read-only)");

            var components = xlsx.AddSheet("Components",
                new[] { "#", "Component", "Type", "You typed", "Assessment", "Versions", "Found", "Missing", "Not verified", "Different in", "Missing in", "Not verified in", "Differences" },
                5, 36, 26, 30, 18, 9, 8, 8, 11, 34, 30, 30, 70);
            foreach (var i in batch.Items)
            {
                var a = i.Result?.Assessment;
                components.AddRow(i.Item.Number, i.Item.Label, i.Item.Description, i.Item.Input, i.StatusText,
                    a?.VersionCount, a?.FoundCount, a?.MissingCount, a?.UnverifiedCount,
                    string.Join(", ", i.DifferentIn), string.Join(", ", i.MissingIn), string.Join(", ", i.NotVerifiedIn), BatchMatrix.Differences(i));
            }

            var headers = new List<string> { "Component", "Type" };
            headers.AddRange(batch.Environments.Select(e => e.Name));
            var widths = new List<double> { 36, 26 };
            widths.AddRange(batch.Environments.Select(e => 18.0));
            var matrix = xlsx.AddSheet("Matrix", headers, widths.ToArray());
            foreach (var i in batch.Items)
            {
                var row = new List<object> { i.Item.Label, i.Item.Description };
                row.AddRange(batch.Environments.Select(e => (object)BatchMatrix.Cell(i, e).Text));
                matrix.AddRow(row.ToArray());
            }

            var environments = xlsx.AddSheet("Environments",
                new[] { "Component", "Type", "Environment", "Groups", "State", "Version", "Baseline", "Last modified", "Modified by", "Managed", "Notes" },
                32, 24, 24, 16, 14, 16, 10, 18, 22, 12, 70);
            foreach (var i in batch.Items.Where(i => i.Result != null))
            {
                foreach (var r in i.Result.Results)
                {
                    var group = i.Result.GroupOf(r);
                    environments.AddRow(i.Item.Label, i.Item.Description, r.Environment.Name, string.Join(", ", r.Environment.Groups),
                        EnvironmentResult.Describe(r.State), ReportText.Version(i.Result, r), group?.IsBaseline == true ? "Yes" : string.Empty,
                        ReportText.Date(r.Definition?.Audit?.ModifiedOn), ReportText.ModifiedBy(r), ReportText.Managed(r.Definition?.Audit?.IsManaged),
                        ReportText.Notes(r));
                }
            }

            var differences = xlsx.AddSheet("Differences",
                new[] { "Component", "Type", "Version", "Environments", "Change", "Kind", "Item", "Baseline value", "This version's value" },
                32, 24, 9, 34, 10, 18, 40, 45, 45);
            foreach (var i in batch.Items.Where(i => i.Result != null))
            {
                foreach (var g in i.Result.Groups.Where(g => !g.IsBaseline))
                {
                    foreach (var d in g.DifferencesFromBaseline)
                    {
                        differences.AddRow(i.Item.Label, i.Item.Description, g.Label, string.Join(", ", g.Members.Select(m => m.Environment.Name)),
                            d.Change.ToString(), d.Kind, d.Name, d.Before, d.After);
                    }
                }
            }

            if (batch.NotDetected.Count > 0)
            {
                var missing = xlsx.AddSheet("Not recognised", new[] { "You typed", "Why" }, 40, 110);
                foreach (var d in batch.NotDetected)
                {
                    missing.AddRow(d.Token.Raw, d.Message);
                }
            }

            xlsx.Save(path);
        }
    }

    public static class BatchCsvExporter
    {
        /// <summary>Writes the detailed file (one row per component and environment) plus _summary and _differences files.</summary>
        public static IReadOnlyList<string> Export(BatchResult batch, string path)
        {
            var written = new List<string>();
            var detail = new StringBuilder();
            CsvExporter.Line(detail, "Component", "Type", "You typed", "Assessment", "Environment", "URL", "Groups", "State", "Version", "Baseline",
                "Last modified", "Modified by", "Managed", "Notes");
            foreach (var i in batch.Items)
            {
                if (i.Result == null)
                {
                    CsvExporter.Line(detail, i.Item.Label, i.Item.Description, i.Item.Input, i.StatusText, "", "", "", "", "", "", "", "", "", i.Error);
                    continue;
                }

                foreach (var r in i.Result.Results)
                {
                    var group = i.Result.GroupOf(r);
                    CsvExporter.Line(detail, i.Item.Label, i.Item.Description, i.Item.Input, i.StatusText, r.Environment.Name, r.Environment.Url,
                        string.Join(", ", r.Environment.Groups), EnvironmentResult.Describe(r.State), group?.Label, group?.IsBaseline == true ? "Yes" : string.Empty,
                        ReportText.Date(r.Definition?.Audit?.ModifiedOn), ReportText.ModifiedBy(r), ReportText.Managed(r.Definition?.Audit?.IsManaged), ReportText.Notes(r));
                }
            }

            File.WriteAllText(path, detail.ToString(), new UTF8Encoding(true));
            written.Add(path);

            var summary = new StringBuilder();
            CsvExporter.Line(summary, "#", "Component", "Type", "You typed", "Assessment", "Versions", "Different in", "Missing in", "Not verified in", "Differences");
            foreach (var i in batch.Items)
            {
                CsvExporter.Line(summary, i.Item.Number, i.Item.Label, i.Item.Description, i.Item.Input, i.StatusText, i.Result?.Assessment.VersionCount,
                    string.Join(", ", i.DifferentIn), string.Join(", ", i.MissingIn), string.Join(", ", i.NotVerifiedIn), BatchMatrix.Differences(i));
            }

            foreach (var d in batch.NotDetected)
            {
                CsvExporter.Line(summary, "", d.Token.Raw, "", d.Token.Raw, "Not recognised", "", "", "", "", d.Message);
            }

            var summaryPath = Sibling(path, "_summary");
            File.WriteAllText(summaryPath, summary.ToString(), new UTF8Encoding(true));
            written.Add(summaryPath);

            var differences = new StringBuilder();
            CsvExporter.Line(differences, "Component", "Type", "Version", "Environments", "Change", "Kind", "Item", "Baseline value", "This version's value");
            var any = false;
            foreach (var i in batch.Items.Where(i => i.Result != null))
            {
                foreach (var g in i.Result.Groups.Where(g => !g.IsBaseline))
                {
                    foreach (var d in g.DifferencesFromBaseline)
                    {
                        any = true;
                        CsvExporter.Line(differences, i.Item.Label, i.Item.Description, g.Label, string.Join(", ", g.Members.Select(m => m.Environment.Name)),
                            d.Change, d.Kind, d.Name, d.Before, d.After);
                    }
                }
            }

            if (any)
            {
                var differencesPath = Sibling(path, "_differences");
                File.WriteAllText(differencesPath, differences.ToString(), new UTF8Encoding(true));
                written.Add(differencesPath);
            }

            return written;
        }

        private static string Sibling(string path, string suffix)
        {
            return Path.Combine(Path.GetDirectoryName(path) ?? string.Empty, Path.GetFileNameWithoutExtension(path) + suffix + Path.GetExtension(path));
        }
    }

    public static class BatchHtmlExporter
    {
        public static void Export(BatchResult batch, string path)
        {
            File.WriteAllText(path, Render(batch), new UTF8Encoding(false));
        }

        public static string Render(BatchResult batch)
        {
            string E(string s) => HtmlReportExporter.E(s);
            var sb = new StringBuilder();
            HtmlReportExporter.Open(sb, $"Batch comparison: {batch.Items.Count} components");
            sb.Append("<header><h1>").Append(E($"Batch comparison: {batch.Items.Count} components")).Append("</h1>");
            sb.Append("<p class=\"meta\">Compared ").Append(E(ReportText.Date(batch.StartedOn))).Append(" · ")
                .Append(E(string.Join(", ", batch.Environments.Select(e => e.Name)))).Append(" · ").Append(E(batch.Options.Describe())).Append("</p></header>");

            var tone = batch.OverallStatus == OverallStatus.Aligned ? "ok" : batch.OverallStatus == OverallStatus.Diverged ? (batch.AnyHighDivergence ? "bad" : "warn") : "muted";
            HtmlReportExporter.AppendBanner(sb, tone, HtmlReportExporter.Icon(batch.OverallStatus), BatchMatrix.BatchStatus(batch), batch.Headline,
                batch.OverallStatus == OverallStatus.Diverged
                    ? "Some components differ between environments. Deploying them may overwrite environment-specific changes. Review each one below."
                    : string.Empty,
                batch.Qualifiers);

            sb.Append("<h2>Components</h2><table><thead><tr><th>#</th><th>Component</th><th>Type</th><th>Assessment</th><th>Different in</th><th>Missing in</th><th>Differences</th></tr></thead><tbody>");
            foreach (var i in batch.Items)
            {
                var css = i.Status == BatchItemStatus.Aligned ? "" : i.Status == BatchItemStatus.Diverged ? "risk" : "state-notfound";
                sb.Append($"<tr class=\"{css}\"><td>{i.Item.Number}</td><td><a href=\"#c{i.Item.Number}\">").Append(E(i.Item.Label)).Append("</a></td><td>")
                    .Append(E(i.Item.Description)).Append("</td><td>").Append(E(i.StatusText)).Append("</td><td>").Append(E(string.Join(", ", i.DifferentIn)))
                    .Append("</td><td>").Append(E(string.Join(", ", i.MissingIn))).Append("</td><td>").Append(E(BatchMatrix.Differences(i))).Append("</td></tr>");
            }

            sb.Append("</tbody></table>");

            sb.Append("<h2>Environment matrix</h2><p class=\"meta\">Same letter = same version. ✓ = baseline (majority). — = not found. ✖ = could not be read.</p>");
            sb.Append("<table class=\"matrix\"><thead><tr><th>Component</th>");
            foreach (var e in batch.Environments)
            {
                sb.Append("<th>").Append(E(e.Name)).Append("</th>");
            }

            sb.Append("</tr></thead><tbody>");
            foreach (var i in batch.Items)
            {
                sb.Append("<tr><td>").Append(E(i.Item.Label)).Append("<div class=\"url\">").Append(E(i.Item.Description)).Append("</div></td>");
                foreach (var e in batch.Environments)
                {
                    var cell = BatchMatrix.Cell(i, e);
                    var css = cell.Kind == MatrixCellKind.Baseline ? "c-base" : cell.Kind == MatrixCellKind.Other ? "c-other" : cell.Kind == MatrixCellKind.Missing ? "c-missing" : "c-error";
                    sb.Append($"<td class=\"cell {css}\" title=\"").Append(E(cell.Tooltip)).Append("\">").Append(E(cell.Short)).Append("</td>");
                }

                sb.Append("</tr>");
            }

            sb.Append("</tbody></table>");

            if (batch.NotDetected.Count > 0)
            {
                sb.Append("<h2>Not recognised</h2><ul>");
                foreach (var d in batch.NotDetected)
                {
                    sb.Append("<li><strong>").Append(E(d.Token.Raw)).Append("</strong>: ").Append(E(d.Message)).Append("</li>");
                }

                sb.Append("</ul>");
            }

            foreach (var i in batch.Items)
            {
                sb.Append($"<section class=\"component\" id=\"c{i.Item.Number}\"><h2>").Append(E($"{i.Item.Number}. {i.Item.Label}")).Append("</h2>");
                sb.Append("<p class=\"meta\">").Append(E($"{i.Item.Description} · you typed: {i.Item.Input}")).Append("</p>");
                if (i.Result == null)
                {
                    sb.Append("<p>").Append(E(i.StatusText + (i.Error == null ? string.Empty : ": " + i.Error))).Append("</p>");
                }
                else
                {
                    HtmlReportExporter.AppendComparison(sb, i.Result, null, 3, 200);
                }

                sb.Append("</section>");
            }

            HtmlReportExporter.Close(sb);
            return sb.ToString();
        }
    }
}
