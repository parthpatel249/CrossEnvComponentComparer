using System.Collections.Generic;
using System.Linq;
using CrossEnvComponentComparer.Core.Model;

namespace CrossEnvComponentComparer.Core.Compare
{
    /// <summary>Turns version groups and per-environment states into an overall risk assessment.</summary>
    public static class DivergenceAssessor
    {
        public static Assessment Assess(IReadOnlyList<EnvironmentResult> results, IReadOnlyList<VersionGroup> groups)
        {
            var a = new Assessment
            {
                TotalEnvironments = results.Count,
                FoundCount = results.Count(r => r.State == ResultState.Found),
                MissingCount = results.Count(r => r.State == ResultState.NotFound),
                UnverifiedCount = results.Count(r => !r.IsVerified),
                VersionCount = groups.Count,
            };
            a.MajorityShare = a.FoundCount == 0 ? 0 : (double)groups.Max(g => g.Members.Count) / a.FoundCount;

            if (a.FoundCount == 0)
            {
                a.Status = a.MissingCount > 0 ? OverallStatus.NotFoundAnywhere : OverallStatus.NoData;
                a.Level = DivergenceLevel.None;
                a.Headline = a.Status == OverallStatus.NotFoundAnywhere
                    ? "Component not found in any environment that could be checked"
                    : "No environment could be checked";
                a.Detail = a.Status == OverallStatus.NotFoundAnywhere
                    ? "Check the component type, the table and the exact name (or use Search). Logical names are case-insensitive, but display names must match exactly."
                    : "None of the selected environments could be read. See the error and guidance for each environment.";
                AddQualifiers(a);
                return a;
            }

            if (groups.Count == 1)
            {
                a.Status = OverallStatus.Aligned;
                a.Level = DivergenceLevel.None;
                a.SafeToDeploy = a.MissingCount == 0 && a.UnverifiedCount == 0;
                a.Headline = a.MissingCount == 0 && a.UnverifiedCount == 0
                    ? $"All {a.FoundCount} environments have the same version"
                    : $"Same version wherever present ({a.FoundCount} of {a.TotalEnvironments} environments)";
                a.Detail = a.SafeToDeploy
                    ? "The component is identical everywhere. It is considered safe to deploy."
                    : "Every environment that has the component has the same version. Check the environments where it is missing or could not be verified before deploying.";
                AddQualifiers(a);
                return a;
            }

            a.Status = OverallStatus.Diverged;
            var differenceCount = groups.Where(g => !g.IsBaseline).Sum(g => g.DifferencesFromBaseline.Count);
            var changedLines = groups.Where(g => !g.IsBaseline).Sum(g => g.ChangedLinesFromBaseline);
            if (groups.Count >= 3 || a.MajorityShare < 0.5 || differenceCount > 20 || changedLines > 200)
            {
                a.Level = DivergenceLevel.High;
            }
            else if (differenceCount > 5 || changedLines > 40 || a.MajorityShare < 0.75)
            {
                a.Level = DivergenceLevel.Medium;
            }
            else
            {
                a.Level = DivergenceLevel.Low;
            }

            a.Headline = $"{groups.Count} versions across {a.FoundCount} environments ({a.Level.ToString().ToLowerInvariant()} divergence)";
            a.Detail = "Deploying this component from one environment to another may overwrite environment-specific changes " +
                       "or cause unintended impacts. Review the differences and the deployment impact before deploying.";
            AddQualifiers(a);
            return a;
        }

        private static void AddQualifiers(Assessment a)
        {
            if (a.MissingCount > 0)
            {
                a.Qualifiers.Add($"Missing in {a.MissingCount} environment(s)");
            }

            if (a.UnverifiedCount > 0)
            {
                a.Qualifiers.Add($"Could not verify {a.UnverifiedCount} environment(s)");
            }
        }
    }
}
