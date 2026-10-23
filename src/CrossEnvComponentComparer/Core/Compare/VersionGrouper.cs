using System;
using System.Collections.Generic;
using System.Linq;
using CrossEnvComponentComparer.Core.Diff;
using CrossEnvComponentComparer.Core.Model;

namespace CrossEnvComponentComparer.Core.Compare
{
    /// <summary>Groups environments that hold the identical (normalized) version of a component.</summary>
    public static class VersionGrouper
    {
        public static IReadOnlyList<VersionGroup> Group(IEnumerable<EnvironmentResult> results, Guid? referenceEnvironmentId = null)
        {
            var found = results.Where(r => r.State == ResultState.Found && r.Definition != null).ToList();
            var groups = found
                .GroupBy(r => r.Definition.Hash)
                .Select(g =>
                {
                    var group = new VersionGroup { Hash = g.Key, VersionId = VersionHasher.ShortId(g.Key) };
                    group.Members.AddRange(g.OrderBy(r => r.Environment.Name, StringComparer.CurrentCultureIgnoreCase));
                    return group;
                })
                .OrderByDescending(g => g.Members.Count)
                .ThenByDescending(g => referenceEnvironmentId.HasValue && g.Members.Any(m => m.Environment.Id == referenceEnvironmentId.Value))
                .ThenBy(g => g.Members[0].Environment.Name, StringComparer.CurrentCultureIgnoreCase)
                .ToList();

            if (groups.Count == 0)
            {
                return groups;
            }

            for (var i = 0; i < groups.Count; i++)
            {
                groups[i].Label = LabelFor(i);
            }

            var largest = groups[0].Members.Count;
            if (groups.Count(g => g.Members.Count == largest) == 1)
            {
                groups[0].IsMajority = true;
            }

            var baseline = referenceEnvironmentId.HasValue
                ? groups.FirstOrDefault(g => g.Members.Any(m => m.Environment.Id == referenceEnvironmentId.Value))
                : null;
            baseline = baseline ?? groups[0];
            baseline.IsBaseline = true;

            foreach (var group in groups)
            {
                group.Summary = SemanticDiff.Summarize(group.Representative.Items);
                if (group == baseline)
                {
                    continue;
                }

                group.DifferencesFromBaseline = SemanticDiff.Compare(baseline.Representative.Items, group.Representative.Items);
                group.ChangedLinesFromBaseline = LineDiff.Compare(
                    baseline.Representative.Canonical,
                    group.Representative.Canonical).ChangedLines;
            }

            return groups;
        }

        public static string LabelFor(int index)
        {
            var label = string.Empty;
            index++;
            while (index > 0)
            {
                index--;
                label = (char)('A' + (index % 26)) + label;
                index /= 26;
            }

            return label;
        }
    }
}
