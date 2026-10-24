using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using System.Xml.Linq;
using CrossEnvComponentComparer.Core.Compare;
using CrossEnvComponentComparer.Core.Model;
using CrossEnvComponentComparer.Core.Normalize;
using Microsoft.Crm.Sdk.Messages;
using Microsoft.Xrm.Sdk;

namespace CrossEnvComponentComparer.Core.Data.Providers
{
    /// <summary>
    /// Classic ribbon / command bar of a table (or the application ribbon): buttons, command definitions and rules.
    /// Uses the documented RetrieveEntityRibbon message, which returns the fully merged ribbon. Dataverse generates it
    /// on request, which can take minutes, so results are cached per connection for 15 minutes.
    /// </summary>
    public sealed class RibbonCommandProvider : IComponentProvider
    {
        public const string StandardPrefix = "Mscrm.";

        private static readonly ConditionalWeakTable<IOrganizationService, ConcurrentDictionary<string, CachedRibbon>> Cache =
            new ConditionalWeakTable<IOrganizationService, ConcurrentDictionary<string, CachedRibbon>>();

        private static readonly TimeSpan CacheLifetime = TimeSpan.FromMinutes(15);

        public ComponentTypeInfo Info { get; } = new ComponentTypeInfo
        {
            Type = ComponentType.RibbonCommand,
            DisplayName = "Command bar – classic ribbon",
            Description = "Classic ribbon buttons, commands (JavaScript actions) and enable/display rules of a table. Leave the table empty for the application ribbon.",
            Table = TableRequirement.Optional,
            NameLabel = "Command or button id (optional)",
            NameHint = "e.g. new.account.Command.Approve (empty = all custom commands)",
            NameRequired = false,
            SlowWarning = "Dataverse builds classic ribbons on request. This can take 1–3 minutes per environment. Results are cached for 15 minutes.",
            Timeout = TimeSpan.FromMinutes(6),
            RequiredTables = "the table's metadata (RetrieveEntityRibbon)",
            AutoDetect = false,
            DetectPriority = 9,
            Aliases = new[] { "ribbon", "command", "ribboncommand", "button" },
        };

        /// <summary>Not auto-detected (building a ribbon takes minutes): batch input must use the "ribbon:" prefix.</summary>
        public IReadOnlyList<ComponentCandidate> FindByName(IOrganizationService service, string name, string table)
        {
            return new List<ComponentCandidate>();
        }

        public IReadOnlyList<ComponentCandidate> Search(IOrganizationService service, ComponentQuery scope, string text, int max)
        {
            var ribbon = Load(service, scope?.Table);
            var model = RibbonModel.Parse(ribbon, false);
            var candidates = model.Commands.Select(c => new ComponentCandidate
                {
                    Name = c.Attr("Id"),
                    Table = scope?.Table,
                    Description = "Command" + DescribeActions(c),
                })
                .Concat(model.Controls.Select(b => new ComponentCandidate
                {
                    Name = b.Attr("Id"),
                    Table = scope?.Table,
                    Description = $"{b.Name.LocalName} → {b.Attr("Command")}",
                }));

            if (!string.IsNullOrWhiteSpace(text))
            {
                candidates = candidates.Where(c => c.Name.IndexOf(text.Trim(), StringComparison.OrdinalIgnoreCase) >= 0);
            }

            return candidates.OrderBy(c => c.Name, StringComparer.OrdinalIgnoreCase).Take(max).ToList();
        }

        public IReadOnlyList<ComponentDefinition> Retrieve(IOrganizationService service, ComponentQuery query, NormalizationOptions options)
        {
            var ribbon = Load(service, query.Table);
            var definition = Build(ribbon, query, options);
            return definition == null ? new List<ComponentDefinition>() : new List<ComponentDefinition> { definition };
        }

        internal static ComponentDefinition Build(string ribbonXml, ComponentQuery query, NormalizationOptions options)
        {
            // A focused comparison (one command or button) includes everything it references, standard rules too.
            var focused = !string.IsNullOrWhiteSpace(query.Name);
            var model = RibbonModel.Parse(ribbonXml, options.IncludeStandardRibbonElements || focused);
            if (focused)
            {
                model = model.Focus(query.Name.Trim());
                if (model.IsEmpty)
                {
                    return null;
                }
            }

            var rules = new XmlRules { MaskAllGuids = options.MaskAllGuids };
            string Block(IEnumerable<XElement> elements) => string.Join("\n", elements
                .OrderBy(e => e.Attr("Id"), StringComparer.Ordinal)
                .Select(e => XmlCanonicalizer.Canonicalize(e, rules)));

            var table = string.IsNullOrWhiteSpace(query.Table) ? "(application ribbon)" : query.Table.Trim().ToLowerInvariant();
            var canonical = new CanonicalBuilder()
                .Property("table", table)
                .Property("filter", string.IsNullOrWhiteSpace(query.Name) ? "all" : query.Name.Trim())
                .Property("standard elements", options.IncludeStandardRibbonElements ? "included" : "excluded")
                .Section("buttons", Block(model.Controls))
                .Section("commands", Block(model.Commands))
                .Section("rules", Block(model.Rules))
                .ToString();

            var items = new ItemList();
            foreach (var control in model.Controls)
            {
                items.Add("Button", control.Attr("Id"),
                    $"command={control.Attr("Command")}; sequence={control.Attr("Sequence")}; label={control.Attr("LabelText")}; location={Location(control)}",
                    control.Attr("LabelText"));
            }

            foreach (var command in model.Commands)
            {
                items.Add("Command", command.Attr("Id"), Summarize(command));
            }

            foreach (var rule in model.Rules)
            {
                items.Add(rule.Name.LocalName == "DisplayRule" ? "Display rule" : rule.Name.LocalName == "EnableRule" ? "Enable rule" : "Rule",
                    rule.Attr("Id"), VersionHasher.Fingerprint(XmlCanonicalizer.Canonicalize(rule, rules)), opaque: true);
            }

            var name = string.IsNullOrWhiteSpace(query.Name) ? table : $"{table} › {query.Name.Trim()}";
            var audit = AuditInfo.NotAvailable("Dataverse does not record who changed a classic ribbon.");
            var definition = new ComponentDefinition(Guid.Empty, name, canonical, items.Items, audit);
            definition.Extra["Custom buttons"] = model.Controls.Count.ToString();
            definition.Extra["Commands"] = model.Commands.Count.ToString();
            return definition;
        }

        private static string Location(XElement control)
        {
            var group = control.Ancestors().FirstOrDefault(a => a.IsNamed("Group"))?.Attr("Id");
            var tab = control.Ancestors().FirstOrDefault(a => a.IsNamed("Tab"))?.Attr("Id");
            return string.Join("/", new[] { tab, group }.Where(s => !string.IsNullOrEmpty(s)));
        }

        private static string Summarize(XElement command)
        {
            var enable = command.ElementsNamed("EnableRules").SelectMany(r => r.Elements()).Select(r => r.Attr("Id"));
            var display = command.ElementsNamed("DisplayRules").SelectMany(r => r.Elements()).Select(r => r.Attr("Id"));
            return $"enable=[{string.Join(", ", enable)}]; display=[{string.Join(", ", display)}]; actions=[{DescribeActions(command).TrimStart(':', ' ')}]";
        }

        private static string DescribeActions(XElement command)
        {
            var actions = command.ElementsNamed("Actions").SelectMany(a => a.Elements()).Select(a =>
            {
                if (a.IsNamed("JavaScriptFunction"))
                {
                    return $"{a.Attr("Library")}!{a.Attr("FunctionName")}({string.Join(",", a.Elements().Select(p => p.Attr("Value") ?? p.Name.LocalName))})";
                }

                return a.Name.LocalName + (a.Attr("Address") != null ? " " + a.Attr("Address") : string.Empty);
            }).ToList();
            return actions.Count == 0 ? string.Empty : ": " + string.Join("; ", actions);
        }

        private static string Load(IOrganizationService service, string table)
        {
            var key = string.IsNullOrWhiteSpace(table) ? "\u0000application" : table.Trim().ToLowerInvariant();
            var perService = Cache.GetValue(service, _ => new ConcurrentDictionary<string, CachedRibbon>());
            if (perService.TryGetValue(key, out var cached) && DateTime.UtcNow - cached.LoadedOn < CacheLifetime)
            {
                return cached.Xml;
            }

            byte[] compressed;
            if (string.IsNullOrWhiteSpace(table))
            {
                compressed = ((RetrieveApplicationRibbonResponse)service.Execute(new RetrieveApplicationRibbonRequest())).CompressedApplicationRibbonXml;
            }
            else
            {
                compressed = ((RetrieveEntityRibbonResponse)service.Execute(new RetrieveEntityRibbonRequest
                {
                    EntityName = key,
                    RibbonLocationFilter = RibbonLocationFilters.All,
                })).CompressedEntityXml;
            }

            var xml = Unzip(compressed);
            perService[key] = new CachedRibbon(xml);
            return xml;
        }

        internal static string Unzip(byte[] compressed)
        {
            using (var zip = new ZipArchive(new MemoryStream(compressed), ZipArchiveMode.Read))
            using (var reader = new StreamReader(zip.Entries[0].Open(), Encoding.UTF8))
            {
                return reader.ReadToEnd();
            }
        }

        private sealed class CachedRibbon
        {
            public CachedRibbon(string xml)
            {
                Xml = xml;
                LoadedOn = DateTime.UtcNow;
            }

            public string Xml { get; }

            public DateTime LoadedOn { get; }
        }

        /// <summary>The comparable parts of a ribbon document.</summary>
        internal sealed class RibbonModel
        {
            private RibbonModel(List<XElement> controls, List<XElement> commands, List<XElement> rules)
            {
                Controls = controls;
                Commands = commands;
                Rules = rules;
            }

            public List<XElement> Controls { get; }

            public List<XElement> Commands { get; }

            public List<XElement> Rules { get; }

            public bool IsEmpty => Controls.Count == 0 && Commands.Count == 0;

            public static RibbonModel Parse(string xml, bool includeStandard)
            {
                var root = XmlCanonicalizer.Parse(xml);
                var ui = root.DescendantsNamed("UI").ToList();
                var controls = ui.SelectMany(u => u.Descendants())
                    .Where(e => e.Attr("Id") != null && e.Attr("Command") != null)
                    .ToList();
                var commands = root.DescendantsNamed("CommandDefinition").ToList();
                var rules = root.DescendantsNamed("RuleDefinitions")
                    .SelectMany(r => r.Elements())
                    .SelectMany(group => group.Elements())
                    .Where(e => e.Attr("Id") != null)
                    .ToList();

                if (!includeStandard)
                {
                    controls = controls.Where(c => !IsStandard(c.Attr("Id")) || !IsStandard(c.Attr("Command"))).ToList();
                    commands = commands.Where(c => !IsStandard(c.Attr("Id")) || ReferencedRules(c).Any(r => !IsStandard(r))).ToList();
                    rules = rules.Where(r => !IsStandard(r.Attr("Id"))).ToList();
                }

                return new RibbonModel(Distinct(controls), Distinct(commands), Distinct(rules));
            }

            /// <summary>Keeps only one command (or button) and everything it references.</summary>
            public RibbonModel Focus(string id)
            {
                var controls = Controls.Where(c => Same(c.Attr("Id"), id) || Same(c.Attr("Command"), id)).ToList();
                var commandIds = new HashSet<string>(controls.Select(c => c.Attr("Command")), StringComparer.OrdinalIgnoreCase) { id };
                var commands = Commands.Where(c => commandIds.Contains(c.Attr("Id"))).ToList();
                var ruleIds = new HashSet<string>(commands.SelectMany(ReferencedRules), StringComparer.OrdinalIgnoreCase);
                var rules = Rules.Where(r => ruleIds.Contains(r.Attr("Id"))).ToList();
                return new RibbonModel(controls, commands, rules);
            }

            private static IEnumerable<string> ReferencedRules(XElement command)
            {
                return command.ElementsNamed("EnableRules").Concat(command.ElementsNamed("DisplayRules"))
                    .SelectMany(r => r.Elements())
                    .Select(r => r.Attr("Id"))
                    .Where(id => !string.IsNullOrEmpty(id));
            }

            private static List<XElement> Distinct(IEnumerable<XElement> elements)
            {
                return elements.GroupBy(e => e.Name.LocalName + "|" + e.Attr("Id"), StringComparer.Ordinal).Select(g => g.First()).ToList();
            }

            private static bool IsStandard(string id)
            {
                return id != null && id.StartsWith(StandardPrefix, StringComparison.Ordinal);
            }

            private static bool Same(string a, string b)
            {
                return string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
            }
        }
    }
}
