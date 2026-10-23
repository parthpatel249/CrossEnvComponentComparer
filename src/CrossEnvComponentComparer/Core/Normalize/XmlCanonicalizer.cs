using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace CrossEnvComponentComparer.Core.Normalize
{
    /// <summary>Rules that tell the canonicalizer which parts of an XML document are environment noise.</summary>
    public sealed class XmlRules
    {
        /// <summary>Attributes removed entirely.</summary>
        public Func<XElement, XAttribute, bool> DropAttribute { get; set; }

        /// <summary>Attributes whose GUID values are replaced with a placeholder (generated ids).</summary>
        public Func<XElement, XAttribute, bool> MaskGuidAttribute { get; set; }

        /// <summary>Elements removed entirely (with their children).</summary>
        public Func<XElement, bool> DropElement { get; set; }

        /// <summary>Child elements for which order is irrelevant; they are sorted and listed first.</summary>
        public Func<XElement, bool> UnorderedChild { get; set; }

        /// <summary>Replace every GUID anywhere in the document.</summary>
        public bool MaskAllGuids { get; set; }
    }

    /// <summary>
    /// Produces a stable, pretty-printed form of an XML document: attributes sorted, whitespace normalized,
    /// comments removed, noise dropped or masked, one element per line.
    /// </summary>
    public static class XmlCanonicalizer
    {
        public static XElement Parse(string xml)
        {
            if (string.IsNullOrWhiteSpace(xml))
            {
                return null;
            }

            return XDocument.Parse(xml.Trim().TrimStart('﻿'), LoadOptions.None).Root;
        }

        public static string Canonicalize(string xml, XmlRules rules = null)
        {
            var root = Parse(xml);
            return root == null ? string.Empty : Canonicalize(root, rules);
        }

        public static string Canonicalize(XElement root, XmlRules rules = null)
        {
            var sb = new StringBuilder();
            Write(root, 0, rules ?? new XmlRules(), sb);
            return sb.ToString().TrimEnd('\n');
        }

        private static void Write(XElement e, int depth, XmlRules rules, StringBuilder sb)
        {
            var indent = new string(' ', depth * 2);
            var name = QualifiedName(e, e.Name);
            sb.Append(indent).Append('<').Append(name);

            var attributes = e.Attributes()
                .Where(a => rules.DropAttribute == null || !rules.DropAttribute(e, a))
                .Select(a => new KeyValuePair<string, string>(AttributeName(e, a), AttributeValue(e, a, rules)))
                .OrderBy(a => a.Key, StringComparer.Ordinal);
            foreach (var a in attributes)
            {
                sb.Append(' ').Append(a.Key).Append("=\"").Append(Escape(a.Value, true)).Append('"');
            }

            var nodes = OrderedChildren(e, rules).ToList();
            if (nodes.Count == 0)
            {
                sb.Append(" />\n");
                return;
            }

            if (nodes.Count == 1 && nodes[0] is XText onlyText)
            {
                var text = TextValue(onlyText.Value, rules);
                if (!text.Contains("\n"))
                {
                    sb.Append('>').Append(Escape(text, false)).Append("</").Append(name).Append(">\n");
                    return;
                }
            }

            sb.Append(">\n");
            foreach (var node in nodes)
            {
                if (node is XElement child)
                {
                    Write(child, depth + 1, rules, sb);
                }
                else if (node is XText text)
                {
                    foreach (var line in TextValue(text.Value, rules).Split('\n'))
                    {
                        sb.Append(indent).Append("  ").Append(Escape(line, false)).Append('\n');
                    }
                }
            }

            sb.Append(indent).Append("</").Append(name).Append(">\n");
        }

        private static IEnumerable<XNode> OrderedChildren(XElement e, XmlRules rules)
        {
            var nodes = e.Nodes()
                .Where(n => n is XElement || (n is XText t && !string.IsNullOrWhiteSpace(t.Value)))
                .Where(n => !(n is XElement el) || rules.DropElement == null || !rules.DropElement(el))
                .ToList();

            if (rules.UnorderedChild == null)
            {
                return nodes;
            }

            var unordered = nodes.OfType<XElement>().Where(rules.UnorderedChild).ToList();
            if (unordered.Count < 2)
            {
                return nodes;
            }

            var sorted = unordered
                .Select(x => new { Node = (XNode)x, Key = Canonicalize(x, rules) })
                .OrderBy(x => x.Key, StringComparer.Ordinal)
                .Select(x => x.Node);
            return sorted.Concat(nodes.Where(n => !(n is XElement el) || !rules.UnorderedChild(el)));
        }

        private static string AttributeValue(XElement e, XAttribute a, XmlRules rules)
        {
            var value = TextNormalizer.NormalizeNewlines(a.Value);
            if (rules.MaskAllGuids || (rules.MaskGuidAttribute != null && rules.MaskGuidAttribute(e, a)))
            {
                return GuidMasker.Mask(value);
            }

            return GuidMasker.Canonicalize(value);
        }

        private static string TextValue(string raw, XmlRules rules)
        {
            var text = TextNormalizer.Tidy(raw).Trim('\n');
            if (!text.Contains("\n"))
            {
                text = text.Trim();
            }

            return rules.MaskAllGuids ? GuidMasker.Mask(text) : GuidMasker.Canonicalize(text);
        }

        private static string QualifiedName(XElement scope, XName name)
        {
            if (name.Namespace == XNamespace.None)
            {
                return name.LocalName;
            }

            var prefix = scope.GetPrefixOfNamespace(name.Namespace);
            return string.IsNullOrEmpty(prefix) ? name.LocalName : prefix + ":" + name.LocalName;
        }

        private static string AttributeName(XElement scope, XAttribute a)
        {
            if (a.IsNamespaceDeclaration)
            {
                return a.Name.Namespace == XNamespace.None ? "xmlns" : "xmlns:" + a.Name.LocalName;
            }

            return QualifiedName(scope, a.Name);
        }

        private static string Escape(string value, bool attribute)
        {
            var sb = new StringBuilder(value.Length);
            foreach (var c in value)
            {
                switch (c)
                {
                    case '&':
                        sb.Append("&amp;");
                        break;
                    case '<':
                        sb.Append("&lt;");
                        break;
                    case '>':
                        sb.Append("&gt;");
                        break;
                    case '"' when attribute:
                        sb.Append("&quot;");
                        break;
                    case '\n' when attribute:
                        sb.Append("&#10;");
                        break;
                    case '\t' when attribute:
                        sb.Append("&#9;");
                        break;
                    default:
                        sb.Append(c);
                        break;
                }
            }

            return sb.ToString();
        }

        /// <summary>Helpers shared by providers.</summary>
        public static string Attr(this XElement e, string name)
        {
            return e?.Attributes().FirstOrDefault(a => string.Equals(a.Name.LocalName, name, StringComparison.OrdinalIgnoreCase))?.Value;
        }

        public static IEnumerable<XElement> DescendantsNamed(this XElement e, string localName)
        {
            return e == null
                ? Enumerable.Empty<XElement>()
                : e.Descendants().Where(d => string.Equals(d.Name.LocalName, localName, StringComparison.OrdinalIgnoreCase));
        }

        public static IEnumerable<XElement> ElementsNamed(this XElement e, string localName)
        {
            return e == null
                ? Enumerable.Empty<XElement>()
                : e.Elements().Where(d => string.Equals(d.Name.LocalName, localName, StringComparison.OrdinalIgnoreCase));
        }

        public static bool IsNamed(this XElement e, string localName)
        {
            return e != null && string.Equals(e.Name.LocalName, localName, StringComparison.OrdinalIgnoreCase);
        }

        public static bool IsWellFormed(string xml)
        {
            try
            {
                Parse(xml);
                return true;
            }
            catch (XmlException)
            {
                return false;
            }
        }
    }
}
