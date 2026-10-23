using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using McTools.Xrm.Connection;

namespace CrossEnvComponentComparer.Connections
{
    /// <summary>
    /// Reads every connection saved in the XrmToolBox Connection Manager, across all connection files.
    /// </summary>
    public static class ConnectionCatalog
    {
        public static IReadOnlyList<SavedConnection> Load(ConnectionDetail current, IEnumerable<ConnectionDetail> additional, Action<string> log = null)
        {
            var result = new List<SavedConnection>();
            var seen = new HashSet<Guid>();

            void Add(ConnectionDetail detail, string fileName)
            {
                if (detail?.ConnectionId == null || !seen.Add(detail.ConnectionId.Value))
                {
                    return;
                }

                result.Add(new SavedConnection(detail.ConnectionId.Value, detail.ConnectionName, fileName, SavedConnection.UrlOf(detail), detail));
            }

            // Connections already open in XrmToolBox come first so their live service is reused.
            Add(current, current?.ParentConnectionFile?.Name);
            foreach (var detail in additional ?? Enumerable.Empty<ConnectionDetail>())
            {
                Add(detail, detail.ParentConnectionFile?.Name);
            }

            foreach (var file in SafeFiles(log))
            {
                foreach (var detail in SafeConnections(file, log))
                {
                    Add(detail, file.Name);
                }
            }

            // Fallback for hosts that only expose the active connection file.
            try
            {
                var active = ConnectionManager.Instance?.ConnectionsList;
                foreach (var detail in active?.Connections ?? new List<ConnectionDetail>())
                {
                    Add(detail, active.Name);
                }
            }
            catch (Exception ex)
            {
                log?.Invoke("Could not read the active connection list: " + ex.Message);
            }

            return result
                .OrderBy(c => c.FileName, StringComparer.CurrentCultureIgnoreCase)
                .ThenBy(c => c.Name, StringComparer.CurrentCultureIgnoreCase)
                .ToList();
        }

        private static IEnumerable<ConnectionFile> SafeFiles(Action<string> log)
        {
            try
            {
                return ConnectionsList.Instance?.Files?.ToList() ?? new List<ConnectionFile>();
            }
            catch (Exception ex)
            {
                log?.Invoke("Could not read the XrmToolBox connection files list: " + ex.Message);
                return new List<ConnectionFile>();
            }
        }

        private static IEnumerable<ConnectionDetail> SafeConnections(ConnectionFile file, Action<string> log)
        {
            try
            {
                var connections = file.Connections;
                if (connections == null && !string.IsNullOrEmpty(file.Path) && File.Exists(file.Path))
                {
                    connections = CrmConnections.LoadFromFile(file.Path);
                }

                return connections?.Connections?.ToList() ?? new List<ConnectionDetail>();
            }
            catch (Exception ex)
            {
                log?.Invoke($"Could not read connection file '{file.Name}': {ex.Message}");
                return new List<ConnectionDetail>();
            }
        }
    }
}
