using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;
using CrossEnvComponentComparer.Core.Model;
using CrossEnvComponentComparer.Core.Normalize;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;

namespace CrossEnvComponentComparer.Core.Data.Providers
{
    /// <summary>System views (savedquery): columns, filters, sort order and linked tables.</summary>
    public sealed class ViewProvider : IComponentProvider
    {
        private static readonly Dictionary<int, string> QueryTypes = new Dictionary<int, string>
        {
            [0] = "Public",
            [1] = "Advanced Find",
            [2] = "Associated",
            [4] = "Quick Find",
            [64] = "Lookup",
            [8192] = "Offline template",
            [16384] = "Custom",
        };

        private static readonly string[] Columns =
        {
            "savedqueryid", "name", "returnedtypecode", "fetchxml", "layoutxml", "querytype", "isdefault", "isquickfindquery",
            "description", "modifiedon", "modifiedby", "createdon", "ismanaged",
        };

        public ComponentTypeInfo Info { get; } = new ComponentTypeInfo
        {
            Type = ComponentType.View,
            DisplayName = "View",
            Description = "System view: columns, filter conditions, sort order and linked tables.",
            Table = TableRequirement.Required,
            NameLabel = "View name",
            NameHint = "e.g. Active Accounts",
            SubTypeLabel = "View type",
            SubTypes = QueryTypes.Select(t => new SubTypeOption(t.Key, t.Value)).ToList(),
            RequiredTables = "views (savedquery)",
            DetectPriority = 1,
            Aliases = new[] { "view", "savedquery" },
        };

        public IReadOnlyList<ComponentCandidate> FindByName(IOrganizationService service, string name, string table)
        {
            var q = new QueryExpression("savedquery")
            {
                ColumnSet = new ColumnSet("savedqueryid", "name", "returnedtypecode", "querytype", "description", "modifiedon", "ismanaged"),
                TopCount = 20,
            };
            q.Criteria.AddCondition("name", ConditionOperator.Equal, name);
            if (!string.IsNullOrWhiteSpace(table))
            {
                q.Criteria.AddCondition("returnedtypecode", ConditionOperator.Equal, table.Trim().ToLowerInvariant());
            }

            return service.RetrieveMultiple(q).Entities.Select(ToCandidate)
                .OrderBy(c => c.SubType == 0 ? 0 : 1)
                .ToList();
        }

        private static ComponentCandidate ToCandidate(Entity e)
        {
            var type = QueryHelper.Option(e, "querytype");
            return new ComponentCandidate
            {
                Id = e.Id,
                Name = QueryHelper.String(e, "name"),
                Table = QueryHelper.String(e, "returnedtypecode"),
                SubType = type,
                SubTypeLabel = TypeName(type),
                Description = QueryHelper.String(e, "description"),
                ModifiedOn = e.GetAttributeValue<DateTime?>("modifiedon"),
                IsManaged = e.GetAttributeValue<bool?>("ismanaged"),
            };
        }

        public IReadOnlyList<ComponentCandidate> Search(IOrganizationService service, ComponentQuery scope, string text, int max)
        {
            var q = new QueryExpression("savedquery")
            {
                ColumnSet = new ColumnSet("savedqueryid", "name", "returnedtypecode", "querytype", "description", "modifiedon", "ismanaged"),
                TopCount = max,
            };
            q.AddOrder("returnedtypecode", OrderType.Ascending);
            q.AddOrder("name", OrderType.Ascending);
            if (!string.IsNullOrWhiteSpace(scope?.Table))
            {
                q.Criteria.AddCondition("returnedtypecode", ConditionOperator.Equal, scope.Table.Trim().ToLowerInvariant());
            }

            if (!string.IsNullOrWhiteSpace(text))
            {
                q.Criteria.AddCondition("name", ConditionOperator.Like, "%" + QueryHelper.Escape(text.Trim()) + "%");
            }

            if (scope?.SubType != null)
            {
                q.Criteria.AddCondition("querytype", ConditionOperator.Equal, scope.SubType.Value);
            }

            return service.RetrieveMultiple(q).Entities.Select(ToCandidate).ToList();
        }

        public IReadOnlyList<ComponentDefinition> Retrieve(IOrganizationService service, ComponentQuery query, NormalizationOptions options)
        {
            var q = new QueryExpression("savedquery") { ColumnSet = new ColumnSet(Columns) };
            if (!string.IsNullOrWhiteSpace(query.Table))
            {
                q.Criteria.AddCondition("returnedtypecode", ConditionOperator.Equal, query.Table.Trim().ToLowerInvariant());
            }

            q.Criteria.AddCondition("name", ConditionOperator.Equal, query.Name?.Trim());
            if (query.SubType.HasValue)
            {
                q.Criteria.AddCondition("querytype", ConditionOperator.Equal, query.SubType.Value);
            }

            return QueryHelper.ByIdOrKey(service, q, "savedqueryid", query.PreferredId)
                .Select(e => Build(e, options))
                .ToList();
        }

        internal static ComponentDefinition Build(Entity e, NormalizationOptions options)
        {
            var type = QueryHelper.Option(e, "querytype");
            var fetchXml = QueryHelper.String(e, "fetchxml");
            var layoutXml = QueryHelper.String(e, "layoutxml");
            var canonical = new CanonicalBuilder()
                .Property("name", QueryHelper.String(e, "name"))
                .Property("table", QueryHelper.String(e, "returnedtypecode"))
                .Property("type", TypeName(type))
                .Property("default", e.GetAttributeValue<bool?>("isdefault") ?? false)
                .Property("quick find", e.GetAttributeValue<bool?>("isquickfindquery") ?? false)
                .Property("description", QueryHelper.String(e, "description"))
                .Section("fetchxml", XmlCanonicalizer.Canonicalize(fetchXml, FetchRules(options)))
                .Section("layoutxml", XmlCanonicalizer.Canonicalize(layoutXml, LayoutRules(options)))
                .ToString();

            var items = new ItemList()
                .Property("View type", TypeName(type))
                .Property("Default view", e.GetAttributeValue<bool?>("isdefault") ?? false)
                .Property("Quick find view", e.GetAttributeValue<bool?>("isquickfindquery") ?? false)
                .Property("Description", QueryHelper.String(e, "description"));
            ExtractLayout(XmlCanonicalizer.Parse(layoutXml), items);
            ExtractFetch(XmlCanonicalizer.Parse(fetchXml), items, options);

            var definition = new ComponentDefinition(e.Id, QueryHelper.String(e, "name"), canonical, items.Items, QueryHelper.Audit(e));
            definition.Extra["View type"] = TypeName(type);
            return definition;
        }

        internal static XmlRules FetchRules(NormalizationOptions options)
        {
            return new XmlRules
            {
                MaskAllGuids = options.MaskAllGuids,
                // uiname is the display name of a referenced record at the time the filter was saved: noise.
                DropAttribute = (el, a) => a.Name.LocalName.Equals("uiname", StringComparison.OrdinalIgnoreCase),
                UnorderedChild = el => el.IsNamed("attribute"),
            };
        }

        internal static XmlRules LayoutRules(NormalizationOptions options)
        {
            return new XmlRules
            {
                MaskAllGuids = options.MaskAllGuids,
                // The object type code of custom tables differs between environments.
                DropAttribute = (el, a) => el.IsNamed("grid") && a.Name.LocalName.Equals("object", StringComparison.OrdinalIgnoreCase),
            };
        }

        private static void ExtractLayout(XElement grid, ItemList items)
        {
            if (grid == null)
            {
                return;
            }

            var cells = grid.DescendantsNamed("cell").ToList();
            items.Property("Column order", string.Join(", ", cells.Select(c => c.Attr("name"))));
            foreach (var cell in cells)
            {
                var hidden = cell.Attr("ishidden") == "1" || string.Equals(cell.Attr("ishidden"), "true", StringComparison.OrdinalIgnoreCase);
                items.Add("Column", cell.Attr("name"), $"width={cell.Attr("width")}{(hidden ? "; hidden" : string.Empty)}");
            }
        }

        private static void ExtractFetch(XElement fetch, ItemList items, NormalizationOptions options)
        {
            var root = fetch?.ElementsNamed("entity").FirstOrDefault();
            if (root == null)
            {
                return;
            }

            items.Property("Sort order", string.Join(", ", root.ElementsNamed("order")
                .Select(o => o.Attr("attribute") + (o.Attr("descending") == "true" ? " desc" : " asc"))));
            items.Property("Distinct", fetch.Attr("distinct") ?? "false");
            ExtractEntity(root, root.Attr("name"), items, options);
        }

        private static void ExtractEntity(XElement entity, string path, ItemList items, NormalizationOptions options)
        {
            foreach (var condition in entity.ElementsNamed("filter").SelectMany(f => f.DescendantsNamed("condition")))
            {
                var attribute = (string.IsNullOrEmpty(condition.Attr("entityname")) ? path : condition.Attr("entityname")) + "." + condition.Attr("attribute");
                var values = new[] { condition.Attr("value") }
                    .Concat(condition.ElementsNamed("value").Select(v => v.Value))
                    .Where(v => !string.IsNullOrEmpty(v))
                    .Select(v => options.MaskAllGuids ? GuidMasker.Mask(v) : GuidMasker.Canonicalize(v));
                items.Add("Filter", $"{attribute} {condition.Attr("operator")}", string.Join(", ", values));
            }

            foreach (var link in entity.ElementsNamed("link-entity"))
            {
                var alias = link.Attr("alias") ?? link.Attr("name");
                items.Add("Linked table", path + "→" + alias,
                    $"{link.Attr("name")} on {link.Attr("from")} = {link.Attr("to")}; {link.Attr("link-type") ?? "inner"}");
                ExtractEntity(link, alias, items, options);
            }
        }

        internal static string TypeName(int? type)
        {
            if (type == null)
            {
                return string.Empty;
            }

            return QueryTypes.TryGetValue(type.Value, out var name) ? name : "Type " + type.Value;
        }
    }
}
