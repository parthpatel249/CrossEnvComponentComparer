using System;
using System.Collections.Generic;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;

namespace CrossEnvComponentComparer.Core.Data
{
    /// <summary>
    /// Wraps an <see cref="IOrganizationService"/> so that nothing can ever be written to an environment.
    /// Every service used by the tool goes through this wrapper.
    /// </summary>
    public sealed class ReadOnlyOrganizationService : IOrganizationService
    {
        /// <summary>The only Execute messages the tool is allowed to send. All of them are reads.</summary>
        public static readonly IReadOnlyCollection<string> AllowedRequests = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "RetrieveMultiple",
            "Retrieve",
            "WhoAmI",
            "RetrieveVersion",
            "RetrieveEntity",
            "RetrieveAttribute",
            "RetrieveEntityRibbon",
            "RetrieveApplicationRibbon",
            "RetrieveRolePrivilegesRole",
            "RetrieveCurrentOrganization",
        };

        private readonly IOrganizationService inner;

        public ReadOnlyOrganizationService(IOrganizationService inner)
        {
            this.inner = inner ?? throw new ArgumentNullException(nameof(inner));
        }

        public Entity Retrieve(string entityName, Guid id, ColumnSet columnSet)
        {
            return inner.Retrieve(entityName, id, columnSet);
        }

        public EntityCollection RetrieveMultiple(QueryBase query)
        {
            return inner.RetrieveMultiple(query);
        }

        public OrganizationResponse Execute(OrganizationRequest request)
        {
            if (request == null)
            {
                throw new ArgumentNullException(nameof(request));
            }

            if (!((HashSet<string>)AllowedRequests).Contains(request.RequestName ?? string.Empty))
            {
                throw new ReadOnlyViolationException(request.RequestName);
            }

            return inner.Execute(request);
        }

        public Guid Create(Entity entity)
        {
            throw new ReadOnlyViolationException("Create");
        }

        public void Update(Entity entity)
        {
            throw new ReadOnlyViolationException("Update");
        }

        public void Delete(string entityName, Guid id)
        {
            throw new ReadOnlyViolationException("Delete");
        }

        public void Associate(string entityName, Guid entityId, Relationship relationship, EntityReferenceCollection relatedEntities)
        {
            throw new ReadOnlyViolationException("Associate");
        }

        public void Disassociate(string entityName, Guid entityId, Relationship relationship, EntityReferenceCollection relatedEntities)
        {
            throw new ReadOnlyViolationException("Disassociate");
        }
    }

    public sealed class ReadOnlyViolationException : InvalidOperationException
    {
        public ReadOnlyViolationException(string operation)
            : base($"Blocked '{operation}': this tool is read-only and never changes an environment.")
        {
            Operation = operation;
        }

        public string Operation { get; }
    }
}
