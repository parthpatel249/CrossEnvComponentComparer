using System;
using McTools.Xrm.Connection;

namespace CrossEnvComponentComparer.Connections
{
    /// <summary>
    /// A connection saved in the XrmToolBox Connection Manager. The tool never stores credentials;
    /// it only remembers the connection id, name and URL.
    /// </summary>
    public sealed class SavedConnection
    {
        public SavedConnection(Guid id, string name, string fileName, string url, ConnectionDetail detail)
        {
            Id = id;
            Name = name;
            FileName = fileName;
            Url = url;
            Detail = detail;
        }

        public Guid Id { get; }

        public string Name { get; }

        /// <summary>Name of the XrmToolBox connection file the connection lives in.</summary>
        public string FileName { get; }

        public string Url { get; }

        public ConnectionDetail Detail { get; }

        public override string ToString()
        {
            return Name;
        }

        internal static string UrlOf(ConnectionDetail detail)
        {
            var url = detail.WebApplicationUrl;
            if (string.IsNullOrWhiteSpace(url))
            {
                url = detail.OriginalUrl;
            }

            if (string.IsNullOrWhiteSpace(url))
            {
                url = detail.ServerName;
            }

            return (url ?? string.Empty).TrimEnd('/');
        }
    }
}
