using System;
using System.Collections.Generic;

namespace CrossEnvComponentComparer.Core.Model
{
    public sealed class EnvironmentRef
    {
        public EnvironmentRef(Guid id, string name, string url, IReadOnlyList<string> groups = null)
        {
            Id = id;
            Name = name;
            Url = url;
            Groups = groups ?? new List<string>();
        }

        public Guid Id { get; }

        public string Name { get; }

        public string Url { get; }

        public IReadOnlyList<string> Groups { get; }

        public override string ToString()
        {
            return Name;
        }
    }

    public enum ResultState
    {
        Found,
        NotFound,
        NoAccess,
        SignInRequired,
        Unreachable,
        Error,
        Cancelled,
    }

    public sealed class EnvironmentResult
    {
        public EnvironmentResult(EnvironmentRef environment, ResultState state)
        {
            Environment = environment;
            State = state;
        }

        public EnvironmentRef Environment { get; }

        public ResultState State { get; internal set; }

        public ComponentDefinition Definition { get; internal set; }

        /// <summary>All matches when more than one component matched the query (Definition is the one compared).</summary>
        public IReadOnlyList<ComponentDefinition> Matches { get; internal set; } = new List<ComponentDefinition>();

        public string Message { get; internal set; }

        public string Guidance { get; internal set; }

        public TimeSpan Duration { get; internal set; }

        public bool IsAmbiguous => Matches.Count > 1;

        public bool IsVerified => State == ResultState.Found || State == ResultState.NotFound;

        public string VersionId => Definition?.VersionId;

        public static string Describe(ResultState state)
        {
            switch (state)
            {
                case ResultState.Found:
                    return "Found";
                case ResultState.NotFound:
                    return "Not found";
                case ResultState.NoAccess:
                    return "No access";
                case ResultState.SignInRequired:
                    return "Sign-in required";
                case ResultState.Unreachable:
                    return "Unreachable";
                case ResultState.Cancelled:
                    return "Cancelled";
                default:
                    return "Error";
            }
        }
    }
}
