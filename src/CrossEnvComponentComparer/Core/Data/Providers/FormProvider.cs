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
    /// <summary>Model-driven forms (systemform): main, quick create, quick view, card and dashboards.</summary>
    public sealed class FormProvider : IComponentProvider
    {
        private static readonly Dictionary<int, string> FormTypes = new Dictionary<int, string>
        {
            [0] = "Dashboard",
            [2] = "Main",
            [5] = "Mobile - Express",
            [6] = "Quick View",
            [7] = "Quick Create",
            [11] = "Card",
            [12] = "Main - Interactive experience",
            [103] = "Power BI Dashboard",
        };

        private static readonly Dictionary<string, string> ControlTypes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["e7a81278-8635-4d9e-8d4d-59480b391c5b"] = "Subgrid",
            ["9fdf5f91-88b1-47f4-ad53-c11efc01a01d"] = "Web resource",
            ["fd2a7985-3187-444e-908d-6624b21f69c0"] = "IFrame",
            ["5c5600e0-1d6e-4205-a272-be80da87fd42"] = "Quick view form",
        };

        private static readonly string[] Columns =
        {
            "formid", "name", "objecttypecode", "type", "formxml", "formactivationstate", "isdefault", "description",
            "modifiedon", "modifiedby", "createdon", "ismanaged",
        };

        public ComponentTypeInfo Info { get; } = new ComponentTypeInfo
        {
            Type = ComponentType.Form,
            DisplayName = "Form",
            Description = "Model-driven app form: tabs, sections, fields, controls, libraries and event handlers.",
            Table = TableRequirement.Required,
            NameLabel = "Form name",
            NameHint = "e.g. Account",
            SubTypeLabel = "Form type",
            SubTypes = FormTypes.Select(t => new SubTypeOption(t.Key, t.Value)).ToList(),
            RequiredTables = "forms (systemform)",
            DetectPriority = 0,
            Aliases = new[] { "form", "systemform" },
        };

        public IReadOnlyList<ComponentCandidate> FindByName(IOrganizationService service, string name, string table)
        {
            var q = new QueryExpression("systemform")
            {
                ColumnSet = new ColumnSet("formid", "name", "objecttypecode", "type", "description", "modifiedon", "ismanaged"),
                TopCount = 20,
            };
            q.Criteria.AddCondition("name", ConditionOperator.Equal, name);
            q.Criteria.AddCondition("type", ConditionOperator.In, FormTypes.Keys.Cast<object>().ToArray());
            if (!string.IsNullOrWhiteSpace(table))
            {
                q.Criteria.AddCondition("objecttypecode", ConditionOperator.Equal, table.Trim().ToLowerInvariant());
            }

            return service.RetrieveMultiple(q).Entities.Select(ToCandidate)
                .OrderBy(c => c.SubType == 2 ? 0 : 1)
                .ToList();
        }

        private static ComponentCandidate ToCandidate(Entity e)
        {
            var type = QueryHelper.Option(e, "type");
            return new ComponentCandidate
            {
                Id = e.Id,
                Name = QueryHelper.String(e, "name"),
                Table = QueryHelper.String(e, "objecttypecode"),
                SubType = type,
                SubTypeLabel = TypeName(type),
                Description = QueryHelper.String(e, "description"),
                ModifiedOn = e.GetAttributeValue<DateTime?>("modifiedon"),
                IsManaged = e.GetAttributeValue<bool?>("ismanaged"),
            };
        }

        public IReadOnlyList<ComponentCandidate> Search(IOrganizationService service, ComponentQuery scope, string text, int max)
        {
            var q = new QueryExpression("systemform")
            {
                ColumnSet = new ColumnSet("formid", "name", "objecttypecode", "type", "description", "modifiedon", "ismanaged"),
                TopCount = max,
            };
            q.AddOrder("objecttypecode", OrderType.Ascending);
            q.AddOrder("name", OrderType.Ascending);
            if (!string.IsNullOrWhiteSpace(scope?.Table))
            {
                q.Criteria.AddCondition("objecttypecode", ConditionOperator.Equal, scope.Table.Trim().ToLowerInvariant());
            }

            if (!string.IsNullOrWhiteSpace(text))
            {
                q.Criteria.AddCondition("name", ConditionOperator.Like, "%" + QueryHelper.Escape(text.Trim()) + "%");
            }

            if (scope?.SubType != null)
            {
                q.Criteria.AddCondition("type", ConditionOperator.Equal, scope.SubType.Value);
            }
            else
            {
                q.Criteria.AddCondition("type", ConditionOperator.In, FormTypes.Keys.Cast<object>().ToArray());
            }

            return service.RetrieveMultiple(q).Entities.Select(ToCandidate).ToList();
        }

        public IReadOnlyList<ComponentDefinition> Retrieve(IOrganizationService service, ComponentQuery query, NormalizationOptions options)
        {
            var q = new QueryExpression("systemform") { ColumnSet = new ColumnSet(Columns) };
            if (!string.IsNullOrWhiteSpace(query.Table))
            {
                q.Criteria.AddCondition("objecttypecode", ConditionOperator.Equal, query.Table.Trim().ToLowerInvariant());
            }

            q.Criteria.AddCondition("name", ConditionOperator.Equal, query.Name?.Trim());
            if (query.SubType.HasValue)
            {
                q.Criteria.AddCondition("type", ConditionOperator.Equal, query.SubType.Value);
            }

            return QueryHelper.ByIdOrKey(service, q, "formid", query.PreferredId)
                .Select(e => Build(e, options))
                .ToList();
        }

        internal static ComponentDefinition Build(Entity e, NormalizationOptions options)
        {
            var type = QueryHelper.Option(e, "type");
            var formXml = QueryHelper.String(e, "formxml");
            var canonical = new CanonicalBuilder()
                .Property("name", QueryHelper.String(e, "name"))
                .Property("table", QueryHelper.String(e, "objecttypecode"))
                .Property("type", TypeName(type))
                .Property("active", QueryHelper.Option(e, "formactivationstate") != 0)
                .Property("default", e.GetAttributeValue<bool?>("isdefault") ?? false)
                .Property("description", QueryHelper.String(e, "description"))
                .Section("formxml", XmlCanonicalizer.Canonicalize(formXml, Rules(options)))
                .ToString();

            var items = new ItemList()
                .Property("Type", TypeName(type))
                .Property("Active", QueryHelper.Option(e, "formactivationstate") != 0)
                .Property("Default form", e.GetAttributeValue<bool?>("isdefault") ?? false)
                .Property("Description", QueryHelper.String(e, "description"));
            ExtractItems(XmlCanonicalizer.Parse(formXml), items, options);

            var definition = new ComponentDefinition(e.Id, QueryHelper.String(e, "name"), canonical, items.Items, QueryHelper.Audit(e));
            definition.Extra["Form type"] = TypeName(type);
            return definition;
        }

        internal static XmlRules Rules(NormalizationOptions options)
        {
            return new XmlRules
            {
                MaskAllGuids = options.MaskAllGuids,
                MaskGuidAttribute = (el, a) => options.MaskLayoutIds && IsGeneratedId(el, a),
            };
        }

        private static bool IsGeneratedId(XElement element, XAttribute attribute)
        {
            var name = attribute.Name.LocalName;
            // Layout elements (tab, section, cell, header, footer, …) get generated GUID ids. A control id is
            // the field or control name, so it is kept (GuidMasker only touches GUID values anyway).
            if (name.Equals("id", StringComparison.OrdinalIgnoreCase))
            {
                return !element.IsNamed("control");
            }

            return name.Equals("uniqueid", StringComparison.OrdinalIgnoreCase)
                   || name.Equals("handlerUniqueId", StringComparison.OrdinalIgnoreCase)
                   || name.Equals("libraryUniqueId", StringComparison.OrdinalIgnoreCase)
                   || name.Equals("labelid", StringComparison.OrdinalIgnoreCase);
        }

        internal static void ExtractItems(XElement form, ItemList items, NormalizationOptions options)
        {
            if (form == null)
            {
                return;
            }

            foreach (var tab in form.DescendantsNamed("tab"))
            {
                var tabName = tab.Attr("name") ?? LabelOf(tab) ?? "(tab)";
                items.Add("Tab", tabName, $"label={LabelOf(tab)}; visible={tab.Attr("visible") ?? "true"}; expanded={tab.Attr("expanded") ?? "true"}", LabelOf(tab));

                foreach (var section in tab.DescendantsNamed("section"))
                {
                    var sectionName = section.Attr("name") ?? LabelOf(section) ?? "(section)";
                    var location = tabName + "/" + sectionName;
                    items.Add("Section", location,
                        $"label={LabelOf(section)}; visible={section.Attr("visible") ?? "true"}; showlabel={section.Attr("showlabel") ?? "true"}; columns={section.Attr("columns") ?? "1"}",
                        LabelOf(section));
                    AddControls(section, location, "Field", items, options);
                }
            }

            foreach (var header in form.ElementsNamed("header"))
            {
                AddControls(header, "header", "Header field", items, options);
            }

            foreach (var footer in form.ElementsNamed("footer"))
            {
                AddControls(footer, "footer", "Footer field", items, options);
            }

            foreach (var library in form.ElementsNamed("formLibraries").SelectMany(l => l.ElementsNamed("Library")))
            {
                items.Add("Library", library.Attr("name"), string.Empty);
            }

            foreach (var ev in form.DescendantsNamed("event"))
            {
                var eventName = ev.Attr("name") + (string.IsNullOrEmpty(ev.Attr("attribute")) ? string.Empty : ":" + ev.Attr("attribute"));
                foreach (var handler in ev.ElementsNamed("Handlers").SelectMany(h => h.ElementsNamed("Handler")))
                {
                    var key = $"{eventName} → {handler.Attr("libraryName")}.{handler.Attr("functionName")}";
                    var parameters = handler.Attr("parameters");
                    items.Add("Event handler", key,
                        $"enabled={handler.Attr("enabled") ?? "true"}; passExecutionContext={handler.Attr("passExecutionContext") ?? "false"}; parameters={Mask(parameters, options)}");
                }
            }
        }

        private static void AddControls(XElement container, string location, string fieldKind, ItemList items, NormalizationOptions options)
        {
            foreach (var cell in container.DescendantsNamed("cell"))
            {
                var control = cell.ElementsNamed("control").FirstOrDefault();
                if (control == null)
                {
                    continue;
                }

                var label = LabelOf(cell);
                var field = control.Attr("datafieldname");
                if (!string.IsNullOrEmpty(field))
                {
                    items.Add(fieldKind, field,
                        $"location={location}; label={label}; visible={cell.Attr("visible") ?? "true"}; showlabel={cell.Attr("showlabel") ?? "true"}; disabled={control.Attr("disabled") ?? "false"}",
                        label);
                    continue;
                }

                var classId = GuidMasker.Canonicalize(control.Attr("classid") ?? string.Empty);
                var type = ControlTypes.TryGetValue(classId, out var t) ? t : "Control";
                var parameters = control.ElementsNamed("parameters").SelectMany(p => p.Elements())
                    .Select(p => p.Name.LocalName + "=" + Mask(p.Value, options))
                    .OrderBy(p => p, StringComparer.Ordinal);
                items.Add(type, control.Attr("id"), $"location={location}; label={label}; {string.Join("; ", parameters)}", label);
            }
        }

        private static string Mask(string value, NormalizationOptions options)
        {
            var text = TextNormalizer.NormalizeNewlines(value ?? string.Empty).Trim();
            return options.MaskAllGuids ? GuidMasker.Mask(text) : GuidMasker.Canonicalize(text);
        }

        internal static string LabelOf(XElement element)
        {
            var labels = element.ElementsNamed("labels").SelectMany(l => l.ElementsNamed("label")).ToList();
            var label = labels.FirstOrDefault(l => l.Attr("languagecode") == "1033") ?? labels.FirstOrDefault();
            var text = label?.Attr("description");
            return string.IsNullOrWhiteSpace(text) ? null : text;
        }

        internal static string TypeName(int? type)
        {
            if (type == null)
            {
                return string.Empty;
            }

            return FormTypes.TryGetValue(type.Value, out var name) ? name : "Type " + type.Value;
        }
    }
}
