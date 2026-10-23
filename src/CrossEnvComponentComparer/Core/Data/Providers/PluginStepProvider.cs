using System;
using System.Collections.Generic;
using System.Linq;
using CrossEnvComponentComparer.Core.Model;
using CrossEnvComponentComparer.Core.Normalize;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;

namespace CrossEnvComponentComparer.Core.Data.Providers
{
    /// <summary>Plugin steps (sdkmessageprocessingstep) with their images. Secure configuration is never read.</summary>
    public sealed class PluginStepProvider : IComponentProvider
    {
        private static readonly string[] Columns =
        {
            "sdkmessageprocessingstepid", "name", "description", "stage", "mode", "rank", "filteringattributes", "configuration",
            "statecode", "supporteddeployment", "asyncautodelete", "impersonatinguserid", "sdkmessageid", "eventhandler",
            "plugintypeid", "modifiedon", "modifiedby", "createdon", "ismanaged",
        };

        public ComponentTypeInfo Info { get; } = new ComponentTypeInfo
        {
            Type = ComponentType.PluginStep,
            DisplayName = "Plugin step",
            Description = "Plugin step registration: message, table, stage, mode, filtering attributes, configuration, run-as user and images.",
            Table = TableRequirement.Optional,
            NameLabel = "Step name",
            NameHint = "e.g. Contoso.Plugins.AccountPlugin: Update of account",
            RequiredTables = "plugin registrations (sdkmessageprocessingstep, sdkmessageprocessingstepimage)",
        };

        public IReadOnlyList<ComponentCandidate> Search(IOrganizationService service, ComponentQuery scope, string text, int max)
        {
            var q = BaseQuery(new ColumnSet("sdkmessageprocessingstepid", "name", "description", "modifiedon", "ismanaged"));
            q.TopCount = max;
            q.AddOrder("name", OrderType.Ascending);
            if (!string.IsNullOrWhiteSpace(text))
            {
                q.Criteria.AddCondition("name", ConditionOperator.Like, "%" + QueryHelper.Escape(text.Trim()) + "%");
            }

            if (!string.IsNullOrWhiteSpace(scope?.Table))
            {
                q.LinkEntities[0].LinkCriteria.AddCondition("primaryobjecttypecode", ConditionOperator.Equal, scope.Table.Trim().ToLowerInvariant());
            }

            return service.RetrieveMultiple(q).Entities.Select(e => new ComponentCandidate
            {
                Id = e.Id,
                Name = QueryHelper.String(e, "name"),
                Table = QueryHelper.Aliased(e, "filter.primaryobjecttypecode") as string,
                Description = QueryHelper.String(e, "description"),
                ModifiedOn = e.GetAttributeValue<DateTime?>("modifiedon"),
                IsManaged = e.GetAttributeValue<bool?>("ismanaged"),
            }).ToList();
        }

        public IReadOnlyList<ComponentDefinition> Retrieve(IOrganizationService service, ComponentQuery query, NormalizationOptions options)
        {
            var q = BaseQuery(new ColumnSet(Columns));
            q.Criteria.AddCondition("name", ConditionOperator.Equal, query.Name?.Trim());
            if (!string.IsNullOrWhiteSpace(query.Table))
            {
                q.LinkEntities[0].LinkCriteria.AddCondition("primaryobjecttypecode", ConditionOperator.Equal, query.Table.Trim().ToLowerInvariant());
            }

            return QueryHelper.ByIdOrKey(service, q, "sdkmessageprocessingstepid", query.PreferredId)
                .Select(step => Build(step, RetrieveImages(service, step.Id)))
                .ToList();
        }

        private static QueryExpression BaseQuery(ColumnSet columns)
        {
            var q = new QueryExpression("sdkmessageprocessingstep") { ColumnSet = columns };
            var filter = q.AddLink("sdkmessagefilter", "sdkmessagefilterid", "sdkmessagefilterid", JoinOperator.LeftOuter);
            filter.EntityAlias = "filter";
            filter.Columns = new ColumnSet("primaryobjecttypecode", "secondaryobjecttypecode");
            return q;
        }

        internal static List<Entity> RetrieveImages(IOrganizationService service, Guid stepId)
        {
            var q = new QueryExpression("sdkmessageprocessingstepimage")
            {
                ColumnSet = new ColumnSet("name", "entityalias", "imagetype", "attributes", "messagepropertyname"),
            };
            q.Criteria.AddCondition("sdkmessageprocessingstepid", ConditionOperator.Equal, stepId);
            return QueryHelper.RetrieveAll(service, q);
        }

        internal static ComponentDefinition Build(Entity step, IEnumerable<Entity> images)
        {
            var handler = QueryHelper.LookupName(step, "eventhandler") ?? QueryHelper.LookupName(step, "plugintypeid");
            var filtering = SplitList(QueryHelper.String(step, "filteringattributes"));
            var runAs = QueryHelper.LookupName(step, "impersonatinguserid") ?? "Calling user";
            var properties = new List<KeyValuePair<string, object>>
            {
                new KeyValuePair<string, object>("Event handler", handler),
                new KeyValuePair<string, object>("Message", QueryHelper.LookupName(step, "sdkmessageid")),
                new KeyValuePair<string, object>("Table", QueryHelper.Aliased(step, "filter.primaryobjecttypecode")),
                new KeyValuePair<string, object>("Secondary table", QueryHelper.Aliased(step, "filter.secondaryobjecttypecode")),
                new KeyValuePair<string, object>("Stage", StageName(QueryHelper.Option(step, "stage"))),
                new KeyValuePair<string, object>("Mode", QueryHelper.Option(step, "mode") == 1 ? "Asynchronous" : "Synchronous"),
                new KeyValuePair<string, object>("Execution order", step.GetAttributeValue<int?>("rank")),
                new KeyValuePair<string, object>("Unsecure configuration", QueryHelper.String(step, "configuration")),
                new KeyValuePair<string, object>("Run as", runAs),
                new KeyValuePair<string, object>("State", QueryHelper.Option(step, "statecode") == 1 ? "Disabled" : "Enabled"),
                new KeyValuePair<string, object>("Deployment", DeploymentName(QueryHelper.Option(step, "supporteddeployment"))),
                new KeyValuePair<string, object>("Delete async job if successful", step.GetAttributeValue<bool?>("asyncautodelete") ?? false),
                new KeyValuePair<string, object>("Description", QueryHelper.String(step, "description")),
            };

            var imageLines = images
                .Select(i => new
                {
                    Alias = QueryHelper.String(i, "entityalias") ?? QueryHelper.String(i, "name"),
                    Value = $"type={ImageTypeName(QueryHelper.Option(i, "imagetype"))}; property={QueryHelper.String(i, "messagepropertyname")}; " +
                            $"attributes={string.Join(",", SplitList(QueryHelper.String(i, "attributes")))}",
                })
                .OrderBy(i => i.Alias, StringComparer.Ordinal)
                .ToList();

            var builder = new CanonicalBuilder().Property("name", QueryHelper.String(step, "name"));
            foreach (var p in properties)
            {
                builder.Property(p.Key.ToLowerInvariant(), p.Value);
            }

            builder.Property("filtering attributes", string.Join(",", filtering));
            builder.Section("images", string.Join("\n", imageLines.Select(i => $"{i.Alias}: {i.Value}")));

            var items = new ItemList();
            foreach (var p in properties)
            {
                items.Property(p.Key, p.Value);
            }

            foreach (var attribute in filtering)
            {
                items.Add("Filtering attribute", attribute, string.Empty);
            }

            foreach (var image in imageLines)
            {
                items.Add("Image", image.Alias, image.Value);
            }

            var definition = new ComponentDefinition(step.Id, QueryHelper.String(step, "name"), builder.ToString(), items.Items, QueryHelper.Audit(step));
            definition.Extra["Stage"] = StageName(QueryHelper.Option(step, "stage"));
            return definition;
        }

        private static List<string> SplitList(string value)
        {
            return (value ?? string.Empty)
                .Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(s => s.Trim().ToLowerInvariant())
                .Where(s => s.Length > 0)
                .Distinct()
                .OrderBy(s => s, StringComparer.Ordinal)
                .ToList();
        }

        public static string StageName(int? stage)
        {
            switch (stage)
            {
                case 10:
                    return "Pre-validation";
                case 20:
                    return "Pre-operation";
                case 30:
                    return "Main operation";
                case 40:
                    return "Post-operation";
                case 50:
                    return "Post-operation (deprecated)";
                default:
                    return stage?.ToString() ?? string.Empty;
            }
        }

        private static string DeploymentName(int? value)
        {
            switch (value)
            {
                case 1:
                    return "Offline client only";
                case 2:
                    return "Server and offline";
                default:
                    return "Server";
            }
        }

        private static string ImageTypeName(int? value)
        {
            switch (value)
            {
                case 0:
                    return "Pre-image";
                case 1:
                    return "Post-image";
                case 2:
                    return "Both";
                default:
                    return value?.ToString() ?? string.Empty;
            }
        }
    }
}
