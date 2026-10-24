using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using CrossEnvComponentComparer.Core.Compare;
using CrossEnvComponentComparer.Core.Model;

namespace CrossEnvComponentComparer.Core.Batch
{
    /// <summary>One component to compare in a batch.</summary>
    public sealed class BatchItem
    {
        public int Number { get; set; }

        /// <summary>What the user typed for this component.</summary>
        public string Input { get; set; }

        public string Label { get; set; }

        /// <summary>e.g. "Form · Main · account".</summary>
        public string Description { get; set; }

        public ComponentQuery Query { get; set; }

        public static List<BatchItem> FromDetection(IEnumerable<TokenDetection> detections)
        {
            var items = new List<BatchItem>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var candidate in detections.SelectMany(d => d.Candidates).Where(c => c.Include))
            {
                if (!seen.Add(candidate.Key))
                {
                    continue;
                }

                items.Add(new BatchItem
                {
                    Number = items.Count + 1,
                    Input = candidate.Token.Raw,
                    Label = candidate.Label,
                    Description = candidate.Description,
                    Query = candidate.Query.Clone(),
                });
            }

            return items;
        }
    }

    public enum BatchItemStatus
    {
        Aligned,
        Diverged,
        NotFound,
        NoData,
        Failed,
        Cancelled,
    }

    public sealed class BatchItemResult
    {
        public BatchItem Item { get; internal set; }

        /// <summary>Null when the item failed or was cancelled before it started.</summary>
        public ComparisonResult Result { get; internal set; }

        public string Error { get; internal set; }

        public BatchItemStatus Status
        {
            get
            {
                if (Result == null)
                {
                    return Error == null ? BatchItemStatus.Cancelled : BatchItemStatus.Failed;
                }

                switch (Result.Assessment.Status)
                {
                    case OverallStatus.Aligned:
                        return BatchItemStatus.Aligned;
                    case OverallStatus.Diverged:
                        return BatchItemStatus.Diverged;
                    case OverallStatus.NotFoundAnywhere:
                        return BatchItemStatus.NotFound;
                    default:
                        return Result.Results.All(r => r.State == ResultState.Cancelled) ? BatchItemStatus.Cancelled : BatchItemStatus.NoData;
                }
            }
        }

        public string StatusText
        {
            get
            {
                switch (Status)
                {
                    case BatchItemStatus.Aligned:
                        return Result.Assessment.SafeToDeploy ? "Aligned" : "Aligned (with gaps)";
                    case BatchItemStatus.Diverged:
                        return $"Diverged ({Result.Assessment.Level})";
                    case BatchItemStatus.NotFound:
                        return "Not found";
                    case BatchItemStatus.NoData:
                        return "Could not check";
                    case BatchItemStatus.Failed:
                        return "Failed";
                    default:
                        return "Cancelled";
                }
            }
        }

        /// <summary>Environments whose version differs from the baseline.</summary>
        public IReadOnlyList<string> DifferentIn =>
            Result?.Groups.Where(g => !g.IsBaseline).SelectMany(g => g.Members).Select(m => m.Environment.Name).ToList() ?? new List<string>();

        public IReadOnlyList<string> MissingIn =>
            Result?.Results.Where(r => r.State == ResultState.NotFound).Select(r => r.Environment.Name).ToList() ?? new List<string>();

        public IReadOnlyList<string> NotVerifiedIn =>
            Result?.Results.Where(r => !r.IsVerified).Select(r => r.Environment.Name).ToList() ?? new List<string>();
    }

    public sealed class BatchProgress
    {
        public BatchProgress(int index, int count, BatchItem item, EnvironmentProgress environment)
        {
            Index = index;
            Count = count;
            Item = item;
            Environment = environment;
        }

        /// <summary>Zero-based index of the item being compared.</summary>
        public int Index { get; }

        public int Count { get; }

        public BatchItem Item { get; }

        /// <summary>Null when the message is "item started" or "item finished".</summary>
        public EnvironmentProgress Environment { get; }

        public BatchItemResult Finished { get; internal set; }
    }

    public sealed class BatchResult
    {
        public DateTime StartedOn { get; internal set; }

        public TimeSpan Duration { get; internal set; }

        public IReadOnlyList<EnvironmentRef> Environments { get; internal set; } = new List<EnvironmentRef>();

        public IReadOnlyList<BatchItemResult> Items { get; internal set; } = new List<BatchItemResult>();

        /// <summary>Entries that could not be matched to a component (shown so nothing is silently dropped).</summary>
        public IReadOnlyList<TokenDetection> NotDetected { get; internal set; } = new List<TokenDetection>();

        public NormalizationOptions Options { get; internal set; }

        public int Count(BatchItemStatus status) => Items.Count(i => i.Status == status);

        public OverallStatus OverallStatus
        {
            get
            {
                if (Items.Any(i => i.Status == BatchItemStatus.Diverged))
                {
                    return OverallStatus.Diverged;
                }

                return Items.Any(i => i.Status == BatchItemStatus.Aligned) ? OverallStatus.Aligned : OverallStatus.NoData;
            }
        }

        public bool AnyHighDivergence => Items.Any(i => i.Status == BatchItemStatus.Diverged && i.Result.Assessment.Level == DivergenceLevel.High);

        public string Headline
        {
            get
            {
                var diverged = Count(BatchItemStatus.Diverged);
                if (diverged > 0)
                {
                    return $"{diverged} of {Items.Count} components diverged";
                }

                var aligned = Count(BatchItemStatus.Aligned);
                return aligned == Items.Count ? $"All {Items.Count} components are aligned" : $"{aligned} of {Items.Count} components aligned";
            }
        }

        public List<string> Qualifiers
        {
            get
            {
                var list = new List<string>();
                void Add(BatchItemStatus status, string text)
                {
                    var n = Count(status);
                    if (n > 0)
                    {
                        list.Add($"{n} {text}");
                    }
                }

                Add(BatchItemStatus.Aligned, "aligned");
                Add(BatchItemStatus.NotFound, "not found anywhere");
                Add(BatchItemStatus.NoData, "could not be checked");
                Add(BatchItemStatus.Failed, "failed");
                Add(BatchItemStatus.Cancelled, "cancelled");
                var gaps = Items.Count(i => i.MissingIn.Count > 0 && i.Status != BatchItemStatus.NotFound);
                if (gaps > 0)
                {
                    list.Add($"{gaps} missing in some environments");
                }

                if (NotDetected.Count > 0)
                {
                    list.Add($"{NotDetected.Count} entr{(NotDetected.Count == 1 ? "y" : "ies")} not recognised");
                }

                return list;
            }
        }
    }

    /// <summary>Compares each batch item across all environments, one item after the other (environments in parallel).</summary>
    public static class BatchRunner
    {
        public static BatchResult Run(
            ComparisonEngine engine,
            IReadOnlyList<BatchItem> items,
            IReadOnlyList<EnvironmentRef> environments,
            NormalizationOptions options,
            int maxParallel,
            Func<EnvironmentRef, ServiceAttempt> connect,
            Action<BatchProgress> progress = null,
            CancellationToken cancel = default,
            IReadOnlyList<TokenDetection> notDetected = null)
        {
            var watch = Stopwatch.StartNew();
            var started = DateTime.UtcNow;
            var results = new List<BatchItemResult>();
            for (var i = 0; i < items.Count; i++)
            {
                var item = items[i];
                var itemResult = new BatchItemResult { Item = item };
                if (!cancel.IsCancellationRequested)
                {
                    var index = i;
                    progress?.Invoke(new BatchProgress(index, items.Count, item, null));
                    try
                    {
                        itemResult.Result = engine.Run(
                            new ComparisonRequest { Query = item.Query, Environments = environments, Options = options, MaxParallel = maxParallel },
                            connect,
                            p => progress?.Invoke(new BatchProgress(index, items.Count, item, p)),
                            cancel);
                    }
                    catch (Exception ex)
                    {
                        itemResult.Error = ex.GetBaseException().Message;
                    }

                    progress?.Invoke(new BatchProgress(index, items.Count, item, null) { Finished = itemResult });
                }

                results.Add(itemResult);
            }

            return new BatchResult
            {
                StartedOn = started,
                Duration = watch.Elapsed,
                Environments = environments,
                Items = results,
                NotDetected = notDetected?.Where(d => d.Status == DetectionStatus.NotFound).ToList() ?? new List<TokenDetection>(),
                Options = options.Clone(),
            };
        }
    }
}
