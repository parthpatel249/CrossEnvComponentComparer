using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using CrossEnvComponentComparer.Core.Compare;
using CrossEnvComponentComparer.Core.Diff;
using CrossEnvComponentComparer.Core.Model;

namespace CrossEnvComponentComparer.Core.Export
{
    /// <summary>
    /// Self-contained, printable HTML report for release reviews and change boards. Every value coming from an
    /// environment is HTML-encoded (scripts and labels are data, never markup).
    /// </summary>
    public static class HtmlReportExporter
    {
        private const int ContextLines = 3;
        private const int MaxDiffRows = 600;

        public static void Export(ComparisonResult result, string path, Guid? impactSourceId = null)
        {
            File.WriteAllText(path, Render(result, impactSourceId), new UTF8Encoding(false));
        }

        public static string Render(ComparisonResult result, Guid? impactSourceId = null)
        {
            var a = result.Assessment;
            var sb = new StringBuilder();
            sb.Append("<!doctype html><html lang=\"en\"><head><meta charset=\"utf-8\">");
            sb.Append("<meta name=\"viewport\" content=\"width=device-width, initial-scale=1\">");
            sb.Append("<title>").Append(E("Comparison: " + ReportText.Component(result))).Append("</title>");
            sb.Append("<style>").Append(Css).Append("</style></head><body>");

            sb.Append("<header><h1>").Append(E(ReportText.Component(result))).Append("</h1>");
            sb.Append("<p class=\"meta\">Compared ").Append(E(ReportText.Date(result.StartedOn)))
                .Append(" · ").Append(a.TotalEnvironments).Append(" environment(s) · ")
                .Append(E(result.Options.Describe())).Append("</p></header>");

            var tone = a.Status == OverallStatus.Aligned ? "ok" : a.Status == OverallStatus.Diverged ? (a.Level == DivergenceLevel.High ? "bad" : "warn") : "muted";
            var icon = a.Status == OverallStatus.Aligned ? "✔" : a.Status == OverallStatus.Diverged ? "⚠" : "?";
            sb.Append($"<section class=\"banner {tone}\"><div class=\"icon\" aria-hidden=\"true\">{icon}</div><div>");
            sb.Append("<div class=\"status\">").Append(E(ReportText.Status(a))).Append("</div>");
            sb.Append("<div class=\"headline\">").Append(E(a.Headline)).Append("</div>");
            sb.Append("<p>").Append(E(a.Detail)).Append("</p>");
            if (a.Qualifiers.Count > 0)
            {
                sb.Append("<ul class=\"qualifiers\">");
                foreach (var q in a.Qualifiers)
                {
                    sb.Append("<li>").Append(E(q)).Append("</li>");
                }

                sb.Append("</ul>");
            }

            sb.Append("</div></section>");

            if (result.Groups.Count > 0)
            {
                sb.Append("<h2>Version groups</h2><table><thead><tr><th>Version</th><th>Id</th><th>Environments</th><th>Summary</th><th>Differences from baseline</th></tr></thead><tbody>");
                foreach (var g in result.Groups)
                {
                    sb.Append("<tr><td>").Append(E(g.Title)).Append("</td><td><code>").Append(E(g.VersionId)).Append("</code></td><td>")
                        .Append(E(string.Join(", ", g.Members.Select(m => m.Environment.Name)))).Append("</td><td>").Append(E(g.Summary)).Append("</td><td>")
                        .Append(E(g.IsBaseline ? "(baseline)" : SemanticDiff.Brief(g.DifferencesFromBaseline, 8))).Append("</td></tr>");
                }

                sb.Append("</tbody></table>");
            }

            sb.Append("<h2>Environments</h2><table><thead><tr><th>Environment</th><th>Groups</th><th>State</th><th>Version</th><th>Last modified</th><th>Modified by</th><th>Managed</th><th>Notes</th></tr></thead><tbody>");
            foreach (var r in result.Results)
            {
                sb.Append($"<tr class=\"state-{r.State.ToString().ToLowerInvariant()}\"><td>").Append(E(r.Environment.Name))
                    .Append("<div class=\"url\">").Append(E(r.Environment.Url)).Append("</div></td><td>")
                    .Append(E(string.Join(", ", r.Environment.Groups))).Append("</td><td>").Append(E(EnvironmentResult.Describe(r.State)))
                    .Append("</td><td>").Append(E(ReportText.Version(result, r))).Append("</td><td>").Append(E(ReportText.Date(r.Definition?.Audit?.ModifiedOn)))
                    .Append("</td><td>").Append(E(ReportText.ModifiedBy(r))).Append("</td><td>").Append(E(ReportText.Managed(r.Definition?.Audit?.IsManaged)))
                    .Append("</td><td>").Append(E(ReportText.Notes(r))).Append("</td></tr>");
            }

            sb.Append("</tbody></table>");

            var baseline = result.Baseline;
            foreach (var g in result.Groups.Where(g => !g.IsBaseline))
            {
                sb.Append("<h2>").Append(E($"{g.Title} vs {baseline.Title}")).Append("</h2>");
                sb.Append("<p class=\"meta\">").Append(E(string.Join(", ", g.Members.Select(m => m.Environment.Name)))).Append("</p>");
                if (g.DifferencesFromBaseline.Count > 0)
                {
                    sb.Append("<ul class=\"diffs\">");
                    foreach (var d in g.DifferencesFromBaseline)
                    {
                        sb.Append($"<li class=\"{d.Change.ToString().ToLowerInvariant()}\">").Append(E(d.Describe())).Append("</li>");
                    }

                    sb.Append("</ul>");
                }

                AppendSideBySide(sb, baseline, g);
            }

            if (impactSourceId.HasValue)
            {
                var source = result.Results.First(r => r.Environment.Id == impactSourceId.Value);
                sb.Append("<h2>").Append(E("Deployment impact from " + source.Environment.Name)).Append("</h2>");
                sb.Append("<table><thead><tr><th>Target</th><th>Outcome</th><th>Summary</th></tr></thead><tbody>");
                foreach (var row in DeploymentImpactAnalyzer.Analyze(result, impactSourceId.Value))
                {
                    sb.Append($"<tr class=\"{(row.MayOverwriteLocalChanges ? "risk" : string.Empty)}\"><td>").Append(E(row.Target.Environment.Name))
                        .Append("</td><td>").Append(E(ImpactRow.Describe(row.Outcome))).Append("</td><td>").Append(E(row.Summary)).Append("</td></tr>");
                }

                sb.Append("</tbody></table>");
            }

            sb.Append("<footer>Generated by Cross-Environment Component Comparer for XrmToolBox. Read-only: no environment was changed.</footer>");
            sb.Append("</body></html>");
            return sb.ToString();
        }

        private static void AppendSideBySide(StringBuilder sb, VersionGroup left, VersionGroup right)
        {
            var l = left.Representative;
            var r = right.Representative;
            var diff = LineDiff.Compare(l.DisplayText, r.DisplayText, l.LineKey ?? r.LineKey);
            if (!diff.HasChanges)
            {
                return;
            }

            var keep = new bool[diff.Rows.Count];
            for (var i = 0; i < diff.Rows.Count; i++)
            {
                if (diff.Rows[i].Kind == DiffRowKind.Same)
                {
                    continue;
                }

                for (var j = Math.Max(0, i - ContextLines); j <= Math.Min(diff.Rows.Count - 1, i + ContextLines); j++)
                {
                    keep[j] = true;
                }
            }

            sb.Append("<details><summary>").Append(E($"Line differences ({diff.Added} added, {diff.Removed} removed, {diff.Modified} modified)"))
                .Append("</summary><table class=\"sbs\"><thead><tr><th></th><th>#</th><th>")
                .Append(E($"Version {left.Label}")).Append("</th><th>#</th><th>").Append(E($"Version {right.Label}")).Append("</th></tr></thead><tbody>");
            var written = 0;
            var gap = false;
            for (var i = 0; i < diff.Rows.Count; i++)
            {
                if (!keep[i])
                {
                    gap = true;
                    continue;
                }

                if (gap)
                {
                    sb.Append("<tr class=\"gap\"><td colspan=\"5\">…</td></tr>");
                    gap = false;
                }

                if (++written > MaxDiffRows)
                {
                    sb.Append("<tr class=\"gap\"><td colspan=\"5\">More differences not shown. Use the side-by-side view in the tool.</td></tr>");
                    break;
                }

                var row = diff.Rows[i];
                var marker = row.Kind == DiffRowKind.Added ? "+" : row.Kind == DiffRowKind.Removed ? "−" : row.Kind == DiffRowKind.Modified ? "~" : string.Empty;
                sb.Append($"<tr class=\"{row.Kind.ToString().ToLowerInvariant()}\"><td class=\"mark\">{marker}</td><td class=\"ln\">{row.LeftLine}</td><td><pre>")
                    .Append(E(row.LeftText)).Append($"</pre></td><td class=\"ln\">{row.RightLine}</td><td><pre>").Append(E(row.RightText)).Append("</pre></td></tr>");
            }

            sb.Append("</tbody></table></details>");
        }

        private static string E(string value)
        {
            return WebUtility.HtmlEncode(value ?? string.Empty);
        }

        private const string Css = @"
:root{--bg:#fff;--fg:#1b1b1b;--muted:#5f6368;--line:#d9dde3;--ok:#107c10;--ok-bg:#dff6dd;--warn:#8a6d00;--warn-bg:#fff4ce;--bad:#a4262c;--bad-bg:#fde7e9;--muted-bg:#f3f2f1;--add:#e3f6e3;--del:#fde2e1;--mod:#fff4ce}
*{box-sizing:border-box}body{margin:0 auto;max-width:1200px;padding:24px 16px;font:14px/1.5 'Segoe UI',system-ui,sans-serif;color:var(--fg);background:var(--bg)}
h1{font-size:22px;margin:0 0 4px}h2{font-size:17px;margin:28px 0 8px;border-bottom:1px solid var(--line);padding-bottom:4px}
.meta{color:var(--muted);margin:0 0 8px}.url{color:var(--muted);font-size:12px;word-break:break-all}
.banner{display:flex;gap:14px;padding:14px 16px;border-radius:8px;border-left:6px solid;margin:16px 0}
.banner .icon{font-size:26px;line-height:1}.banner .status{font-weight:700;text-transform:uppercase;letter-spacing:.04em;font-size:12px}
.banner .headline{font-weight:600;font-size:16px}.banner p{margin:4px 0}
.ok{background:var(--ok-bg);border-color:var(--ok)}.warn{background:var(--warn-bg);border-color:var(--warn)}.bad{background:var(--bad-bg);border-color:var(--bad)}.muted{background:var(--muted-bg);border-color:var(--muted)}
table{border-collapse:collapse;width:100%;margin:6px 0 12px}th,td{border:1px solid var(--line);padding:5px 8px;text-align:left;vertical-align:top}
th{background:#f5f7fa;font-weight:600}code{font-family:Consolas,monospace}
tr.state-notfound td{background:#f3f2f1}tr.state-noaccess td,tr.state-unreachable td,tr.state-signinrequired td,tr.state-error td{background:var(--bad-bg)}
tr.risk td{background:var(--warn-bg)}ul.diffs{margin:4px 0 8px;padding-left:20px}ul.diffs li.added{color:var(--ok)}ul.diffs li.removed{color:var(--bad)}
details{margin:6px 0 16px}summary{cursor:pointer;color:#0b5cad}
table.sbs{font:12px Consolas,monospace;table-layout:fixed}table.sbs td{padding:1px 6px}table.sbs pre{margin:0;white-space:pre-wrap;word-break:break-all;font:inherit}
table.sbs .ln{width:48px;color:var(--muted);text-align:right}table.sbs .mark{width:22px;text-align:center;font-weight:700}
tr.added td{background:var(--add)}tr.removed td{background:var(--del)}tr.modified td{background:var(--mod)}tr.gap td{color:var(--muted);text-align:center;background:#fafafa}
footer{margin-top:32px;color:var(--muted);font-size:12px}
@media print{details{display:block}details>summary{display:none}body{padding:0}}";
    }
}
