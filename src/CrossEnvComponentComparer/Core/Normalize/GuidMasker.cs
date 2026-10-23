using System.Text.RegularExpressions;

namespace CrossEnvComponentComparer.Core.Normalize
{
    public static class GuidMasker
    {
        public const string Placeholder = "{guid}";

        private static readonly Regex GuidPattern = new Regex(
            @"\{?[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}\}?",
            RegexOptions.Compiled | RegexOptions.CultureInvariant);

        public static bool ContainsGuid(string value)
        {
            return !string.IsNullOrEmpty(value) && GuidPattern.IsMatch(value);
        }

        public static string Mask(string value)
        {
            return string.IsNullOrEmpty(value) ? value : GuidPattern.Replace(value, Placeholder);
        }

        /// <summary>Lower-cases GUIDs and removes braces so that the same id written differently compares equal.</summary>
        public static string Canonicalize(string value)
        {
            return string.IsNullOrEmpty(value) ? value : GuidPattern.Replace(value, m => m.Value.Trim('{', '}').ToLowerInvariant());
        }
    }
}
