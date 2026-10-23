using System;
using System.Text;

namespace CrossEnvComponentComparer.Core.Model
{
    /// <summary>What the user asked to compare.</summary>
    public sealed class ComponentQuery
    {
        public ComponentType Type { get; set; }

        /// <summary>Table logical name (forms, views, commands, optional for processes and plugin steps).</summary>
        public string Table { get; set; }

        /// <summary>Component name: form/view/role/step/process name, web resource unique name, command id or unique name.</summary>
        public string Name { get; set; }

        /// <summary>Form type, view query type or process category, when relevant.</summary>
        public int? SubType { get; set; }

        /// <summary>Record id picked through Search. Environments where this id exists are matched by id first.</summary>
        public Guid? PreferredId { get; set; }

        public ComponentQuery Clone()
        {
            return (ComponentQuery)MemberwiseClone();
        }

        public string Describe()
        {
            var sb = new StringBuilder();
            if (!string.IsNullOrWhiteSpace(Table))
            {
                sb.Append(Table).Append(" › ");
            }

            sb.Append(string.IsNullOrWhiteSpace(Name) ? "(all)" : Name);
            return sb.ToString();
        }
    }
}
