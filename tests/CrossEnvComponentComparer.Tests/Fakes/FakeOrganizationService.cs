using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Crm.Sdk.Messages;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Messages;
using Microsoft.Xrm.Sdk.Query;

namespace CrossEnvComponentComparer.Tests.Fakes
{
    /// <summary>
    /// In-memory read-only Dataverse stand-in. Tables are lists of entities; queries are answered by
    /// simple equality filtering on QueryExpression conditions, or by a custom handler.
    /// </summary>
    public sealed class FakeOrganizationService : IOrganizationService
    {
        private readonly Dictionary<string, List<Entity>> tables = new Dictionary<string, List<Entity>>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, Func<OrganizationRequest, OrganizationResponse>> executeHandlers =
            new Dictionary<string, Func<OrganizationRequest, OrganizationResponse>>(StringComparer.OrdinalIgnoreCase);

        public FakeOrganizationService(string name)
        {
            Name = name;
        }

        public string Name { get; }

        public int CallCount { get; private set; }

        /// <summary>When set, every call throws this exception (simulates unreachable or no-access environments).</summary>
        public Func<Exception> FailWith { get; set; }

        /// <summary>Optional override for RetrieveMultiple (e.g. joined queries). Return null to fall back to the default handling.</summary>
        public Func<QueryBase, EntityCollection> QueryHandler { get; set; }

        public FakeOrganizationService Add(Entity entity)
        {
            if (!tables.TryGetValue(entity.LogicalName, out var list))
            {
                tables[entity.LogicalName] = list = new List<Entity>();
            }

            list.Add(entity);
            return this;
        }

        public FakeOrganizationService OnExecute(string requestName, Func<OrganizationRequest, OrganizationResponse> handler)
        {
            executeHandlers[requestName] = handler;
            return this;
        }

        public IEnumerable<Entity> Table(string logicalName)
        {
            return tables.TryGetValue(logicalName, out var list) ? list : Enumerable.Empty<Entity>();
        }

        public Entity Retrieve(string entityName, Guid id, ColumnSet columnSet)
        {
            Hit();
            var match = Table(entityName).FirstOrDefault(e => e.Id == id);
            if (match == null)
            {
                throw new InvalidOperationException($"{entityName} {id} does not exist");
            }

            return match;
        }

        public EntityCollection RetrieveMultiple(QueryBase query)
        {
            Hit();
            var handled = QueryHandler?.Invoke(query);
            if (handled != null)
            {
                return handled;
            }

            if (query is QueryExpression qe)
            {
                var rows = Table(qe.EntityName).Where(e => Matches(e, qe.Criteria));
                if (qe.TopCount.HasValue)
                {
                    rows = rows.Take(qe.TopCount.Value);
                }

                return new EntityCollection(rows.ToList()) { EntityName = qe.EntityName };
            }

            throw new NotSupportedException("Set QueryHandler to answer " + query.GetType().Name);
        }

        public OrganizationResponse Execute(OrganizationRequest request)
        {
            if (executeHandlers.TryGetValue(request.RequestName, out var handler))
            {
                Hit();
                return handler(request);
            }

            switch (request)
            {
                case WhoAmIRequest _:
                    Hit();
                    var who = new WhoAmIResponse();
                    who.Results["UserId"] = Guid.NewGuid();
                    return who;
                case RetrieveMultipleRequest rm:
                    var response = new RetrieveMultipleResponse();
                    response.Results["EntityCollection"] = RetrieveMultiple(rm.Query);
                    return response;
                default:
                    Hit();
                    throw new NotSupportedException(request.RequestName);
            }
        }

        public Guid Create(Entity entity)
        {
            Hit();
            throw new InvalidOperationException("Fake service must never receive writes.");
        }

        public void Update(Entity entity)
        {
            Hit();
            throw new InvalidOperationException("Fake service must never receive writes.");
        }

        public void Delete(string entityName, Guid id)
        {
            Hit();
            throw new InvalidOperationException("Fake service must never receive writes.");
        }

        public void Associate(string entityName, Guid entityId, Relationship relationship, EntityReferenceCollection relatedEntities)
        {
            Hit();
            throw new InvalidOperationException("Fake service must never receive writes.");
        }

        public void Disassociate(string entityName, Guid entityId, Relationship relationship, EntityReferenceCollection relatedEntities)
        {
            Hit();
            throw new InvalidOperationException("Fake service must never receive writes.");
        }

        private void Hit()
        {
            CallCount++;
            var failure = FailWith?.Invoke();
            if (failure != null)
            {
                throw failure;
            }
        }

        private static bool Matches(Entity e, FilterExpression filter)
        {
            if (filter == null)
            {
                return true;
            }

            var conditionResults = filter.Conditions.Select(c => Matches(e, c));
            var nestedResults = filter.Filters.Select(f => Matches(e, f));
            var all = conditionResults.Concat(nestedResults).ToList();
            if (all.Count == 0)
            {
                return true;
            }

            return filter.FilterOperator == LogicalOperator.And ? all.All(x => x) : all.Any(x => x);
        }

        private static bool Matches(Entity e, ConditionExpression c)
        {
            e.Attributes.TryGetValue(c.AttributeName, out var raw);
            var value = Unwrap(raw);
            switch (c.Operator)
            {
                case ConditionOperator.Equal:
                    return ValueEquals(value, c.Values.FirstOrDefault());
                case ConditionOperator.NotEqual:
                    return !ValueEquals(value, c.Values.FirstOrDefault());
                case ConditionOperator.In:
                    return c.Values.Any(v => ValueEquals(value, v));
                case ConditionOperator.Null:
                    return value == null;
                case ConditionOperator.NotNull:
                    return value != null;
                case ConditionOperator.Like:
                    var pattern = (c.Values.FirstOrDefault() as string ?? string.Empty).Trim('%');
                    return value is string s && s.IndexOf(pattern, StringComparison.OrdinalIgnoreCase) >= 0;
                default:
                    throw new NotSupportedException("Fake does not support operator " + c.Operator);
            }
        }

        private static object Unwrap(object value)
        {
            switch (value)
            {
                case OptionSetValue o:
                    return o.Value;
                case EntityReference r:
                    return r.Id;
                case AliasedValue a:
                    return Unwrap(a.Value);
                default:
                    return value;
            }
        }

        private static bool ValueEquals(object actual, object expected)
        {
            if (actual is string s && expected is string t)
            {
                return string.Equals(s, t, StringComparison.OrdinalIgnoreCase);
            }

            if (actual == null || expected == null)
            {
                return actual == null && expected == null;
            }

            if (actual is int i && expected is int j)
            {
                return i == j;
            }

            return Equals(actual, expected) || string.Equals(actual.ToString(), expected.ToString(), StringComparison.OrdinalIgnoreCase);
        }
    }
}
