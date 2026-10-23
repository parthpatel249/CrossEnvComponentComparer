using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using CrossEnvComponentComparer.Core.Model;

namespace CrossEnvComponentComparer.Core.Export
{
    /// <summary>Shared wording and formatting for the grid, exports and reports.</summary>
    public static class ReportText
    {
        public static string Component(ComparisonResult result)
        {
            return $"{result.ComponentTypeName}: {result.Query.Describe()}";
        }

        public static string Status(Assessment a)
        {
            switch (a.Status)
            {
                case OverallStatus.Aligned:
                    return "Aligned";
                case OverallStatus.Diverged:
                    return $"Diverged ({a.Level})";
                case OverallStatus.NotFoundAnywhere:
                    return "Not found";
                default:
                    return "No data";
            }
        }

        public static string Date(DateTime? utc)
        {
            return utc.HasValue ? utc.Value.ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) : string.Empty;
        }

        public static string Managed(bool? managed)
        {
            return managed == null ? string.Empty : managed.Value ? "Managed" : "Unmanaged";
        }

        public static string Version(ComparisonResult result, EnvironmentResult r)
        {
            var group = result.GroupOf(r);
            return group == null ? EnvironmentResult.Describe(r.State) : $"{group.Label} ({group.VersionId})";
        }

        public static string ModifiedBy(EnvironmentResult r)
        {
            var audit = r.Definition?.Audit;
            if (audit == null)
            {
                return string.Empty;
            }

            return audit.Available ? audit.ModifiedBy ?? string.Empty : "n/a";
        }

        public static string Notes(EnvironmentResult r)
        {
            var parts = new[] { r.Message, r.Guidance }.Where(p => !string.IsNullOrWhiteSpace(p));
            return string.Join(" ", parts);
        }

        public static string DefaultFileName(ComparisonResult result, string extension)
        {
            var name = $"{result.Query.Type}_{result.Query.Describe()}_{DateTime.Now:yyyyMMdd-HHmm}";
            var invalid = Path.GetInvalidFileNameChars().Concat(new[] { '›', ' ' }).ToArray();
            var sb = new StringBuilder();
            foreach (var c in name)
            {
                sb.Append(invalid.Contains(c) ? '-' : c);
            }

            var clean = sb.ToString();
            while (clean.Contains("--"))
            {
                clean = clean.Replace("--", "-");
            }

            return clean.Trim('-') + "." + extension.TrimStart('.');
        }
    }
}
