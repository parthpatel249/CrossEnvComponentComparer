using System;
using System.Collections.Generic;
using CrossEnvComponentComparer.Core.Model;

namespace CrossEnvComponentComparer.Core.Data
{
    /// <summary>Collects component items and makes keys unique within a kind ("name", "name #2", …).</summary>
    internal sealed class ItemList
    {
        private readonly List<ComponentItem> items = new List<ComponentItem>();
        private readonly Dictionary<string, int> seen = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        public IReadOnlyList<ComponentItem> Items => items;

        public ItemList Add(string kind, string key, string value, string label = null, bool opaque = false)
        {
            items.Add(new ComponentItem(kind, Unique(kind, key), value, label, opaque));
            return this;
        }

        /// <summary>A single-valued property (not counted in the summary line).</summary>
        public ItemList Property(string name, object value)
        {
            items.Add(new ComponentItem("Property", Unique("Property", name), Normalize.CanonicalBuilder.Format(value), null, false, false));
            return this;
        }

        private string Unique(string kind, string key)
        {
            key = string.IsNullOrWhiteSpace(key) ? "(unnamed)" : key.Trim();
            var id = kind + "\u001f" + key;
            if (!seen.TryGetValue(id, out var count))
            {
                seen[id] = 1;
                return key;
            }

            seen[id] = ++count;
            return $"{key} #{count}";
        }
    }
}
