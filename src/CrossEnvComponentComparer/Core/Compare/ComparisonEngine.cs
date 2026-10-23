using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CrossEnvComponentComparer.Core.Data;
using CrossEnvComponentComparer.Core.Model;
using Microsoft.Xrm.Sdk;

namespace CrossEnvComponentComparer.Core.Compare
{
    public sealed class ComparisonRequest
    {
        public ComponentQuery Query { get; set; }

        public IReadOnlyList<EnvironmentRef> Environments { get; set; } = new List<EnvironmentRef>();

        public NormalizationOptions Options { get; set; } = new NormalizationOptions();

        /// <summary>Optional environment whose version is used as the baseline for differences.</summary>
        public Guid? ReferenceEnvironmentId { get; set; }

        public int MaxParallel { get; set; } = 4;

        /// <summary>Overrides the component type's default per-environment timeout.</summary>
        public TimeSpan? Timeout { get; set; }
    }

    /// <summary>Result of trying to get a service for an environment.</summary>
    public sealed class ServiceAttempt
    {
        public IOrganizationService Service { get; set; }

        public ResultState FailureState { get; set; } = ResultState.Unreachable;

        public string Error { get; set; }

        public string Guidance { get; set; }

        public static ServiceAttempt Connected(IOrganizationService service)
        {
            return new ServiceAttempt { Service = service };
        }
    }

    public sealed class EnvironmentProgress
    {
        public EnvironmentProgress(EnvironmentRef environment, string stage, EnvironmentResult result = null)
        {
            Environment = environment;
            Stage = stage;
            Result = result;
        }

        public EnvironmentRef Environment { get; }

        public string Stage { get; }

        /// <summary>Set when the environment is finished.</summary>
        public EnvironmentResult Result { get; }
    }

    /// <summary>
    /// Retrieves the component from every environment in parallel (each environment isolated: one failure never
    /// stops the others), normalizes and hashes it, groups identical versions and assesses divergence.
    /// </summary>
    public sealed class ComparisonEngine
    {
        private readonly ProviderRegistry registry;

        public ComparisonEngine(ProviderRegistry registry)
        {
            this.registry = registry;
        }

        public ComparisonResult Run(
            ComparisonRequest request,
            Func<EnvironmentRef, ServiceAttempt> connect,
            Action<EnvironmentProgress> progress = null,
            CancellationToken token = default)
        {
            var provider = registry.Get(request.Query.Type);
            var started = DateTime.UtcNow;
            var watch = Stopwatch.StartNew();
            var environments = request.Environments.ToList();
            var results = new EnvironmentResult[environments.Count];
            var timeout = request.Timeout ?? provider.Info.Timeout;

            Parallel.For(0, environments.Count, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, request.MaxParallel) }, i =>
            {
                results[i] = RunOne(provider, request, environments[i], connect, timeout, progress, token);
            });

            ResolveAmbiguous(results, request.Query);
            var groups = VersionGrouper.Group(results, request.ReferenceEnvironmentId);
            return new ComparisonResult
            {
                Query = request.Query.Clone(),
                ComponentTypeName = provider.Info.DisplayName,
                Options = request.Options.Clone(),
                StartedOn = started,
                Duration = watch.Elapsed,
                Results = results,
                Groups = groups,
                Assessment = DivergenceAssessor.Assess(results, groups),
                ReferenceEnvironmentId = request.ReferenceEnvironmentId,
            };
        }

        private static EnvironmentResult RunOne(
            IComponentProvider provider,
            ComparisonRequest request,
            EnvironmentRef environment,
            Func<EnvironmentRef, ServiceAttempt> connect,
            TimeSpan timeout,
            Action<EnvironmentProgress> progress,
            CancellationToken token)
        {
            var watch = Stopwatch.StartNew();
            EnvironmentResult Finish(EnvironmentResult r)
            {
                r.Duration = watch.Elapsed;
                progress?.Invoke(new EnvironmentProgress(environment, EnvironmentResult.Describe(r.State), r));
                return r;
            }

            if (token.IsCancellationRequested)
            {
                return Finish(new EnvironmentResult(environment, ResultState.Cancelled) { Message = "Cancelled before this environment was read." });
            }

            progress?.Invoke(new EnvironmentProgress(environment, "Connecting…"));
            ServiceAttempt attempt;
            try
            {
                attempt = connect(environment) ?? new ServiceAttempt { Error = "No connection available." };
            }
            catch (Exception ex)
            {
                var error = ErrorClassifier.Classify(ex, provider.Info.RequiredTables);
                attempt = new ServiceAttempt { FailureState = error.State, Error = error.Message, Guidance = error.Guidance };
            }

            if (attempt.Service == null)
            {
                return Finish(new EnvironmentResult(environment, attempt.FailureState)
                {
                    Message = attempt.Error,
                    Guidance = attempt.Guidance ?? (attempt.FailureState == ResultState.SignInRequired
                        ? ErrorClassifier.SignInGuidance
                        : ErrorClassifier.UnreachableGuidance),
                });
            }

            progress?.Invoke(new EnvironmentProgress(environment, "Reading component…"));
            IReadOnlyList<ComponentDefinition> matches;
            try
            {
                var task = Task.Run(() => provider.Retrieve(attempt.Service, request.Query, request.Options));
                if (!task.Wait((int)Math.Min(int.MaxValue, timeout.TotalMilliseconds), token))
                {
                    return Finish(new EnvironmentResult(environment, ResultState.Unreachable)
                    {
                        Message = $"No answer within {timeout.TotalMinutes:0.#} minute(s).",
                        Guidance = "The environment is slow or busy. Try again later, or compare fewer environments at once.",
                    });
                }

                matches = task.Result;
            }
            catch (OperationCanceledException)
            {
                return Finish(new EnvironmentResult(environment, ResultState.Cancelled) { Message = "Cancelled." });
            }
            catch (Exception ex)
            {
                var error = ErrorClassifier.Classify(ex, provider.Info.RequiredTables);
                return Finish(new EnvironmentResult(environment, error.State) { Message = error.Message, Guidance = error.Guidance });
            }

            if (matches == null || matches.Count == 0)
            {
                return Finish(new EnvironmentResult(environment, ResultState.NotFound)
                {
                    Message = $"No {provider.Info.DisplayName.ToLowerInvariant()} named '{request.Query.Describe()}' in this environment.",
                    Guidance = ErrorClassifier.NotFoundGuidance,
                });
            }

            foreach (var match in matches)
            {
                match.Hash = VersionHasher.Hash(match.Canonical);
                match.VersionId = VersionHasher.ShortId(match.Hash);
            }

            return Finish(new EnvironmentResult(environment, ResultState.Found) { Matches = matches, Definition = matches[0] });
        }

        /// <summary>
        /// When several components match in one environment, compare the one that is "the same component" elsewhere:
        /// the id picked in Search, else the id or version most other environments have.
        /// </summary>
        internal static void ResolveAmbiguous(IReadOnlyList<EnvironmentResult> results, ComponentQuery query)
        {
            var single = results.Where(r => r.State == ResultState.Found && r.Matches.Count == 1).ToList();
            var idVotes = single.GroupBy(r => r.Definition.Id).ToDictionary(g => g.Key, g => g.Count());
            var hashVotes = single.GroupBy(r => r.Definition.Hash).ToDictionary(g => g.Key, g => g.Count());

            foreach (var r in results.Where(r => r.State == ResultState.Found && r.Matches.Count > 1))
            {
                var pick = r.Matches.FirstOrDefault(m => query.PreferredId.HasValue && m.Id == query.PreferredId.Value)
                           ?? r.Matches.OrderByDescending(m => idVotes.TryGetValue(m.Id, out var v) ? v : 0)
                               .ThenByDescending(m => hashVotes.TryGetValue(m.Hash, out var h) ? h : 0)
                               .First();
                r.Definition = pick;
                r.Message = $"{r.Matches.Count} components match this name here. Compared the one with id {pick.Id:D}.";
                r.Guidance = "Use Search to pick the exact component, or give the table and type to narrow the match.";
            }
        }
    }
}
