using System.Collections.Generic;
using System.Text;

namespace CrossEnvComponentComparer.Core.Normalize
{
    /// <summary>
    /// Builds the canonical text of a component: a "properties" block (name = value lines) followed by
    /// named sections holding canonical XML, JSON or code. The result is hashed and shown in the diff view.
    /// </summary>
    public sealed class CanonicalBuilder
    {
        private readonly List<KeyValuePair<string, string>> properties = new List<KeyValuePair<string, string>>();
        private readonly List<KeyValuePair<string, string>> sections = new List<KeyValuePair<string, string>>();

        public CanonicalBuilder Property(string name, object value)
        {
            properties.Add(new KeyValuePair<string, string>(name, Format(value)));
            return this;
        }

        public CanonicalBuilder Section(string name, string body)
        {
            sections.Add(new KeyValuePair<string, string>(name, body ?? string.Empty));
            return this;
        }

        public override string ToString()
        {
            var sb = new StringBuilder();
            if (properties.Count > 0)
            {
                sb.Append("[properties]\n");
                foreach (var p in properties)
                {
                    sb.Append(p.Key).Append(" = ").Append(p.Value.Replace("\n", "\\n")).Append('\n');
                }
            }

            foreach (var s in sections)
            {
                if (sb.Length > 0)
                {
                    sb.Append('\n');
                }

                sb.Append('[').Append(s.Key).Append("]\n");
                if (s.Value.Length > 0)
                {
                    sb.Append(s.Value.TrimEnd('\n')).Append('\n');
                }
            }

            return sb.ToString();
        }

        public static string Format(object value)
        {
            switch (value)
            {
                case null:
                    return string.Empty;
                case bool b:
                    return b ? "true" : "false";
                case string s:
                    return TextNormalizer.NormalizeNewlines(s).Trim();
                default:
                    return value.ToString();
            }
        }
    }
}
