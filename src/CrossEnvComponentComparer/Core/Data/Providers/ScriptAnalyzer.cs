using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using CrossEnvComponentComparer.Core.Normalize;

namespace CrossEnvComponentComparer.Core.Data.Providers
{
    /// <summary>Finds named functions in JavaScript (good-enough heuristics, no full parser).</summary>
    internal static class ScriptAnalyzer
    {
        private const string Name = @"[A-Za-z_$][\w$]*";

        private static readonly Regex[] Patterns =
        {
            // function foo(   /   async function foo(   /   function* foo(
            new Regex(@"\bfunction\s*\*?\s*(" + Name + @")\s*\(", RegexOptions.Compiled),
            // a.b.foo = function (   /   foo: async function (
            new Regex(@"(" + Name + @"(?:\." + Name + @")*)\s*[:=]\s*(?:async\s+)?function\b\s*\*?\s*(?:" + Name + @")?\s*\(", RegexOptions.Compiled),
            // foo = (a, b) =>   /   foo: async x =>
            new Regex(@"(" + Name + @"(?:\." + Name + @")*)\s*[:=]\s*(?:async\s*)?(?:\([^()]*\)|" + Name + @")\s*=>", RegexOptions.Compiled),
            // method shorthand in classes / object literals:   foo(a) {
            new Regex(@"^[ \t]*(?:static\s+)?(?:async\s+)?(" + Name + @")\s*\([^()]*\)\s*\{", RegexOptions.Compiled | RegexOptions.Multiline),
        };

        private static readonly HashSet<string> Keywords = new HashSet<string>(StringComparer.Ordinal)
        {
            "if", "for", "while", "switch", "catch", "function", "return", "with", "else", "do", "try", "typeof", "new",
            "delete", "in", "of", "var", "let", "const", "await", "yield", "void", "super", "this",
        };

        public static List<KeyValuePair<string, string>> Functions(string script)
        {
            var text = TextNormalizer.NormalizeNewlines(script ?? string.Empty);
            var found = new List<(int position, string name, string body)>();
            var usedBodies = new HashSet<int>();

            foreach (var pattern in Patterns)
            {
                foreach (Match m in pattern.Matches(text))
                {
                    var name = m.Groups[1].Value;
                    if (Keywords.Contains(name) || Keywords.Contains(name.Split('.').Last()))
                    {
                        continue;
                    }

                    // Start scanning at the "{" or "=>" that ends the header, or just after the "(".
                    var from = m.Index + m.Length;
                    if (m.Value.EndsWith("{", StringComparison.Ordinal))
                    {
                        from--;
                    }
                    else if (m.Value.EndsWith("=>", StringComparison.Ordinal))
                    {
                        from -= 2;
                    }

                    var (bodyStart, body) = Body(text, from);
                    if (bodyStart < 0 || !usedBodies.Add(bodyStart))
                    {
                        continue;
                    }

                    found.Add((m.Index, name, body));
                }
            }

            return found
                .OrderBy(f => f.position)
                .Select(f => new KeyValuePair<string, string>(f.name, f.body))
                .ToList();
        }

        /// <summary>Returns the body following a function header: a braced block or, for arrows, the expression.</summary>
        private static (int start, string body) Body(string text, int from)
        {
            var i = from;
            while (i < text.Length && text[i] != '{' && text[i] != '\n' && text[i] != ';')
            {
                // Skip the parameter list of "function name(" headers.
                if (text[i] == '(')
                {
                    i = SkipBalanced(text, i, '(', ')');
                    continue;
                }

                if (text[i] == '=' && i + 1 < text.Length && text[i + 1] == '>')
                {
                    i += 2;
                    while (i < text.Length && char.IsWhiteSpace(text[i]))
                    {
                        i++;
                    }

                    if (i < text.Length && text[i] != '{')
                    {
                        var end = text.IndexOfAny(new[] { ';', '\n' }, i);
                        end = end < 0 ? text.Length : end;
                        return (i, text.Substring(i, end - i));
                    }

                    continue;
                }

                i++;
            }

            if (i >= text.Length || text[i] != '{')
            {
                return (-1, null);
            }

            var close = SkipBalanced(text, i, '{', '}');
            return (i, text.Substring(i, Math.Min(close, text.Length) - i));
        }

        /// <summary>Index just after the bracket that closes the one at <paramref name="open"/>; skips strings and comments.</summary>
        private static int SkipBalanced(string text, int open, char openChar, char closeChar)
        {
            var depth = 0;
            for (var i = open; i < text.Length; i++)
            {
                var c = text[i];
                if (c == '/' && i + 1 < text.Length && text[i + 1] == '/')
                {
                    var nl = text.IndexOf('\n', i);
                    i = nl < 0 ? text.Length : nl;
                    continue;
                }

                if (c == '/' && i + 1 < text.Length && text[i + 1] == '*')
                {
                    var endComment = text.IndexOf("*/", i + 2, StringComparison.Ordinal);
                    i = endComment < 0 ? text.Length : endComment + 1;
                    continue;
                }

                if (c == '"' || c == '\'' || c == '`')
                {
                    i = SkipString(text, i, c);
                    continue;
                }

                if (c == openChar)
                {
                    depth++;
                }
                else if (c == closeChar && --depth == 0)
                {
                    return i + 1;
                }
            }

            return text.Length;
        }

        private static int SkipString(string text, int start, char quote)
        {
            for (var i = start + 1; i < text.Length; i++)
            {
                if (text[i] == '\\')
                {
                    i++;
                    continue;
                }

                if (text[i] == quote || (quote != '`' && text[i] == '\n'))
                {
                    return i;
                }
            }

            return text.Length;
        }
    }
}
