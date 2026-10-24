using System;
using System.Collections.Generic;
using System.Linq;
using CrossEnvComponentComparer.Core.Model;
using CrossEnvComponentComparer.Core.Normalize;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;

namespace CrossEnvComponentComparer.Core.Data.Providers
{
    /// <summary>Security roles (root business unit copy): every privilege and its access level.</summary>
    public sealed class SecurityRoleProvider : IComponentProvider
    {
        private static readonly string[] Actions = { "AppendTo", "Append", "Assign", "Create", "Delete", "Read", "Share", "Write" };

        private static readonly string[] Columns =
        {
            "roleid", "name", "isinherited", "roletemplateid", "modifiedon", "modifiedby", "createdon", "ismanaged",
        };

        public ComponentTypeInfo Info { get; } = new ComponentTypeInfo
        {
            Type = ComponentType.SecurityRole,
            DisplayName = "Security role",
            Description = "Security role privileges and access levels (User, Business Unit, Parent: Child BU, Organization).",
            Table = TableRequirement.None,
            NameLabel = "Role name",
            NameHint = "e.g. Salesperson",
            RequiredTables = "security roles (role, roleprivileges, privilege)",
            DetectPriority = 4,
            Aliases = new[] { "role", "securityrole", "security role" },
        };

        public IReadOnlyList<ComponentCandidate> FindByName(IOrganizationService service, string name, string table)
        {
            var q = new QueryExpression("role") { ColumnSet = new ColumnSet("roleid", "name", "modifiedon", "ismanaged"), TopCount = 5 };
            q.Criteria.AddCondition("name", ConditionOperator.Equal, name);
            q.Criteria.AddCondition("parentroleid", ConditionOperator.Null);
            return service.RetrieveMultiple(q).Entities.Select(e => new ComponentCandidate
            {
                Id = e.Id,
                Name = QueryHelper.String(e, "name"),
                ModifiedOn = e.GetAttributeValue<DateTime?>("modifiedon"),
                IsManaged = e.GetAttributeValue<bool?>("ismanaged"),
            }).ToList();
        }

        public IReadOnlyList<ComponentCandidate> Search(IOrganizationService service, ComponentQuery scope, string text, int max)
        {
            var q = new QueryExpression("role")
            {
                ColumnSet = new ColumnSet("roleid", "name", "modifiedon", "ismanaged"),
                TopCount = max,
            };
            q.AddOrder("name", OrderType.Ascending);
            q.Criteria.AddCondition("parentroleid", ConditionOperator.Null);
            if (!string.IsNullOrWhiteSpace(text))
            {
                q.Criteria.AddCondition("name", ConditionOperator.Like, "%" + QueryHelper.Escape(text.Trim()) + "%");
            }

            return service.RetrieveMultiple(q).Entities.Select(e => new ComponentCandidate
            {
                Id = e.Id,
                Name = QueryHelper.String(e, "name"),
                ModifiedOn = e.GetAttributeValue<DateTime?>("modifiedon"),
                IsManaged = e.GetAttributeValue<bool?>("ismanaged"),
            }).ToList();
        }

        public IReadOnlyList<ComponentDefinition> Retrieve(IOrganizationService service, ComponentQuery query, NormalizationOptions options)
        {
            var q = new QueryExpression("role") { ColumnSet = new ColumnSet(Columns) };
            q.Criteria.AddCondition("name", ConditionOperator.Equal, query.Name?.Trim());
            q.Criteria.AddCondition("parentroleid", ConditionOperator.Null);

            return QueryHelper.ByIdOrKey(service, q, "roleid", query.PreferredId)
                .Select(role => Build(role, RetrievePrivileges(service, role.Id)))
                .ToList();
        }

        internal static List<KeyValuePair<string, int>> RetrievePrivileges(IOrganizationService service, Guid roleId)
        {
            var q = new QueryExpression("roleprivileges") { ColumnSet = new ColumnSet("privilegedepthmask") };
            q.Criteria.AddCondition("roleid", ConditionOperator.Equal, roleId);
            var link = q.AddLink("privilege", "privilegeid", "privilegeid");
            link.EntityAlias = "p";
            link.Columns = new ColumnSet("name");

            return QueryHelper.RetrieveAll(service, q)
                .Select(e => new KeyValuePair<string, int>(
                    QueryHelper.Aliased(e, "p.name") as string ?? "(unknown privilege)",
                    e.GetAttributeValue<int?>("privilegedepthmask") ?? 0))
                .ToList();
        }

        internal static ComponentDefinition Build(Entity role, IEnumerable<KeyValuePair<string, int>> privileges)
        {
            var ordered = privileges
                .GroupBy(p => p.Key, StringComparer.OrdinalIgnoreCase)
                .Select(g => new KeyValuePair<string, int>(g.Key, g.Max(p => p.Value)))
                .OrderBy(p => p.Key, StringComparer.Ordinal)
                .ToList();
            var inheritance = QueryHelper.Option(role, "isinherited") == 0 ? "Team privileges only" : "Direct user access level and team privileges";

            var canonical = new CanonicalBuilder()
                .Property("name", QueryHelper.String(role, "name"))
                .Property("member privilege inheritance", inheritance)
                .Section("privileges", string.Join("\n", ordered.Select(p => $"{p.Key} = {DepthName(p.Value)}")))
                .ToString();

            var items = new ItemList().Property("Member privilege inheritance", inheritance);
            foreach (var p in ordered)
            {
                items.Add("Privilege", p.Key, DepthName(p.Value), FriendlyName(p.Key));
            }

            var definition = new ComponentDefinition(role.Id, QueryHelper.String(role, "name"), canonical, items.Items, QueryHelper.Audit(role));
            definition.Extra["Privileges"] = ordered.Count.ToString();
            return definition;
        }

        /// <summary>Highest access level in the depth mask (1 User, 2 BU, 4 Parent: Child BU, 8 Organization).</summary>
        public static string DepthName(int mask)
        {
            if ((mask & 8) != 0)
            {
                return "Organization";
            }

            if ((mask & 4) != 0)
            {
                return "Parent: Child Business Units";
            }

            if ((mask & 2) != 0)
            {
                return "Business Unit";
            }

            if ((mask & 1) != 0)
            {
                return "User";
            }

            return "None";
        }

        /// <summary>"prvReadAccount" → "Account › Read"; other privileges → name without "prv".</summary>
        public static string FriendlyName(string privilege)
        {
            if (string.IsNullOrEmpty(privilege) || !privilege.StartsWith("prv", StringComparison.Ordinal))
            {
                return privilege;
            }

            var rest = privilege.Substring(3);
            foreach (var action in Actions)
            {
                if (rest.StartsWith(action, StringComparison.Ordinal) && rest.Length > action.Length)
                {
                    return $"{rest.Substring(action.Length)} › {action}";
                }
            }

            return rest;
        }
    }
}
