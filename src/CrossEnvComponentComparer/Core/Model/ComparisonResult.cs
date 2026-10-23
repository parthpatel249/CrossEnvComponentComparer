using System;
using System.Collections.Generic;
using System.Linq;

namespace CrossEnvComponentComparer.Core.Model
{
    public enum ChangeKind
    {
        Added,
        Removed,
        Changed,
    }

    /// <summary>A semantic difference of one version relative to a baseline version.</summary>
    public sealed class Difference
    {
        public Difference(ChangeKind change, string kind, string key, string label, string before, string after, bool opaque)
        {
            Change = change;
            Kind = kind;
            Key = key;
            Label = label;
            Before = before;
            After = after;
            Opaque = opaque;
        }

        public ChangeKind Change { get; }

        public string Kind { get; }

        public string Key { get; }

        public string Label { get; }

        /// <summary>Value in the baseline (null when added).</summary>
        public string Before { get; }

        /// <summary>Value in the compared version (null when removed).</summary>
        public string After { get; }

        public bool Opaque { get; }

        public string Name => string.IsNullOrEmpty(Label) || Label == Key ? Key : $"{Key} ({Label})";

        public string Describe()
        {
            switch (Change)
            {
                case ChangeKind.Added:
                    return $"+ {Kind} {Name}";
                case ChangeKind.Removed:
                    return $"− {Kind} {Name}";
                default:
                    if (Opaque || (Before?.Length ?? 0) > 80 || (After?.Length ?? 0) > 80)
                    {
                        return $"~ {Kind} {Name}: changed";
                    }

                    return $"~ {Kind} {Name}: {Show(Before)} → {Show(After)}";
            }
        }

        private static string Show(string value)
        {
            return string.IsNullOrEmpty(value) ? "(empty)" : value;
        }
    }

    public sealed class VersionGroup
    {
        public string Label { get; internal set; }

        public string VersionId { get; internal set; }

        public string Hash { get; internal set; }

        public List<EnvironmentResult> Members { get; } = new List<EnvironmentResult>();

        public bool IsBaseline { get; internal set; }

        public bool IsMajority { get; internal set; }

        /// <summary>The definition used to represent the group (all members are identical after normalization).</summary>
        public ComponentDefinition Representative => Members.First().Definition;

        public string Summary { get; internal set; }

        public IReadOnlyList<Difference> DifferencesFromBaseline { get; internal set; } = new List<Difference>();

        public int ChangedLinesFromBaseline { get; internal set; }

        public string Title
        {
            get
            {
                var tag = IsBaseline ? (IsMajority ? " (Majority, baseline)" : " (Baseline)") : IsMajority ? " (Majority)" : string.Empty;
                return $"Version {Label}{tag}";
            }
        }
    }

    public enum OverallStatus
    {
        Aligned,
        Diverged,
        NotFoundAnywhere,
        NoData,
    }

    public enum DivergenceLevel
    {
        None,
        Low,
        Medium,
        High,
    }

    public sealed class Assessment
    {
        public OverallStatus Status { get; internal set; }

        public DivergenceLevel Level { get; internal set; }

        public int TotalEnvironments { get; internal set; }

        public int FoundCount { get; internal set; }

        public int MissingCount { get; internal set; }

        public int UnverifiedCount { get; internal set; }

        public int VersionCount { get; internal set; }

        public double MajorityShare { get; internal set; }

        public bool SafeToDeploy { get; internal set; }

        public string Headline { get; internal set; }

        public string Detail { get; internal set; }

        public List<string> Qualifiers { get; } = new List<string>();
    }

    public sealed class ComparisonResult
    {
        public ComponentQuery Query { get; internal set; }

        public string ComponentTypeName { get; internal set; }

        public NormalizationOptions Options { get; internal set; }

        public DateTime StartedOn { get; internal set; }

        public TimeSpan Duration { get; internal set; }

        public IReadOnlyList<EnvironmentResult> Results { get; internal set; } = new List<EnvironmentResult>();

        public IReadOnlyList<VersionGroup> Groups { get; internal set; } = new List<VersionGroup>();

        public Assessment Assessment { get; internal set; }

        public Guid? ReferenceEnvironmentId { get; internal set; }

        public VersionGroup GroupOf(EnvironmentResult result)
        {
            return Groups.FirstOrDefault(g => g.Members.Contains(result));
        }

        public VersionGroup Baseline => Groups.FirstOrDefault(g => g.IsBaseline);
    }
}
