using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace CrossEnvComponentComparer.Core.Normalize
{
    public sealed class JsonRules
    {
        /// <summary>Property names removed wherever they appear.</summary>
        public ISet<string> DropProperties { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        /// <summary>Property names whose value is replaced with a placeholder wherever they appear.</summary>
        public ISet<string> MaskProperties { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        public bool MaskAllGuids { get; set; }
    }

    /// <summary>Stable JSON: object keys sorted, noise removed, dates and numbers kept verbatim, indented.</summary>
    public static class JsonCanonicalizer
    {
        public static JToken Parse(string json)
        {
            using (var reader = new JsonTextReader(new StringReader(json))
            {
                DateParseHandling = DateParseHandling.None,
                FloatParseHandling = FloatParseHandling.Decimal,
            })
            {
                return JToken.ReadFrom(reader);
            }
        }

        public static string Canonicalize(string json, JsonRules rules = null)
        {
            if (string.IsNullOrWhiteSpace(json))
            {
                return string.Empty;
            }

            return Canonicalize(Parse(json), rules);
        }

        public static string Canonicalize(JToken token, JsonRules rules = null)
        {
            var normalized = Normalize(token, rules ?? new JsonRules());
            return TextNormalizer.NormalizeNewlines(normalized.ToString(Formatting.Indented));
        }

        public static JToken Normalize(JToken token, JsonRules rules)
        {
            switch (token)
            {
                case JObject obj:
                    var result = new JObject();
                    foreach (var p in obj.Properties().OrderBy(p => p.Name, StringComparer.Ordinal))
                    {
                        if (rules.DropProperties.Contains(p.Name))
                        {
                            continue;
                        }

                        result.Add(p.Name, rules.MaskProperties.Contains(p.Name) ? new JValue("{masked}") : Normalize(p.Value, rules));
                    }

                    return result;
                case JArray array:
                    return new JArray(array.Select(t => Normalize(t, rules)));
                case JValue value when value.Type == JTokenType.String:
                    var s = (string)value.Value;
                    return new JValue(rules.MaskAllGuids ? GuidMasker.Mask(s) : s);
                default:
                    return token.DeepClone();
            }
        }
    }
}
