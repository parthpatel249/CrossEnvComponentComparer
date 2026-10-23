using System;
using System.Collections.Generic;
using System.Linq;
using CrossEnvComponentComparer.Core.Model;

namespace CrossEnvComponentComparer.Core.Compare
{
    public enum ImpactOutcome
    {
        Source,
        NoChange,
        WillUpdate,
        WillCreate,
        Unknown,
    }

    /// <summary>What deploying the source environment's version would do to one target environment.</summary>
    public sealed class ImpactRow
    {
        public EnvironmentResult Target { get; internal set; }

        public ImpactOutcome Outcome { get; internal set; }

        /// <summary>Target (before) → source (after) differences.</summary>
        public IReadOnlyList<Difference> Changes { get; internal set; } = new List<Difference>();

        /// <summary>True when the target has items or values that the source does not have; they may be overwritten or removed.</summary>
        public bool MayOverwriteLocalChanges { get; internal set; }

        public string Summary { get; internal set; }

        public static string Describe(ImpactOutcome outcome)
        {
            switch (outcome)
            {
                case ImpactOutcome.Source:
                    return "Source";
                case ImpactOutcome.NoChange:
                    return "No change";
                case ImpactOutcome.WillUpdate:
                    return "Will be updated";
                case ImpactOutcome.WillCreate:
                    return "Will be created";
                default:
                    return "Unknown";
            }
        }
    }

    /// <summary>"Blast radius": what promoting the component from a source environment would change elsewhere.</summary>
    public static class DeploymentImpactAnalyzer
    {
        public static IReadOnlyList<ImpactRow> Analyze(ComparisonResult comparison, Guid sourceEnvironmentId)
        {
            var source = comparison.Results.FirstOrDefault(r => r.Environment.Id == sourceEnvironmentId);
            if (source == null)
            {
                throw new ArgumentException("The source environment is not part of this comparison.", nameof(sourceEnvironmentId));
            }

            var rows = new List<ImpactRow>();
            foreach (var target in comparison.Results)
            {
                var row = new ImpactRow { Target = target };
                if (target == source)
                {
                    row.Outcome = ImpactOutcome.Source;
                    row.Summary = source.State == ResultState.Found
                        ? $"Source version {source.VersionId}"
                        : "The component is not available in the source environment, so the impact cannot be calculated.";
                }
                else if (source.State != ResultState.Found || !target.IsVerified)
                {
                    row.Outcome = ImpactOutcome.Unknown;
                    row.Summary = source.State != ResultState.Found
                        ? "Unknown: the source environment does not have the component."
                        : $"Unknown: {EnvironmentResult.Describe(target.State).ToLowerInvariant()}.";
                }
                else if (target.State == ResultState.NotFound)
                {
                    row.Outcome = ImpactOutcome.WillCreate;
                    row.Summary = "Will be created (the component does not exist in this environment yet).";
                }
                else if (target.Definition.Hash == source.Definition.Hash)
                {
                    row.Outcome = ImpactOutcome.NoChange;
                    row.Summary = "No change: same version as the source.";
                }
                else
                {
                    row.Outcome = ImpactOutcome.WillUpdate;
                    row.Changes = SemanticDiff.Compare(target.Definition.Items, source.Definition.Items);
                    row.MayOverwriteLocalChanges = row.Changes.Any(c => c.Change != ChangeKind.Added) || row.Changes.Count == 0;
                    var brief = row.Changes.Count == 0 ? "content differs" : SemanticDiff.Brief(row.Changes);
                    row.Summary = row.MayOverwriteLocalChanges
                        ? $"Will be updated ({brief}). This environment has changes the source does not have; they may be overwritten."
                        : $"Will be updated ({brief}).";
                }

                rows.Add(row);
            }

            return rows;
        }
    }
}
