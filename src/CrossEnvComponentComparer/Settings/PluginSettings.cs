using System;
using System.Collections.Generic;
using System.Linq;
using CrossEnvComponentComparer.Connections;
using CrossEnvComponentComparer.Core.Model;

namespace CrossEnvComponentComparer.Settings
{
    /// <summary>
    /// Per-user settings, saved by XrmToolBox's SettingsManager (XML in the XrmToolBox Settings folder).
    /// Contains no credentials: groups only remember connection ids, names and URLs.
    /// </summary>
    public class PluginSettings
    {
        public List<EnvironmentGroup> Groups { get; set; } = new List<EnvironmentGroup>();

        public List<Guid> SelectedConnections { get; set; } = new List<Guid>();

        public ComponentType LastType { get; set; } = ComponentType.Form;

        public string LastTable { get; set; }

        public string LastName { get; set; }

        public int? LastSubType { get; set; }

        public bool MaskLayoutIds { get; set; } = true;

        public bool MaskAllGuids { get; set; }

        public bool IgnoreScriptWhitespace { get; set; } = true;

        public bool IncludeStandardRibbonElements { get; set; }

        public int MaxParallel { get; set; } = 4;

        /// <summary>True when the user last worked in "several components" mode.</summary>
        public bool BatchMode { get; set; }

        public string LastBatchText { get; set; }

        public NormalizationOptions ToOptions()
        {
            return new NormalizationOptions
            {
                MaskLayoutIds = MaskLayoutIds,
                MaskAllGuids = MaskAllGuids,
                IgnoreScriptWhitespace = IgnoreScriptWhitespace,
                IncludeStandardRibbonElements = IncludeStandardRibbonElements,
            };
        }

        public void Apply(NormalizationOptions options)
        {
            MaskLayoutIds = options.MaskLayoutIds;
            MaskAllGuids = options.MaskAllGuids;
            IgnoreScriptWhitespace = options.IgnoreScriptWhitespace;
            IncludeStandardRibbonElements = options.IncludeStandardRibbonElements;
        }
    }

    /// <summary>A user-defined group or tag (lifecycle stage, client, region, business unit…).</summary>
    public class EnvironmentGroup
    {
        public string Name { get; set; }

        /// <summary>HTML colour, e.g. "#2E7D32".</summary>
        public string Color { get; set; }

        public List<ConnectionRef> Members { get; set; } = new List<ConnectionRef>();

        public override string ToString()
        {
            return Name;
        }

        /// <summary>
        /// Saved connections that belong to this group: matched by connection id, or by URL so that
        /// groups shared by a teammate (whose connection ids differ) still work.
        /// </summary>
        public List<SavedConnection> Resolve(IEnumerable<SavedConnection> connections)
        {
            var list = connections.ToList();
            var result = new List<SavedConnection>();
            foreach (var member in Members)
            {
                var match = list.FirstOrDefault(c => c.Id == member.ConnectionId)
                            ?? list.FirstOrDefault(c => !string.IsNullOrEmpty(member.Url) && string.Equals(c.Url, member.Url.TrimEnd('/'), StringComparison.OrdinalIgnoreCase));
                if (match != null && !result.Contains(match))
                {
                    result.Add(match);
                }
            }

            return result;
        }

        public bool Contains(SavedConnection connection)
        {
            return Members.Any(m => m.ConnectionId == connection.Id
                                    || (!string.IsNullOrEmpty(m.Url) && string.Equals(m.Url.TrimEnd('/'), connection.Url, StringComparison.OrdinalIgnoreCase)));
        }
    }

    public class ConnectionRef
    {
        public Guid ConnectionId { get; set; }

        public string Name { get; set; }

        public string Url { get; set; }

        public static ConnectionRef From(SavedConnection connection)
        {
            return new ConnectionRef { ConnectionId = connection.Id, Name = connection.Name, Url = connection.Url };
        }
    }
}
