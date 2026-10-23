using System;
using System.Collections.Generic;
using System.Linq;
using CrossEnvComponentComparer.Core.Model;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;

namespace CrossEnvComponentComparer.Core.Data
{
    internal static class QueryHelper
    {
        public const int PageSize = 5000;

        /// <summary>Retrieves every page of a query.</summary>
        public static List<Entity> RetrieveAll(IOrganizationService service, QueryExpression query, int maxRecords = 100000)
        {
            var all = new List<Entity>();
            if (query.TopCount.HasValue)
            {
                all.AddRange(service.RetrieveMultiple(query).Entities);
                return all;
            }

            query.PageInfo = new PagingInfo { Count = PageSize, PageNumber = 1 };
            while (true)
            {
                var page = service.RetrieveMultiple(query);
                all.AddRange(page.Entities);
                if (!page.MoreRecords || all.Count >= maxRecords)
                {
                    return all;
                }

                query.PageInfo.PageNumber++;
                query.PageInfo.PagingCookie = page.PagingCookie;
            }
        }

        /// <summary>
        /// Exact match by id when the preferred id exists here, otherwise by the natural key. If the environment's
        /// platform version lacks one of the requested columns, the query is retried with all columns.
        /// </summary>
        public static List<Entity> ByIdOrKey(IOrganizationService service, QueryExpression byKey, string idAttribute, Guid? preferredId)
        {
            try
            {
                return ByIdOrKeyCore(service, byKey, idAttribute, preferredId);
            }
            catch (System.ServiceModel.FaultException<OrganizationServiceFault> fault) when (fault.Detail?.ErrorCode == UnknownAttribute && !byKey.ColumnSet.AllColumns)
            {
                byKey.ColumnSet = new ColumnSet(true);
                return ByIdOrKeyCore(service, byKey, idAttribute, preferredId);
            }
        }

        private const int UnknownAttribute = unchecked((int)0x80041103);

        private static List<Entity> ByIdOrKeyCore(IOrganizationService service, QueryExpression byKey, string idAttribute, Guid? preferredId)
        {
            if (preferredId.HasValue)
            {
                var byId = new QueryExpression(byKey.EntityName) { ColumnSet = byKey.ColumnSet, TopCount = 2 };
                byId.LinkEntities.AddRange(byKey.LinkEntities);
                byId.Criteria.AddCondition(idAttribute, ConditionOperator.Equal, preferredId.Value);
                var hits = service.RetrieveMultiple(byId).Entities.ToList();
                if (hits.Count > 0)
                {
                    return hits;
                }
            }

            return RetrieveAll(service, byKey);
        }

        public static string Escape(string likeText)
        {
            return (likeText ?? string.Empty).Replace("[", "[[]").Replace("%", "[%]").Replace("_", "[_]");
        }

        public static AuditInfo Audit(Entity e)
        {
            return new AuditInfo
            {
                ModifiedOn = e.GetAttributeValue<DateTime?>("modifiedon"),
                ModifiedBy = e.GetAttributeValue<EntityReference>("modifiedby")?.Name
                             ?? (e.FormattedValues.TryGetValue("modifiedby", out var by) ? by : null),
                CreatedOn = e.GetAttributeValue<DateTime?>("createdon"),
                IsManaged = e.Contains("ismanaged") ? e.GetAttributeValue<bool>("ismanaged") : (bool?)null,
            };
        }

        public static string String(Entity e, string attribute)
        {
            return e.GetAttributeValue<string>(attribute);
        }

        public static int? Option(Entity e, string attribute)
        {
            if (!e.Contains(attribute) || e[attribute] == null)
            {
                return null;
            }

            switch (e[attribute])
            {
                case OptionSetValue o:
                    return o.Value;
                case int i:
                    return i;
                case AliasedValue a when a.Value is OptionSetValue ao:
                    return ao.Value;
                case AliasedValue a when a.Value is int ai:
                    return ai;
                default:
                    return null;
            }
        }

        public static object Aliased(Entity e, string alias)
        {
            return e.Contains(alias) && e[alias] is AliasedValue a ? a.Value : null;
        }

        public static string LookupName(Entity e, string attribute)
        {
            return e.GetAttributeValue<EntityReference>(attribute)?.Name;
        }

        /// <summary>Formats any SDK attribute value for canonical text (stable, culture-invariant).</summary>
        public static string Format(object value)
        {
            switch (value)
            {
                case null:
                    return string.Empty;
                case AliasedValue a:
                    return Format(a.Value);
                case EntityReference r:
                    return string.IsNullOrEmpty(r.Name) ? r.LogicalName + ":" + r.Id.ToString("D") : r.Name;
                case OptionSetValue o:
                    return o.Value.ToString(System.Globalization.CultureInfo.InvariantCulture);
                case OptionSetValueCollection oc:
                    return string.Join(",", oc.Select(o => o.Value).OrderBy(v => v));
                case Money m:
                    return m.Value.ToString(System.Globalization.CultureInfo.InvariantCulture);
                case bool b:
                    return b ? "true" : "false";
                case DateTime d:
                    return d.ToUniversalTime().ToString("o", System.Globalization.CultureInfo.InvariantCulture);
                case Guid g:
                    return g.ToString("D");
                case IFormattable f:
                    return f.ToString(null, System.Globalization.CultureInfo.InvariantCulture);
                default:
                    return value.ToString();
            }
        }
    }
}
