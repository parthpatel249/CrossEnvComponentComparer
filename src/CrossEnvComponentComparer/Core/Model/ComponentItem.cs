namespace CrossEnvComponentComparer.Core.Model
{
    /// <summary>
    /// One meaningful part of a component (a field on a form, a column in a view, a privilege in a role…).
    /// Semantic differences are computed by matching items on <see cref="Kind"/> + <see cref="Key"/>.
    /// </summary>
    public sealed class ComponentItem
    {
        public ComponentItem(string kind, string key, string value, string label = null, bool opaqueValue = false, bool countInSummary = true)
        {
            Kind = kind;
            Key = key;
            Value = value ?? string.Empty;
            Label = label;
            OpaqueValue = opaqueValue;
            CountInSummary = countInSummary;
        }

        /// <summary>Singular, human readable kind, e.g. "Field", "Column", "Privilege".</summary>
        public string Kind { get; }

        /// <summary>Identity within the kind, e.g. a field logical name.</summary>
        public string Key { get; }

        /// <summary>Comparable value. Two items with the same key and different values are reported as changed.</summary>
        public string Value { get; }

        /// <summary>Optional friendly name shown next to the key.</summary>
        public string Label { get; }

        /// <summary>True when <see cref="Value"/> is a fingerprint, so changes are shown as "changed" instead of old → new.</summary>
        public bool OpaqueValue { get; }

        /// <summary>Properties (single values) are not counted in the one-line summary.</summary>
        public bool CountInSummary { get; }

        public string DisplayName => string.IsNullOrEmpty(Label) || Label == Key ? Key : $"{Key} ({Label})";

        public override string ToString()
        {
            return $"{Kind} {Key} = {Value}";
        }
    }
}
