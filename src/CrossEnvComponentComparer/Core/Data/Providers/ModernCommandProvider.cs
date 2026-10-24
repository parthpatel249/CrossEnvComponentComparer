using System;
using System.Collections.Generic;
using System.Linq;
using CrossEnvComponentComparer.Core.Model;
using CrossEnvComponentComparer.Core.Normalize;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;

namespace CrossEnvComponentComparer.Core.Data.Providers
{
    /// <summary>
    /// Modern commands (appaction): label, location, Power Fx or JavaScript action, visibility rules.
    /// All columns are read and system columns are excluded, so new platform columns are compared automatically.
    /// </summary>
    public sealed class ModernCommandProvider : IComponentProvider
    {
        private static readonly HashSet<string> SystemColumns = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "appactionid", "createdon", "createdby", "modifiedon", "modifiedby", "createdonbehalfby", "modifiedonbehalfby",
            "overwritetime", "solutionid", "supportingsolutionid", "componentstate", "componentidunique", "versionnumber",
            "ismanaged", "iscustomizable", "ownerid", "owningbusinessunit", "owninguser", "owningteam", "importsequencenumber",
            "overriddencreatedon", "timezoneruleversionnumber", "utcconversiontimezonecode", "organizationid",
        };

        public ComponentTypeInfo Info { get; } = new ComponentTypeInfo
        {
            Type = ComponentType.ModernCommand,
            DisplayName = "Command bar – modern command",
            Description = "Modern command (command designer): label, location, Power Fx or JavaScript action and visibility.",
            Table = TableRequirement.None,
            NameLabel = "Command unique name",
            NameHint = "e.g. new_Account|NoRelationship|Form|new_approve",
            RequiredTables = "modern commands (appaction)",
            DetectPriority = 6,
            Aliases = new[] { "modern", "moderncommand", "modern command", "appaction" },
        };

        public IReadOnlyList<ComponentCandidate> FindByName(IOrganizationService service, string name, string table)
        {
            var q = new QueryExpression("appaction") { ColumnSet = new ColumnSet("appactionid", "uniquename", "name", "modifiedon", "ismanaged"), TopCount = 10 };
            var either = q.Criteria.AddFilter(LogicalOperator.Or);
            either.AddCondition("uniquename", ConditionOperator.Equal, name);
            either.AddCondition("name", ConditionOperator.Equal, name);
            return service.RetrieveMultiple(q).Entities.Select(e => new ComponentCandidate
            {
                Id = e.Id,
                Name = QueryHelper.String(e, "uniquename") ?? QueryHelper.String(e, "name"),
                Description = QueryHelper.String(e, "name"),
                ModifiedOn = e.GetAttributeValue<DateTime?>("modifiedon"),
                IsManaged = e.GetAttributeValue<bool?>("ismanaged"),
            }).ToList();
        }

        public IReadOnlyList<ComponentCandidate> Search(IOrganizationService service, ComponentQuery scope, string text, int max)
        {
            var q = new QueryExpression("appaction") { ColumnSet = new ColumnSet(true), TopCount = max };
            q.AddOrder("name", OrderType.Ascending);
            if (!string.IsNullOrWhiteSpace(text))
            {
                var like = "%" + QueryHelper.Escape(text.Trim()) + "%";
                var either = q.Criteria.AddFilter(LogicalOperator.Or);
                either.AddCondition("name", ConditionOperator.Like, like);
                either.AddCondition("uniquename", ConditionOperator.Like, like);
            }

            return service.RetrieveMultiple(q).Entities.Select(e => new ComponentCandidate
            {
                Id = e.Id,
                Name = QueryHelper.String(e, "uniquename") ?? QueryHelper.String(e, "name"),
                Table = QueryHelper.String(e, "contextvalue"),
                Description = QueryHelper.String(e, "buttonlabeltext") ?? QueryHelper.String(e, "name"),
                ModifiedOn = e.GetAttributeValue<DateTime?>("modifiedon"),
                IsManaged = e.GetAttributeValue<bool?>("ismanaged"),
            }).ToList();
        }

        public IReadOnlyList<ComponentDefinition> Retrieve(IOrganizationService service, ComponentQuery query, NormalizationOptions options)
        {
            var q = new QueryExpression("appaction") { ColumnSet = new ColumnSet(true) };
            q.Criteria.AddCondition("uniquename", ConditionOperator.Equal, query.Name?.Trim());
            return QueryHelper.ByIdOrKey(service, q, "appactionid", query.PreferredId)
                .Select(e => Build(e, options))
                .ToList();
        }

        internal static ComponentDefinition Build(Entity e, NormalizationOptions options)
        {
            var builder = new CanonicalBuilder();
            var items = new ItemList();
            foreach (var attribute in e.Attributes.OrderBy(a => a.Key, StringComparer.Ordinal))
            {
                if (SystemColumns.Contains(attribute.Key) || attribute.Value is Guid)
                {
                    continue;
                }

                var value = QueryHelper.Format(attribute.Value);
                value = options.MaskAllGuids ? GuidMasker.Mask(value) : value;
                builder.Property(attribute.Key, value);
                items.Property(attribute.Key, value);
            }

            var name = QueryHelper.String(e, "uniquename") ?? QueryHelper.String(e, "name");
            return new ComponentDefinition(e.Id, name, builder.ToString(), items.Items, QueryHelper.Audit(e));
        }
    }
}
