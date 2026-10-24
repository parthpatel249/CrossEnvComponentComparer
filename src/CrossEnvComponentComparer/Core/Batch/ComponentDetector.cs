using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using CrossEnvComponentComparer.Core.Compare;
using CrossEnvComponentComparer.Core.Data;
using CrossEnvComponentComparer.Core.Model;
using Microsoft.Xrm.Sdk;

namespace CrossEnvComponentComparer.Core.Batch
{
    public enum DetectionStatus
    {
        /// <summary>Exactly one component matched.</summary>
        Unique,

        /// <summary>Several components matched; the most likely one is ticked.</summary>
        Ambiguous,

        /// <summary>A type prefix was given but nothing was found; it is still compared by name.</summary>
        Explicit,

        /// <summary>Nothing matched in any selected environment.</summary>
        NotFound,
    }

    /// <summary>One possible meaning of a batch entry.</summary>
    public sealed class DetectedCandidate
    {
        public BatchToken Token { get; internal set; }

        public ComponentType Type { get; internal set; }

        public string TypeName { get; internal set; }

        public ComponentQuery Query { get; internal set; }

        /// <summary>e.g. "Form · Main · account".</summary>
        public string Description { get; internal set; }

        /// <summary>Environment where it was found (empty for explicit, unchecked entries).</summary>
        public string FoundIn { get; internal set; }

        public bool Include { get; set; }

        /// <summary>Number of an earlier entry that already resolves to this same component (it is not compared twice).</summary>
        public int? DuplicateOf { get; internal set; }

        public string Label => Query.Name ?? Token.Name;

        /// <summary>Identity of the component this candidate points to.</summary>
        public string Key => string.Join("|", Type, (Query.Name ?? string.Empty).ToLowerInvariant(), Query.Table ?? string.Empty, Query.SubType?.ToString() ?? string.Empty);
    }

    public sealed class TokenDetection
    {
        public TokenDetection(BatchToken token)
        {
            Token = token;
        }

        public BatchToken Token { get; }

        public List<DetectedCandidate> Candidates { get; } = new List<DetectedCandidate>();

        public DetectionStatus Status { get; internal set; }

        public string Message { get; internal set; }
    }

    /// <summary>
    /// Works out which component each batch entry refers to by looking its exact name up in the selected
    /// environments (first environment first; entries not found there are looked up in the next one, and so on).
    /// </summary>
    public sealed class ComponentDetector
    {
        private readonly ProviderRegistry registry;

        public ComponentDetector(ProviderRegistry registry)
        {
            this.registry = registry;
        }

        public IReadOnlyList<TokenDetection> Detect(
            IReadOnlyList<BatchToken> tokens,
            IReadOnlyList<EnvironmentRef> environments,
            Func<EnvironmentRef, ServiceAttempt> connect,
            Action<string> progress = null,
            CancellationToken cancel = default)
        {
            var detections = tokens.Select(t => new TokenDetection(t)).ToList();
            var errors = new List<string>();

            // Classic ribbon entries are never looked up (it takes minutes); they are compared as typed.
            foreach (var d in detections.Where(d => d.Token.ExplicitType == ComponentType.RibbonCommand))
            {
                d.Candidates.Add(Explicit(d.Token));
                d.Status = DetectionStatus.Explicit;
                d.Message = "Classic ribbon command: compared as typed.";
            }

            var pending = detections.Where(d => d.Candidates.Count == 0).ToList();
            foreach (var environment in environments)
            {
                if (pending.Count == 0 || cancel.IsCancellationRequested)
                {
                    break;
                }

                progress?.Invoke($"Detecting component types in {environment.Name}…");
                ServiceAttempt attempt;
                try
                {
                    attempt = connect(environment);
                }
                catch (Exception ex)
                {
                    attempt = new ServiceAttempt { Error = ex.Message };
                }

                if (attempt?.Service == null)
                {
                    errors.Add($"{environment.Name}: {attempt?.Error ?? "not connected"}");
                    continue;
                }

                foreach (var detection in pending)
                {
                    if (cancel.IsCancellationRequested)
                    {
                        break;
                    }

                    detection.Candidates.AddRange(Lookup(attempt.Service, detection.Token, environment.Name));
                }

                pending = pending.Where(d => d.Candidates.Count == 0).ToList();
            }

            foreach (var d in detections.Where(d => d.Status != DetectionStatus.Explicit))
            {
                if (d.Candidates.Count == 0)
                {
                    if (d.Token.ExplicitType.HasValue)
                    {
                        d.Candidates.Add(Explicit(d.Token));
                        d.Status = DetectionStatus.Explicit;
                        d.Message = "Not found in the environments searched; it will still be compared by name.";
                    }
                    else
                    {
                        d.Status = DetectionStatus.NotFound;
                        d.Message = "Not found in any selected environment as a form, view, web resource, security role, process, plugin step or modern command. " +
                                    "Check the exact name, or add a type prefix (for example ribbon:…@account)."
                                    + (errors.Count > 0 ? " Some environments could not be searched: " + string.Join("; ", errors) : string.Empty);
                    }

                    continue;
                }

                var ordered = d.Candidates
                    .OrderBy(c => registry.Get(c.Type).Info.DetectPriority)
                    .ToList();
                d.Candidates.Clear();
                d.Candidates.AddRange(ordered);
                d.Candidates[0].Include = true;
                d.Status = d.Candidates.Count == 1 ? DetectionStatus.Unique : DetectionStatus.Ambiguous;
                d.Message = d.Candidates.Count == 1
                    ? $"Found in {d.Candidates[0].FoundIn}."
                    : $"{d.Candidates.Count} components have this name. The most likely one is ticked; tick others to compare them too.";
            }

            MarkDuplicates(detections);
            return detections;
        }

        /// <summary>Two entries can point to the same component (e.g. unique name and display name): compare it once.</summary>
        private static void MarkDuplicates(IEnumerable<TokenDetection> detections)
        {
            var first = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var d in detections)
            {
                foreach (var c in d.Candidates)
                {
                    if (first.TryGetValue(c.Key, out var earlier) && earlier != d.Token.Number)
                    {
                        c.DuplicateOf = earlier;
                        c.Include = false;
                    }
                    else if (!first.ContainsKey(c.Key))
                    {
                        first[c.Key] = d.Token.Number;
                    }
                }

                if (d.Candidates.Count > 0 && d.Candidates.All(c => c.DuplicateOf.HasValue))
                {
                    d.Message = $"Same component as entry {d.Candidates[0].DuplicateOf}: compared once.";
                }
            }
        }

        /// <summary>All exact-name matches for one entry in one environment.</summary>
        public List<DetectedCandidate> Lookup(IOrganizationService service, BatchToken token, string environmentName)
        {
            var guess = BatchParser.GuessFromSyntax(token);
            var results = LookupTypes(service, token, environmentName, guess.HasValue ? new[] { guess.Value } : AutoTypes());
            if (results.Count == 0 && guess.HasValue && !token.ExplicitType.HasValue)
            {
                results = LookupTypes(service, token, environmentName, AutoTypes().Where(t => t != guess.Value));
            }

            return results;
        }

        private IEnumerable<ComponentType> AutoTypes()
        {
            return registry.All.Where(p => p.Info.AutoDetect).OrderBy(p => p.Info.DetectPriority).Select(p => p.Info.Type);
        }

        private List<DetectedCandidate> LookupTypes(IOrganizationService service, BatchToken token, string environmentName, IEnumerable<ComponentType> types)
        {
            var results = new List<DetectedCandidate>();
            foreach (var type in types)
            {
                var provider = registry.Get(type);
                IReadOnlyList<ComponentCandidate> found;
                try
                {
                    found = provider.FindByName(service, token.Name, token.Table);
                }
                catch (Exception)
                {
                    // The table may not exist on this platform version or the user cannot read it: just not this type.
                    continue;
                }

                foreach (var candidate in found)
                {
                    var query = candidate.ToQuery(type);
                    query.Table = query.Table ?? token.Table;
                    results.Add(new DetectedCandidate
                    {
                        Token = token,
                        Type = type,
                        TypeName = provider.Info.DisplayName,
                        Query = query,
                        Description = Describe(provider.Info.DisplayName, candidate),
                        FoundIn = environmentName,
                    });
                }
            }

            return results;
        }

        private DetectedCandidate Explicit(BatchToken token)
        {
            var info = registry.Get(token.ExplicitType.Value).Info;
            return new DetectedCandidate
            {
                Token = token,
                Type = info.Type,
                TypeName = info.DisplayName,
                Query = new ComponentQuery
                {
                    Type = info.Type,
                    Name = string.IsNullOrWhiteSpace(token.Name) ? null : token.Name,
                    Table = token.Table,
                },
                Description = info.DisplayName + (string.IsNullOrEmpty(token.Table) ? string.Empty : " · " + token.Table),
                FoundIn = string.Empty,
                Include = true,
            };
        }

        private static string Describe(string typeName, ComponentCandidate c)
        {
            var parts = new List<string> { typeName };
            if (!string.IsNullOrEmpty(c.SubTypeLabel))
            {
                parts.Add(c.SubTypeLabel);
            }

            if (!string.IsNullOrEmpty(c.Table) && c.Table != "none")
            {
                parts.Add(c.Table);
            }

            return string.Join(" · ", parts);
        }
    }
}
