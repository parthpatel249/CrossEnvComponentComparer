using System;
using System.Collections.Generic;
using CrossEnvComponentComparer.Core.Model;
using Microsoft.Xrm.Sdk;

namespace CrossEnvComponentComparer.Core.Data
{
    /// <summary>Describes a component type to the user interface.</summary>
    public sealed class ComponentTypeInfo
    {
        public ComponentType Type { get; set; }

        public string DisplayName { get; set; }

        public string Description { get; set; }

        /// <summary>Whether the type needs a table logical name.</summary>
        public TableRequirement Table { get; set; }

        public string NameLabel { get; set; } = "Name";

        public string NameHint { get; set; }

        /// <summary>When false the name may be left empty (e.g. compare a whole table ribbon).</summary>
        public bool NameRequired { get; set; } = true;

        public string SubTypeLabel { get; set; }

        public IReadOnlyList<SubTypeOption> SubTypes { get; set; } = new List<SubTypeOption>();

        /// <summary>Shown before running when the type is slow to retrieve.</summary>
        public string SlowWarning { get; set; }

        /// <summary>Per-environment timeout to use for this type.</summary>
        public TimeSpan Timeout { get; set; } = TimeSpan.FromMinutes(2);

        /// <summary>Tables the user needs read access to (used in "No access" guidance).</summary>
        public string RequiredTables { get; set; }

        /// <summary>Whether batch mode looks for this type automatically (false for slow types: they need a type prefix).</summary>
        public bool AutoDetect { get; set; } = true;

        /// <summary>Order used when one name matches several types (lower = more likely what the user meant).</summary>
        public int DetectPriority { get; set; }

        /// <summary>Prefixes accepted in batch input, e.g. "form", "view".</summary>
        public IReadOnlyList<string> Aliases { get; set; } = new List<string>();

        public override string ToString()
        {
            return DisplayName;
        }
    }

    public enum TableRequirement
    {
        None,
        Optional,
        Required,
    }

    /// <summary>A search hit shown to the user; picking it fills in the query.</summary>
    public sealed class ComponentCandidate
    {
        public Guid Id { get; set; }

        public string Name { get; set; }

        public string Table { get; set; }

        public int? SubType { get; set; }

        public string SubTypeLabel { get; set; }

        public string Description { get; set; }

        public DateTime? ModifiedOn { get; set; }

        public bool? IsManaged { get; set; }

        public ComponentQuery ToQuery(ComponentType type)
        {
            return new ComponentQuery { Type = type, Table = Table, Name = Name, SubType = SubType, PreferredId = Id == Guid.Empty ? (Guid?)null : Id };
        }
    }

    /// <summary>Reads one component type from an environment and normalizes it. Must only read.</summary>
    public interface IComponentProvider
    {
        ComponentTypeInfo Info { get; }

        /// <summary>Lists components matching <paramref name="text"/> (part of a name), optionally within <see cref="ComponentQuery.Table"/>.</summary>
        IReadOnlyList<ComponentCandidate> Search(IOrganizationService service, ComponentQuery scope, string text, int max);

        /// <summary>Components whose name is exactly <paramref name="name"/> (optionally on a table). Used to detect types in batch mode.</summary>
        IReadOnlyList<ComponentCandidate> FindByName(IOrganizationService service, string name, string table);

        /// <summary>Returns every match for the query in this environment (0, 1 or several), fully normalized.</summary>
        IReadOnlyList<ComponentDefinition> Retrieve(IOrganizationService service, ComponentQuery query, NormalizationOptions options);
    }
}
