using System;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Xrm.Sdk;

namespace CrossEnvComponentComparer.Tests
{
    internal static class TestData
    {
        public static readonly DateTime Modified = new DateTime(2026, 9, 1, 10, 30, 0, DateTimeKind.Utc);

        public static string Fixture(string name)
        {
            var dir = Path.GetDirectoryName(typeof(TestData).Assembly.Location);
            return File.ReadAllText(Path.Combine(dir, "Fixtures", name));
        }

        /// <summary>Replaces every generated layout id (e1f2a3b4-… pattern) with a fresh GUID, like a re-created form.</summary>
        public static string RegenerateLayoutIds(string xml)
        {
            return Regex.Replace(xml, @"\{e1f2a3b4-0000-4000-8000-0000000000\d\d\}", _ => "{" + Guid.NewGuid().ToString().ToUpperInvariant() + "}");
        }

        public static EntityReference User(string name)
        {
            return new EntityReference("systemuser", Guid.NewGuid()) { Name = name };
        }

        public static Entity Form(string formXml, Guid? id = null, string name = "Account", string modifiedBy = "Ann Admin")
        {
            return new Entity("systemform", id ?? Guid.NewGuid())
            {
                ["formid"] = id ?? Guid.NewGuid(),
                ["name"] = name,
                ["objecttypecode"] = "account",
                ["type"] = new OptionSetValue(2),
                ["formxml"] = formXml,
                ["formactivationstate"] = new OptionSetValue(1),
                ["isdefault"] = true,
                ["modifiedon"] = Modified,
                ["modifiedby"] = User(modifiedBy),
                ["ismanaged"] = false,
            };
        }

        public static Entity View(string fetchXml, string layoutXml, string name = "Active Accounts")
        {
            return new Entity("savedquery", Guid.NewGuid())
            {
                ["name"] = name,
                ["returnedtypecode"] = "account",
                ["querytype"] = new OptionSetValue(0),
                ["fetchxml"] = fetchXml,
                ["layoutxml"] = layoutXml,
                ["isdefault"] = false,
                ["isquickfindquery"] = false,
                ["modifiedon"] = Modified,
                ["modifiedby"] = User("Ann Admin"),
                ["ismanaged"] = true,
            };
        }

        public static Entity WebResource(string text, string name = "new_/scripts/account.js", int type = 3, Encoding encoding = null)
        {
            var bytes = (encoding ?? new UTF8Encoding(false)).GetBytes(text);
            if (encoding is UTF8Encoding utf8 && utf8.GetPreamble().Length > 0)
            {
                var withBom = new byte[bytes.Length + 3];
                utf8.GetPreamble().CopyTo(withBom, 0);
                bytes.CopyTo(withBom, 3);
                bytes = withBom;
            }

            return new Entity("webresource", Guid.NewGuid())
            {
                ["name"] = name,
                ["displayname"] = "Account script",
                ["webresourcetype"] = new OptionSetValue(type),
                ["content"] = Convert.ToBase64String(bytes),
                ["modifiedon"] = Modified,
                ["modifiedby"] = User("Dev Lead"),
                ["ismanaged"] = false,
            };
        }
    }
}
