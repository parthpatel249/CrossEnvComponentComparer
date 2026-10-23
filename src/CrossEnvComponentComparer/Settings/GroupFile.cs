using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace CrossEnvComponentComparer.Settings
{
    /// <summary>Import / export of environment groups as JSON, so a team can share one environment structure.</summary>
    public static class GroupFile
    {
        public const string Format = "CrossEnvComponentComparer.groups";

        public static void Save(string path, IEnumerable<EnvironmentGroup> groups)
        {
            var json = new JObject
            {
                ["format"] = Format,
                ["version"] = 1,
                ["groups"] = new JArray(groups.Select(g => new JObject
                {
                    ["name"] = g.Name,
                    ["color"] = g.Color,
                    ["members"] = new JArray(g.Members.Select(m => new JObject
                    {
                        ["connectionId"] = m.ConnectionId.ToString("D"),
                        ["name"] = m.Name,
                        ["url"] = m.Url,
                    })),
                })),
            };
            File.WriteAllText(path, json.ToString(Formatting.Indented), new UTF8Encoding(false));
        }

        public static List<EnvironmentGroup> Load(string path)
        {
            var json = JObject.Parse(File.ReadAllText(path));
            if ((string)json["format"] != Format)
            {
                throw new InvalidDataException("This file is not an environment group file exported by Cross-Environment Component Comparer.");
            }

            return (json["groups"] as JArray ?? new JArray()).OfType<JObject>().Select(g => new EnvironmentGroup
            {
                Name = (string)g["name"] ?? "Imported group",
                Color = (string)g["color"],
                Members = (g["members"] as JArray ?? new JArray()).OfType<JObject>().Select(m => new ConnectionRef
                {
                    ConnectionId = Guid.TryParse((string)m["connectionId"], out var id) ? id : Guid.Empty,
                    Name = (string)m["name"],
                    Url = (string)m["url"],
                }).ToList(),
            }).ToList();
        }

        /// <summary>Adds imported groups; groups with the same name are merged (members added).</summary>
        public static int Merge(List<EnvironmentGroup> target, IEnumerable<EnvironmentGroup> imported)
        {
            var count = 0;
            foreach (var group in imported)
            {
                var existing = target.FirstOrDefault(g => string.Equals(g.Name, group.Name, StringComparison.CurrentCultureIgnoreCase));
                if (existing == null)
                {
                    target.Add(group);
                    count++;
                    continue;
                }

                foreach (var member in group.Members.Where(m => !existing.Members.Any(e =>
                             e.ConnectionId == m.ConnectionId || string.Equals(e.Url, m.Url, StringComparison.OrdinalIgnoreCase))))
                {
                    existing.Members.Add(member);
                }

                count++;
            }

            return count;
        }
    }
}
