using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;
using CrossEnvComponentComparer.Core.Compare;
using CrossEnvComponentComparer.Core.Model;
using CrossEnvComponentComparer.Core.Normalize;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;
using Newtonsoft.Json.Linq;

namespace CrossEnvComponentComparer.Core.Data.Providers
{
    /// <summary>
    /// Processes (workflow table, definitions only): classic workflows, actions, business rules,
    /// business process flows and solution-aware cloud flows.
    /// </summary>
    public sealed class ProcessProvider : IComponentProvider
    {
        private static readonly Dictionary<int, string> Categories = new Dictionary<int, string>
        {
            [0] = "Classic workflow",
            [2] = "Business rule",
            [3] = "Action",
            [4] = "Business process flow",
            [5] = "Cloud flow",
            [6] = "Desktop flow",
            [1] = "Dialog",
        };

        private static readonly string[] Columns =
        {
            "workflowid", "name", "uniquename", "category", "primaryentity", "mode", "scope", "statecode", "triggeroncreate",
            "triggerondelete", "triggeronupdateattributelist", "ondemand", "subprocess", "runas", "xaml", "clientdata", "description",
            "createstage", "updatestage", "deletestage", "modifiedon", "modifiedby", "createdon", "ismanaged",
        };

        private static readonly string[] NestedActionContainers = { "actions", "else", "cases", "default" };

        public ComponentTypeInfo Info { get; } = new ComponentTypeInfo
        {
            Type = ComponentType.Process,
            DisplayName = "Workflow / process",
            Description = "Classic workflow, action, business rule (validation rules), business process flow or cloud flow: steps, conditions, triggers and state.",
            Table = TableRequirement.Optional,
            NameLabel = "Process name",
            NameHint = "e.g. Account - Set credit limit",
            SubTypeLabel = "Category",
            SubTypes = Categories.Select(c => new SubTypeOption(c.Key, c.Value)).ToList(),
            RequiredTables = "processes (workflow)",
            DetectPriority = 2,
            Aliases = new[] { "process", "workflow", "flow", "cloudflow", "businessrule", "business rule", "br", "action", "bpf" },
        };

        public IReadOnlyList<ComponentCandidate> FindByName(IOrganizationService service, string name, string table)
        {
            var q = new QueryExpression("workflow")
            {
                ColumnSet = new ColumnSet("workflowid", "name", "category", "primaryentity", "description", "modifiedon", "ismanaged"),
                TopCount = 20,
            };
            q.Criteria.AddCondition("type", ConditionOperator.Equal, 1);
            q.Criteria.AddCondition("name", ConditionOperator.Equal, name);
            if (!string.IsNullOrWhiteSpace(table))
            {
                q.Criteria.AddCondition("primaryentity", ConditionOperator.Equal, table.Trim().ToLowerInvariant());
            }

            return service.RetrieveMultiple(q).Entities.Select(ToCandidate).ToList();
        }

        private static ComponentCandidate ToCandidate(Entity e)
        {
            var category = QueryHelper.Option(e, "category");
            return new ComponentCandidate
            {
                Id = e.Id,
                Name = QueryHelper.String(e, "name"),
                Table = QueryHelper.String(e, "primaryentity"),
                SubType = category,
                SubTypeLabel = CategoryName(category),
                Description = QueryHelper.String(e, "description"),
                ModifiedOn = e.GetAttributeValue<DateTime?>("modifiedon"),
                IsManaged = e.GetAttributeValue<bool?>("ismanaged"),
            };
        }

        public IReadOnlyList<ComponentCandidate> Search(IOrganizationService service, ComponentQuery scope, string text, int max)
        {
            var q = new QueryExpression("workflow")
            {
                ColumnSet = new ColumnSet("workflowid", "name", "category", "primaryentity", "description", "modifiedon", "ismanaged"),
                TopCount = max,
            };
            q.AddOrder("name", OrderType.Ascending);
            q.Criteria.AddCondition("type", ConditionOperator.Equal, 1);
            if (!string.IsNullOrWhiteSpace(text))
            {
                q.Criteria.AddCondition("name", ConditionOperator.Like, "%" + QueryHelper.Escape(text.Trim()) + "%");
            }

            if (scope?.SubType != null)
            {
                q.Criteria.AddCondition("category", ConditionOperator.Equal, scope.SubType.Value);
            }

            if (!string.IsNullOrWhiteSpace(scope?.Table))
            {
                q.Criteria.AddCondition("primaryentity", ConditionOperator.Equal, scope.Table.Trim().ToLowerInvariant());
            }

            return service.RetrieveMultiple(q).Entities.Select(ToCandidate).ToList();
        }

        public IReadOnlyList<ComponentDefinition> Retrieve(IOrganizationService service, ComponentQuery query, NormalizationOptions options)
        {
            var q = new QueryExpression("workflow") { ColumnSet = new ColumnSet(Columns) };
            q.Criteria.AddCondition("type", ConditionOperator.Equal, 1);
            q.Criteria.AddCondition("name", ConditionOperator.Equal, query.Name?.Trim());
            if (query.SubType.HasValue)
            {
                q.Criteria.AddCondition("category", ConditionOperator.Equal, query.SubType.Value);
            }

            if (!string.IsNullOrWhiteSpace(query.Table))
            {
                q.Criteria.AddCondition("primaryentity", ConditionOperator.Equal, query.Table.Trim().ToLowerInvariant());
            }

            return QueryHelper.ByIdOrKey(service, q, "workflowid", query.PreferredId)
                .Select(e => Build(e, options))
                .ToList();
        }

        internal static ComponentDefinition Build(Entity e, NormalizationOptions options)
        {
            var category = QueryHelper.Option(e, "category");
            var updateAttributes = (QueryHelper.String(e, "triggeronupdateattributelist") ?? string.Empty)
                .Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(a => a.Trim().ToLowerInvariant())
                .Distinct()
                .OrderBy(a => a, StringComparer.Ordinal)
                .ToList();

            var properties = new List<KeyValuePair<string, object>>
            {
                new KeyValuePair<string, object>("Category", CategoryName(category)),
                new KeyValuePair<string, object>("Unique name", QueryHelper.String(e, "uniquename")),
                new KeyValuePair<string, object>("Table", QueryHelper.String(e, "primaryentity")),
                new KeyValuePair<string, object>("State", QueryHelper.Option(e, "statecode") == 1 ? "Activated" : QueryHelper.Option(e, "statecode") == 2 ? "Suspended" : "Draft"),
                new KeyValuePair<string, object>("Mode", QueryHelper.Option(e, "mode") == 1 ? "Real-time" : "Background"),
                new KeyValuePair<string, object>("Scope", ScopeName(QueryHelper.Option(e, "scope"))),
                new KeyValuePair<string, object>("Run as", QueryHelper.Option(e, "runas") == 0 ? "Owner" : "Calling user"),
                new KeyValuePair<string, object>("On demand", e.GetAttributeValue<bool?>("ondemand") ?? false),
                new KeyValuePair<string, object>("Child process", e.GetAttributeValue<bool?>("subprocess") ?? false),
                new KeyValuePair<string, object>("Trigger on create", e.GetAttributeValue<bool?>("triggeroncreate") ?? false),
                new KeyValuePair<string, object>("Trigger on delete", e.GetAttributeValue<bool?>("triggerondelete") ?? false),
                new KeyValuePair<string, object>("Create stage", PluginStepProvider.StageName(QueryHelper.Option(e, "createstage"))),
                new KeyValuePair<string, object>("Update stage", PluginStepProvider.StageName(QueryHelper.Option(e, "updatestage"))),
                new KeyValuePair<string, object>("Delete stage", PluginStepProvider.StageName(QueryHelper.Option(e, "deletestage"))),
                new KeyValuePair<string, object>("Description", QueryHelper.String(e, "description")),
            };

            var builder = new CanonicalBuilder().Property("name", QueryHelper.String(e, "name"));
            var items = new ItemList();
            foreach (var p in properties)
            {
                builder.Property(p.Key.ToLowerInvariant(), p.Value);
                items.Property(p.Key, p.Value);
            }

            builder.Property("trigger on update of", string.Join(",", updateAttributes));
            foreach (var attribute in updateAttributes)
            {
                items.Add("Trigger attribute", attribute, string.Empty);
            }

            var clientData = QueryHelper.String(e, "clientdata");
            var xaml = QueryHelper.String(e, "xaml");
            if (category == 5 && !string.IsNullOrWhiteSpace(clientData))
            {
                var rules = FlowRules(options);
                builder.Section("definition", JsonCanonicalizer.Canonicalize(clientData, rules));
                ExtractFlowItems(clientData, rules, items);
            }
            else if (!string.IsNullOrWhiteSpace(xaml))
            {
                var rules = XamlRules(options);
                var root = XmlCanonicalizer.Parse(xaml);
                builder.Section("xaml", XmlCanonicalizer.Canonicalize(root, rules));
                ExtractXamlItems(root, rules, items);
            }
            else if (!string.IsNullOrWhiteSpace(clientData))
            {
                builder.Section("definition", JsonCanonicalizer.Canonicalize(clientData, FlowRules(options)));
            }

            var definition = new ComponentDefinition(e.Id, QueryHelper.String(e, "name"), builder.ToString(), items.Items, QueryHelper.Audit(e));
            definition.Extra["Category"] = CategoryName(category);
            return definition;
        }

        internal static XmlRules XamlRules(NormalizationOptions options)
        {
            return new XmlRules
            {
                MaskAllGuids = options.MaskAllGuids,
                MaskGuidAttribute = (el, a) => options.MaskLayoutIds
                                              && (a.Name.LocalName == "Name" || a.Name.LocalName.EndsWith("Id", StringComparison.Ordinal))
                                              && !a.Name.LocalName.Equals("StageId", StringComparison.OrdinalIgnoreCase),
            };
        }

        internal static JsonRules FlowRules(NormalizationOptions options)
        {
            var rules = new JsonRules { MaskAllGuids = options.MaskAllGuids };

            // A connection name points to a connection instance that only exists in one environment.
            rules.MaskProperties.Add("connectionName");
            if (options.MaskLayoutIds)
            {
                rules.MaskProperties.Add("operationMetadataId");
            }

            return rules;
        }

        /// <summary>Steps are elements with a DisplayName; each step's fingerprint excludes nested steps.</summary>
        private static void ExtractXamlItems(XElement root, XmlRules rules, ItemList items)
        {
            if (root == null)
            {
                return;
            }

            foreach (var step in root.DescendantsAndSelf().Where(d => !string.IsNullOrEmpty(d.Attr("DisplayName"))))
            {
                var own = new XElement(step);
                foreach (var nested in own.Descendants().Where(d => !string.IsNullOrEmpty(d.Attr("DisplayName"))).ToList())
                {
                    nested.ReplaceWith(new XElement("step", new XAttribute("name", nested.Attr("DisplayName"))));
                }

                items.Add("Step", step.Attr("DisplayName"), $"{step.Name.LocalName} {VersionHasher.Fingerprint(XmlCanonicalizer.Canonicalize(own, rules))}", opaque: true);
            }
        }

        private static void ExtractFlowItems(string clientData, JsonRules rules, ItemList items)
        {
            JToken root;
            try
            {
                root = JsonCanonicalizer.Normalize(JsonCanonicalizer.Parse(clientData), rules);
            }
            catch (Exception)
            {
                return;
            }

            var definition = root.SelectToken("properties.definition") ?? root.SelectToken("definition");
            if (definition == null)
            {
                return;
            }

            foreach (var trigger in (definition["triggers"] as JObject)?.Properties() ?? Enumerable.Empty<JProperty>())
            {
                items.Add("Trigger", trigger.Name, $"{trigger.Value["type"]} {VersionHasher.Fingerprint(trigger.Value.ToString())}", opaque: true);
            }

            AddActions(definition["actions"] as JObject, items);
        }

        private static void AddActions(JObject actions, ItemList items)
        {
            if (actions == null)
            {
                return;
            }

            foreach (var action in actions.Properties())
            {
                var own = (JObject)action.Value.DeepClone();
                foreach (var container in NestedActionContainers)
                {
                    own.Remove(container);
                }

                items.Add("Action", action.Name, $"{action.Value["type"]} {VersionHasher.Fingerprint(own.ToString())}", opaque: true);

                var value = action.Value as JObject;
                AddActions(value?["actions"] as JObject, items);
                AddActions(value?["else"]?["actions"] as JObject, items);
                AddActions(value?["default"]?["actions"] as JObject, items);
                foreach (var branch in (value?["cases"] as JObject)?.Properties() ?? Enumerable.Empty<JProperty>())
                {
                    AddActions(branch.Value["actions"] as JObject, items);
                }
            }
        }

        public static string CategoryName(int? category)
        {
            if (category == null)
            {
                return string.Empty;
            }

            return Categories.TryGetValue(category.Value, out var name) ? name : "Category " + category.Value;
        }

        private static string ScopeName(int? scope)
        {
            switch (scope)
            {
                case 1:
                    return "User";
                case 2:
                    return "Business Unit";
                case 3:
                    return "Parent: Child Business Units";
                case 4:
                    return "Organization";
                default:
                    return scope?.ToString() ?? string.Empty;
            }
        }
    }
}
