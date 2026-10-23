using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using CrossEnvComponentComparer.Core.Compare;
using CrossEnvComponentComparer.Core.Model;

namespace CrossEnvComponentComparer.Core.Export
{
    /// <summary>Excel workbook: Summary, Environments, Versions, Differences and (optionally) Deployment impact.</summary>
    public static class ExcelExporter
    {
        public static void Export(ComparisonResult result, string path, Guid? impactSourceId = null)
        {
            var xlsx = new XlsxWriter();
            var a = result.Assessment;

            var summary = xlsx.AddSheet("Summary", new[] { "Item", "Value" }, 28, 110);
            summary.KeyValue = true;
            summary.AddRow("Component", ReportText.Component(result))
                .AddRow("Compared on", ReportText.Date(result.StartedOn))
                .AddRow("Duration", $"{result.Duration.TotalSeconds:0.0} s")
                .AddRow("Assessment", ReportText.Status(a))
                .AddRow("Headline", a.Headline)
                .AddRow("Detail", a.Detail)
                .AddRow("Qualifiers", string.Join("; ", a.Qualifiers))
                .AddRow("Environments", a.TotalEnvironments)
                .AddRow("Found", a.FoundCount)
                .AddRow("Missing", a.MissingCount)
                .AddRow("Could not verify", a.UnverifiedCount)
                .AddRow("Versions", a.VersionCount)
                .AddRow("Normalization", result.Options.Describe())
                .AddRow("Tool", "Cross-Environment Component Comparer for XrmToolBox (read-only)");

            var envs = xlsx.AddSheet("Environments",
                new[] { "Environment", "URL", "Groups", "State", "Version", "Baseline", "Last modified", "Modified by", "Managed", "Duration (s)", "Notes" },
                26, 40, 18, 14, 16, 10, 18, 22, 12, 12, 80);
            foreach (var r in result.Results)
            {
                var group = result.GroupOf(r);
                envs.AddRow(r.Environment.Name, r.Environment.Url, string.Join(", ", r.Environment.Groups), EnvironmentResult.Describe(r.State),
                    ReportText.Version(result, r), group?.IsBaseline == true ? "Yes" : string.Empty,
                    ReportText.Date(r.Definition?.Audit?.ModifiedOn), ReportText.ModifiedBy(r), ReportText.Managed(r.Definition?.Audit?.IsManaged),
                    Math.Round(r.Duration.TotalSeconds, 1), ReportText.Notes(r));
            }

            var versions = xlsx.AddSheet("Versions",
                new[] { "Version", "Version id", "Environments", "Count", "Summary", "Differences from baseline", "Changed lines" },
                22, 12, 50, 8, 50, 60, 14);
            foreach (var g in result.Groups)
            {
                versions.AddRow(g.Title, g.VersionId, string.Join(", ", g.Members.Select(m => m.Environment.Name)), g.Members.Count, g.Summary,
                    g.IsBaseline ? "(baseline)" : SemanticDiff.Brief(g.DifferencesFromBaseline, 20), g.IsBaseline ? (object)null : g.ChangedLinesFromBaseline);
            }

            var diffs = xlsx.AddSheet("Differences",
                new[] { "Version", "Environments", "Change", "Kind", "Item", "Baseline value", "This version's value" },
                12, 40, 10, 18, 40, 50, 50);
            foreach (var g in result.Groups.Where(g => !g.IsBaseline))
            {
                foreach (var d in g.DifferencesFromBaseline)
                {
                    diffs.AddRow(g.Label, string.Join(", ", g.Members.Select(m => m.Environment.Name)), d.Change.ToString(), d.Kind, d.Name, d.Before, d.After);
                }
            }

            if (impactSourceId.HasValue)
            {
                var source = result.Results.First(r => r.Environment.Id == impactSourceId.Value);
                var impact = xlsx.AddSheet("Deployment impact",
                    new[] { "Source", "Target", "Outcome", "May overwrite local changes", "Summary", "Changes" },
                    20, 24, 16, 14, 70, 80);
                foreach (var row in DeploymentImpactAnalyzer.Analyze(result, impactSourceId.Value))
                {
                    impact.AddRow(source.Environment.Name, row.Target.Environment.Name, ImpactRow.Describe(row.Outcome),
                        row.MayOverwriteLocalChanges ? "Yes" : string.Empty, row.Summary,
                        string.Join("\n", row.Changes.Select(c => c.Describe())));
                }
            }

            xlsx.Save(path);
        }
    }

    /// <summary>CSV: one row per environment, plus a second file with the differences.</summary>
    public static class CsvExporter
    {
        public static IReadOnlyList<string> Export(ComparisonResult result, string path)
        {
            var sb = new StringBuilder();
            Line(sb, "Component", "Environment", "URL", "Groups", "State", "Version", "Version id", "Baseline", "Assessment",
                "Last modified", "Modified by", "Managed", "Notes");
            foreach (var r in result.Results)
            {
                var group = result.GroupOf(r);
                Line(sb, ReportText.Component(result), r.Environment.Name, r.Environment.Url, string.Join(", ", r.Environment.Groups),
                    EnvironmentResult.Describe(r.State), group?.Label, group?.VersionId, group?.IsBaseline == true ? "Yes" : string.Empty,
                    ReportText.Status(result.Assessment), ReportText.Date(r.Definition?.Audit?.ModifiedOn), ReportText.ModifiedBy(r),
                    ReportText.Managed(r.Definition?.Audit?.IsManaged), ReportText.Notes(r));
            }

            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(true));
            var written = new List<string> { path };

            var differences = result.Groups.Where(g => !g.IsBaseline).SelectMany(g => g.DifferencesFromBaseline.Select(d => new { g, d })).ToList();
            if (differences.Count > 0)
            {
                var diffPath = Path.Combine(Path.GetDirectoryName(path) ?? string.Empty,
                    Path.GetFileNameWithoutExtension(path) + "_differences" + Path.GetExtension(path));
                var ds = new StringBuilder();
                Line(ds, "Version", "Environments", "Change", "Kind", "Item", "Baseline value", "This version's value");
                foreach (var x in differences)
                {
                    Line(ds, x.g.Label, string.Join(", ", x.g.Members.Select(m => m.Environment.Name)), x.d.Change.ToString(), x.d.Kind, x.d.Name, x.d.Before, x.d.After);
                }

                File.WriteAllText(diffPath, ds.ToString(), new UTF8Encoding(true));
                written.Add(diffPath);
            }

            return written;
        }

        internal static void Line(StringBuilder sb, params object[] values)
        {
            sb.Append(string.Join(",", values.Select(v => Escape(Convert.ToString(v)))));
            sb.Append("\r\n");
        }

        /// <summary>RFC 4180 quoting, and a leading apostrophe for values a spreadsheet would treat as a formula.</summary>
        internal static string Escape(string value)
        {
            value = value ?? string.Empty;
            if (value.Length > 0 && "=+-@\t\r".IndexOf(value[0]) >= 0)
            {
                value = "'" + value;
            }

            if (value.IndexOfAny(new[] { ',', '"', '\r', '\n' }) >= 0)
            {
                value = "\"" + value.Replace("\"", "\"\"") + "\"";
            }

            return value;
        }
    }
}
