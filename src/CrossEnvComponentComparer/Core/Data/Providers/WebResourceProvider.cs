using System;
using System.Collections.Generic;
using System.Linq;
using CrossEnvComponentComparer.Core.Compare;
using CrossEnvComponentComparer.Core.Model;
using CrossEnvComponentComparer.Core.Normalize;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;

namespace CrossEnvComponentComparer.Core.Data.Providers
{
    /// <summary>Web resources (JavaScript first; other text types and images are supported too).</summary>
    public sealed class WebResourceProvider : IComponentProvider
    {
        public const int JavaScript = 3;

        private static readonly Dictionary<int, string> Types = new Dictionary<int, string>
        {
            [3] = "JavaScript",
            [1] = "HTML",
            [2] = "CSS",
            [4] = "XML",
            [9] = "XSL",
            [11] = "SVG",
            [12] = "RESX",
            [5] = "PNG",
            [6] = "JPG",
            [7] = "GIF",
            [10] = "ICO",
        };

        private static readonly HashSet<int> XmlTypes = new HashSet<int> { 4, 9, 11, 12 };
        private static readonly HashSet<int> TextTypes = new HashSet<int> { 1, 2, 3, 4, 9, 11, 12 };

        private static readonly string[] Columns =
        {
            "webresourceid", "name", "displayname", "webresourcetype", "content", "description", "modifiedon", "modifiedby", "createdon", "ismanaged",
        };

        public ComponentTypeInfo Info { get; } = new ComponentTypeInfo
        {
            Type = ComponentType.WebResource,
            DisplayName = "JavaScript web resource",
            Description = "Web resource content (JavaScript, and also HTML, CSS, XML, RESX, SVG or images): functions and lines.",
            Table = TableRequirement.None,
            NameLabel = "Unique name",
            NameHint = "e.g. new_/scripts/account.js",
            SubTypeLabel = "Web resource type",
            SubTypes = Types.Select(t => new SubTypeOption(t.Key, t.Value)).ToList(),
            RequiredTables = "web resources (webresource)",
            DetectPriority = 3,
            Aliases = new[] { "js", "script", "webresource", "web resource", "wr" },
        };

        /// <summary>Exact unique name, or exact display name (the unique name is what gets compared).</summary>
        public IReadOnlyList<ComponentCandidate> FindByName(IOrganizationService service, string name, string table)
        {
            var q = new QueryExpression("webresource")
            {
                ColumnSet = new ColumnSet("webresourceid", "name", "displayname", "webresourcetype", "modifiedon", "ismanaged"),
                TopCount = 20,
            };
            var either = q.Criteria.AddFilter(LogicalOperator.Or);
            either.AddCondition("name", ConditionOperator.Equal, name);
            either.AddCondition("displayname", ConditionOperator.Equal, name);
            return service.RetrieveMultiple(q).Entities.Select(ToCandidate)
                .OrderBy(c => string.Equals(c.Name, name, StringComparison.OrdinalIgnoreCase) ? 0 : 1)
                .ToList();
        }

        private static ComponentCandidate ToCandidate(Entity e)
        {
            var type = QueryHelper.Option(e, "webresourcetype");
            return new ComponentCandidate
            {
                Id = e.Id,
                Name = QueryHelper.String(e, "name"),
                SubType = type,
                SubTypeLabel = TypeName(type),
                Description = QueryHelper.String(e, "displayname"),
                ModifiedOn = e.GetAttributeValue<DateTime?>("modifiedon"),
                IsManaged = e.GetAttributeValue<bool?>("ismanaged"),
            };
        }

        public IReadOnlyList<ComponentCandidate> Search(IOrganizationService service, ComponentQuery scope, string text, int max)
        {
            var q = new QueryExpression("webresource")
            {
                ColumnSet = new ColumnSet("webresourceid", "name", "displayname", "webresourcetype", "modifiedon", "ismanaged"),
                TopCount = max,
            };
            q.AddOrder("name", OrderType.Ascending);
            if (!string.IsNullOrWhiteSpace(text))
            {
                var like = "%" + QueryHelper.Escape(text.Trim()) + "%";
                var either = q.Criteria.AddFilter(LogicalOperator.Or);
                either.AddCondition("name", ConditionOperator.Like, like);
                either.AddCondition("displayname", ConditionOperator.Like, like);
            }

            if (scope?.SubType != null)
            {
                q.Criteria.AddCondition("webresourcetype", ConditionOperator.Equal, scope.SubType.Value);
            }

            return service.RetrieveMultiple(q).Entities.Select(ToCandidate).ToList();
        }

        public IReadOnlyList<ComponentDefinition> Retrieve(IOrganizationService service, ComponentQuery query, NormalizationOptions options)
        {
            var q = new QueryExpression("webresource") { ColumnSet = new ColumnSet(Columns) };
            q.Criteria.AddCondition("name", ConditionOperator.Equal, query.Name?.Trim());
            return QueryHelper.ByIdOrKey(service, q, "webresourceid", query.PreferredId)
                .Select(e => Build(e, options))
                .ToList();
        }

        internal static ComponentDefinition Build(Entity e, NormalizationOptions options)
        {
            var type = QueryHelper.Option(e, "webresourcetype") ?? 0;
            var content = QueryHelper.String(e, "content");
            var header = new CanonicalBuilder()
                .Property("name", QueryHelper.String(e, "name"))
                .Property("type", TypeName(type))
                .Property("display name", QueryHelper.String(e, "displayname"));
            var display = new CanonicalBuilder()
                .Property("name", QueryHelper.String(e, "name"))
                .Property("type", TypeName(type))
                .Property("display name", QueryHelper.String(e, "displayname"));
            var items = new ItemList()
                .Property("Type", TypeName(type))
                .Property("Display name", QueryHelper.String(e, "displayname"));
            Func<string, string> lineKey = null;

            if (!TextTypes.Contains(type))
            {
                var bytes = string.IsNullOrEmpty(content) ? new byte[0] : Convert.FromBase64String(content);
                var fingerprint = VersionHasher.Hash(content ?? string.Empty);
                var summary = $"binary content, {bytes.Length:N0} bytes, sha256 {fingerprint}";
                header.Section("content", summary);
                display.Section("content", summary);
                items.Property("Size (bytes)", bytes.Length);
                items.Add("Content", "image", "#" + VersionHasher.ShortId(fingerprint), opaque: true);
            }
            else
            {
                var text = TextNormalizer.DecodeBase64Text(content);
                var tidy = TextNormalizer.Tidy(text);
                if (XmlTypes.Contains(type) && XmlCanonicalizer.IsWellFormed(tidy))
                {
                    var xml = XmlCanonicalizer.Canonicalize(tidy, new XmlRules { MaskAllGuids = options.MaskAllGuids });
                    header.Section("content", xml);
                    display.Section("content", xml);
                    AddResxItems(tidy, items);
                }
                else
                {
                    var ignoreWhitespace = options.IgnoreScriptWhitespace;
                    header.Section("content", ignoreWhitespace ? TextNormalizer.CollapseWhitespace(tidy) : tidy);
                    display.Section("content", tidy);
                    if (ignoreWhitespace)
                    {
                        lineKey = TextNormalizer.WhitespaceKey;
                    }
                }

                items.Property("Lines", tidy.Length == 0 ? 0 : tidy.Split('\n').Length);
                if (type == JavaScript)
                {
                    foreach (var function in ScriptAnalyzer.Functions(tidy))
                    {
                        items.Add("Function", function.Key, VersionHasher.Fingerprint(TextNormalizer.CollapseWhitespace(function.Value)), opaque: true);
                    }
                }
            }

            var definition = new ComponentDefinition(e.Id, QueryHelper.String(e, "name"), header.ToString(), items.Items, QueryHelper.Audit(e), display.ToString())
            {
                LineKey = lineKey,
            };
            definition.Extra["Web resource type"] = TypeName(type);
            return definition;
        }

        private static void AddResxItems(string xml, ItemList items)
        {
            var root = XmlCanonicalizer.Parse(xml);
            if (root == null || !root.IsNamed("root"))
            {
                return;
            }

            foreach (var data in root.ElementsNamed("data"))
            {
                items.Add("Resource string", data.Attr("name"), data.ElementsNamed("value").FirstOrDefault()?.Value ?? string.Empty);
            }
        }

        internal static string TypeName(int? type)
        {
            if (type == null)
            {
                return string.Empty;
            }

            return Types.TryGetValue(type.Value, out var name) ? name : "Type " + type.Value;
        }
    }
}
