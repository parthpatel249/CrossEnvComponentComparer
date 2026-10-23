using System;
using System.Collections.Generic;
using System.Linq;
using CrossEnvComponentComparer.Core.Model;

namespace CrossEnvComponentComparer.Core.Compare
{
    /// <summary>Compares the meaningful parts (items) of two versions of a component.</summary>
    public static class SemanticDiff
    {
        /// <summary>Differences of <paramref name="other"/> relative to <paramref name="baseline"/>.</summary>
        public static IReadOnlyList<Difference> Compare(IReadOnlyList<ComponentItem> baseline, IReadOnlyList<ComponentItem> other)
        {
            baseline = baseline ?? new List<ComponentItem>();
            other = other ?? new List<ComponentItem>();
            var comparer = StringComparer.OrdinalIgnoreCase;
            var before = Index(baseline);
            var after = Index(other);

            var kindOrder = baseline.Concat(other).Select(i => i.Kind).Distinct(comparer).ToList();
            var result = new List<Difference>();
            foreach (var kind in kindOrder)
            {
                foreach (var item in other.Where(i => comparer.Equals(i.Kind, kind)))
                {
                    if (!before.TryGetValue(Key(item), out var old))
                    {
                        result.Add(new Difference(ChangeKind.Added, item.Kind, item.Key, item.Label, null, item.Value, item.OpaqueValue));
                    }
                    else if (!string.Equals(old.Value, item.Value, StringComparison.Ordinal))
                    {
                        result.Add(new Difference(ChangeKind.Changed, item.Kind, item.Key, item.Label ?? old.Label, old.Value, item.Value,
                            item.OpaqueValue || old.OpaqueValue));
                    }
                }

                foreach (var item in baseline.Where(i => comparer.Equals(i.Kind, kind)))
                {
                    if (!after.ContainsKey(Key(item)))
                    {
                        result.Add(new Difference(ChangeKind.Removed, item.Kind, item.Key, item.Label, item.Value, null, item.OpaqueValue));
                    }
                }
            }

            return result;
        }

        /// <summary>One-line description of a version, e.g. "4 tabs · 12 sections · 58 fields".</summary>
        public static string Summarize(IReadOnlyList<ComponentItem> items, int maxParts = 6)
        {
            if (items == null || items.Count == 0)
            {
                return string.Empty;
            }

            var parts = items
                .Where(i => i.CountInSummary)
                .GroupBy(i => i.Kind, StringComparer.OrdinalIgnoreCase)
                .Select(g => Count(g.Count(), g.Key))
                .Take(maxParts)
                .ToList();
            return string.Join(" · ", parts);
        }

        /// <summary>Short text like "+2 fields, −1 event handler, 3 changed".</summary>
        public static string Brief(IReadOnlyList<Difference> differences, int maxParts = 4)
        {
            if (differences == null || differences.Count == 0)
            {
                return "No differences";
            }

            var parts = new List<string>();
            foreach (var g in differences.GroupBy(d => new { d.Change, d.Kind }))
            {
                var sign = g.Key.Change == ChangeKind.Added ? "+" : g.Key.Change == ChangeKind.Removed ? "−" : "~";
                parts.Add(sign + Count(g.Count(), g.Key.Kind));
            }

            var text = string.Join(", ", parts.Take(maxParts));
            return parts.Count > maxParts ? text + $", … ({differences.Count} in total)" : text;
        }

        public static string Count(int n, string kind)
        {
            return $"{n} {(n == 1 ? kind.ToLowerInvariant() : Plural(kind).ToLowerInvariant())}";
        }

        public static string Plural(string kind)
        {
            if (kind.EndsWith("y", StringComparison.OrdinalIgnoreCase) && !kind.EndsWith("ey", StringComparison.OrdinalIgnoreCase))
            {
                return kind.Substring(0, kind.Length - 1) + "ies";
            }

            if (kind.EndsWith("s", StringComparison.OrdinalIgnoreCase) || kind.EndsWith("x", StringComparison.OrdinalIgnoreCase))
            {
                return kind + "es";
            }

            return kind + "s";
        }

        private static Dictionary<string, ComponentItem> Index(IEnumerable<ComponentItem> items)
        {
            var map = new Dictionary<string, ComponentItem>(StringComparer.OrdinalIgnoreCase);
            foreach (var item in items)
            {
                var key = Key(item);
                if (!map.ContainsKey(key))
                {
                    map[key] = item;
                }
            }

            return map;
        }

        private static string Key(ComponentItem item)
        {
            return item.Kind + "\u001f" + item.Key;
        }
    }
}
