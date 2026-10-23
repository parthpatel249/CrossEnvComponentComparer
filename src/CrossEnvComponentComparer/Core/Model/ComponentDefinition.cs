using System;
using System.Collections.Generic;

namespace CrossEnvComponentComparer.Core.Model
{
    /// <summary>A component as retrieved and normalized from one environment.</summary>
    public sealed class ComponentDefinition
    {
        public ComponentDefinition(Guid id, string name, string canonical, IReadOnlyList<ComponentItem> items, AuditInfo audit, string displayText = null)
        {
            Id = id;
            Name = name;
            Canonical = canonical ?? string.Empty;
            Items = items ?? new List<ComponentItem>();
            Audit = audit ?? AuditInfo.NotAvailable("No audit information.");
            DisplayText = displayText ?? Canonical;
        }

        public Guid Id { get; }

        public string Name { get; }

        /// <summary>Normalized text: environment noise removed. This is what is hashed.</summary>
        public string Canonical { get; }

        /// <summary>Text shown in the side-by-side view (usually the canonical text).</summary>
        public string DisplayText { get; }

        public IReadOnlyList<ComponentItem> Items { get; }

        public AuditInfo Audit { get; }

        /// <summary>Optional key used by the line diff to ignore insignificant differences (e.g. whitespace).</summary>
        public Func<string, string> LineKey { get; set; }

        /// <summary>Set by the engine: full SHA-256 of <see cref="Canonical"/>.</summary>
        public string Hash { get; internal set; }

        /// <summary>Set by the engine: first 8 hex characters of <see cref="Hash"/>.</summary>
        public string VersionId { get; internal set; }

        /// <summary>Optional properties shown in the environment grid (e.g. form type, managed state).</summary>
        public IDictionary<string, string> Extra { get; } = new Dictionary<string, string>();
    }

    public sealed class AuditInfo
    {
        public DateTime? ModifiedOn { get; set; }

        public string ModifiedBy { get; set; }

        public DateTime? CreatedOn { get; set; }

        public bool? IsManaged { get; set; }

        public bool Available { get; set; } = true;

        public string Note { get; set; }

        public static AuditInfo NotAvailable(string note)
        {
            return new AuditInfo { Available = false, Note = note };
        }
    }
}
