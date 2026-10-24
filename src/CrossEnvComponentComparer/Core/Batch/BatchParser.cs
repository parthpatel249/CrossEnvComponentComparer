using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using CrossEnvComponentComparer.Core.Data;
using CrossEnvComponentComparer.Core.Model;

namespace CrossEnvComponentComparer.Core.Batch
{
    /// <summary>One entry typed by the user in batch mode.</summary>
    public sealed class BatchToken
    {
        public int Number { get; internal set; }

        /// <summary>Exactly what the user typed (trimmed).</summary>
        public string Raw { get; internal set; }

        /// <summary>Type given with a prefix such as "form:"; null means "detect it".</summary>
        public ComponentType? ExplicitType { get; internal set; }

        public string Name { get; internal set; }

        /// <summary>Table given with an "@table" suffix.</summary>
        public string Table { get; internal set; }

        public override string ToString()
        {
            return Raw;
        }
    }

    /// <summary>
    /// Parses batch input: entries separated by ';' or new lines.
    /// Each entry is <c>[type:]name[@table]</c>, e.g. <c>Account</c>, <c>view:Active Accounts@account</c>,
    /// <c>new_/scripts/account.js</c>, <c>ribbon:new.account.Command.Approve@account</c>.
    /// </summary>
    public static class BatchParser
    {
        public static readonly string[] WebResourceExtensions =
        {
            ".js", ".css", ".html", ".htm", ".xml", ".xsl", ".xslt", ".svg", ".resx", ".png", ".jpg", ".jpeg", ".gif", ".ico",
        };

        private static readonly Regex TableName = new Regex("^[A-Za-z_][A-Za-z0-9_]*$", RegexOptions.Compiled);

        /// <summary>Default plugin step names look like "Namespace.Class: Message of table".</summary>
        private static readonly Regex StepName = new Regex(@"^[\w.]+:\s+\w+(\s+of\s+[\w_]+)?$", RegexOptions.Compiled);

        public static List<BatchToken> Parse(string text, IEnumerable<IComponentProvider> providers)
        {
            var aliases = Aliases(providers);
            var tokens = new List<BatchToken>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var part in (text ?? string.Empty).Replace("\r", "\n").Split(';', '\n'))
            {
                var raw = part.Trim();
                if (raw.Length == 0 || !seen.Add(raw))
                {
                    continue;
                }

                var rest = raw;
                ComponentType? type = null;
                var colon = rest.IndexOf(':');
                if (colon > 0 && aliases.TryGetValue(rest.Substring(0, colon).Trim(), out var aliased))
                {
                    type = aliased;
                    rest = rest.Substring(colon + 1).Trim();
                }

                string table = null;
                var at = rest.LastIndexOf('@');
                if (at >= 0 && TableName.IsMatch(rest.Substring(at + 1).Trim()))
                {
                    table = rest.Substring(at + 1).Trim().ToLowerInvariant();
                    rest = rest.Substring(0, at).Trim();
                }

                if (rest.Length == 0 && type != ComponentType.RibbonCommand)
                {
                    continue;
                }

                tokens.Add(new BatchToken { Number = tokens.Count + 1, Raw = raw, ExplicitType = type, Name = rest, Table = table });
            }

            return tokens;
        }

        /// <summary>The type the entry obviously is from its spelling, without asking Dataverse (or null).</summary>
        public static ComponentType? GuessFromSyntax(BatchToken token)
        {
            if (token.ExplicitType.HasValue)
            {
                return token.ExplicitType;
            }

            if (WebResourceExtensions.Any(e => token.Name.EndsWith(e, StringComparison.OrdinalIgnoreCase)))
            {
                return ComponentType.WebResource;
            }

            if (StepName.IsMatch(token.Name))
            {
                return ComponentType.PluginStep;
            }

            return null;
        }

        public static Dictionary<string, ComponentType> Aliases(IEnumerable<IComponentProvider> providers)
        {
            var map = new Dictionary<string, ComponentType>(StringComparer.OrdinalIgnoreCase);
            foreach (var p in providers)
            {
                foreach (var alias in p.Info.Aliases)
                {
                    map[alias] = p.Info.Type;
                }
            }

            return map;
        }

        public static string SyntaxHelp(IEnumerable<IComponentProvider> providers)
        {
            var lines = providers.Select(p => $"  {string.Join(", ", p.Info.Aliases.Take(4))}  →  {p.Info.DisplayName}");
            return "Separate components with ';' or put one per line. The type is detected automatically by looking each name up in your environments " +
                   "(forms, views, web resources, roles, processes, plugin steps, modern commands).\n\n" +
                   "Optional: add a type prefix and/or a table:\n" +
                   "  view:Active Accounts@account\n" +
                   "  Account@account   (only components on the account table)\n" +
                   "  ribbon:new.account.Command.Approve@account   (classic ribbon commands always need the 'ribbon:' prefix)\n\n" +
                   "Prefixes:\n" + string.Join("\n", lines);
        }
    }
}
