using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Windows.Forms;
using System.Xml.Linq;
using CrossEnvComponentComparer.Connections;
using CrossEnvComponentComparer.Core.Compare;
using CrossEnvComponentComparer.Core.Data;
using CrossEnvComponentComparer.Core.Export;
using CrossEnvComponentComparer.Core.Model;
using CrossEnvComponentComparer.Settings;
using CrossEnvComponentComparer.Tests.Fakes;
using CrossEnvComponentComparer.UI;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace CrossEnvComponentComparer.Tests.Export
{
    [TestClass]
    public class ExportAndUiTests
    {
        private const string HostileScript = "alert('<script>x</script>'); var a = \"=cmd|' /C calc'!A0\";";

        private string folder;

        [TestInitialize]
        public void Setup()
        {
            folder = Path.Combine(Path.GetTempPath(), "cecc-tests-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
        }

        [TestCleanup]
        public void Cleanup()
        {
            try
            {
                Directory.Delete(folder, true);
            }
            catch (IOException)
            {
            }
        }

        /// <summary>Dev has a hostile script (to prove encoding), Test and Prod the original, Training does not have it.</summary>
        private static ComparisonResult SampleResult()
        {
            var original = TestData.Fixture("account.js");
            var services = new Dictionary<Guid, FakeOrganizationService>();
            var envs = new List<EnvironmentRef>();
            void Env(string name, string script)
            {
                var env = new EnvironmentRef(Guid.NewGuid(), name, $"https://{name.ToLowerInvariant()}.crm.dynamics.com", new[] { "Stage" });
                var fake = new FakeOrganizationService(name);
                if (script != null)
                {
                    fake.Add(TestData.WebResource(script));
                }

                services[env.Id] = fake;
                envs.Add(env);
            }

            Env("Dev", original + "\n" + HostileScript + "\nfunction extra() { return 1; }\n");
            Env("Test", original);
            Env("Prod", original);
            Env("Training", null);

            return new ComparisonEngine(ProviderRegistry.CreateDefault()).Run(
                new ComparisonRequest
                {
                    Query = new ComponentQuery { Type = ComponentType.WebResource, Name = "new_/scripts/account.js" },
                    Environments = envs,
                },
                e => ServiceAttempt.Connected(new ReadOnlyOrganizationService(services[e.Id])));
        }

        [TestMethod]
        public void Excel_IsAValidPackageWithAllSheets()
        {
            var result = SampleResult();
            var path = Path.Combine(folder, "r.xlsx");
            ExcelExporter.Export(result, path, result.Results.First().Environment.Id);

            using (var zip = ZipFile.OpenRead(path))
            {
                var names = zip.Entries.Select(e => e.FullName).ToList();
                CollectionAssert.Contains(names, "[Content_Types].xml");
                CollectionAssert.Contains(names, "xl/workbook.xml");
                CollectionAssert.Contains(names, "xl/styles.xml");
                Assert.AreEqual(5, names.Count(n => n.StartsWith("xl/worksheets/sheet")));

                foreach (var entry in zip.Entries.Where(e => e.FullName.EndsWith(".xml") || e.FullName.EndsWith(".rels")))
                {
                    using (var stream = entry.Open())
                    {
                        XDocument.Load(stream);
                    }
                }

                var workbook = XDocument.Load(zip.GetEntry("xl/workbook.xml").Open()).ToString();
                foreach (var sheet in new[] { "Summary", "Environments", "Versions", "Differences", "Deployment impact" })
                {
                    StringAssert.Contains(workbook, $"name=\"{sheet}\"");
                }

                var environments = XDocument.Load(zip.GetEntry("xl/worksheets/sheet2.xml").Open()).ToString();
                StringAssert.Contains(environments, "Training");
                StringAssert.Contains(environments, "autoFilter");
            }
        }

        [TestMethod]
        public void Xlsx_ColumnNamesAndSheetNames()
        {
            Assert.AreEqual("A", XlsxWriter.ColumnName(0));
            Assert.AreEqual("Z", XlsxWriter.ColumnName(25));
            Assert.AreEqual("AA", XlsxWriter.ColumnName(26));
            Assert.AreEqual("AZ", XlsxWriter.ColumnName(51));
            var writer = new XlsxWriter();
            Assert.AreEqual("ab", writer.AddSheet("a/b", new[] { "x" }).Name);
            Assert.AreEqual("ab 2", writer.AddSheet("a:b", new[] { "x" }).Name);
            Assert.AreEqual("bad", XlsxWriter.Escape("b\u0001a\u0002d"));
        }

        [TestMethod]
        public void Csv_EscapesQuotesNewlinesAndFormulas()
        {
            Assert.AreEqual("plain", CsvExporter.Escape("plain"));
            Assert.AreEqual("\"a,b\"", CsvExporter.Escape("a,b"));
            Assert.AreEqual("\"say \"\"hi\"\"\"", CsvExporter.Escape("say \"hi\""));
            Assert.AreEqual("\"line1\nline2\"", CsvExporter.Escape("line1\nline2"));
            Assert.AreEqual("'=SUM(A1)", CsvExporter.Escape("=SUM(A1)"));
            Assert.AreEqual("'@cmd", CsvExporter.Escape("@cmd"));
        }

        [TestMethod]
        public void Csv_WritesEnvironmentsAndDifferences()
        {
            var result = SampleResult();
            var files = CsvExporter.Export(result, Path.Combine(folder, "r.csv"));
            Assert.AreEqual(2, files.Count);
            var lines = File.ReadAllLines(files[0]);
            Assert.AreEqual(5, lines.Length, "Header + 4 environments");
            StringAssert.Contains(File.ReadAllText(files[1]), "extra");
        }

        [TestMethod]
        public void Html_EncodesEverythingFromEnvironments()
        {
            var result = SampleResult();
            var html = HtmlReportExporter.Render(result, result.Results.First().Environment.Id);
            Assert.IsFalse(html.Contains("<script>x</script>"), "Script content must be encoded");
            StringAssert.Contains(html, "&lt;script&gt;x&lt;/script&gt;");
            StringAssert.Contains(html, "Diverged");
            StringAssert.Contains(html, "Deployment impact from Dev");
            StringAssert.Contains(html, "Line differences");
            Assert.IsFalse(html.Contains("<script"), "The report itself contains no script at all");
        }

        [TestMethod]
        public void FileNames_AreSafe()
        {
            var name = ReportText.DefaultFileName(SampleResult(), "xlsx");
            Assert.IsTrue(name.StartsWith("WebResource_new_-scripts-account.js_"), name);
            Assert.IsTrue(name.EndsWith(".xlsx"));
            Assert.IsFalse(name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0);
        }

        [TestMethod]
        public void Groups_RoundTripAndMatchTeammateConnectionsByUrl()
        {
            var mine = new SavedConnection(Guid.NewGuid(), "Contoso Prod", "Default", "https://contoso.crm.dynamics.com", null);
            var groups = new List<EnvironmentGroup>
            {
                new EnvironmentGroup
                {
                    Name = "Prod",
                    Color = "#A4262C",
                    Members = { new ConnectionRef { ConnectionId = Guid.NewGuid(), Name = "Teammate's prod", Url = "https://contoso.crm.dynamics.com/" } },
                },
            };

            var path = Path.Combine(folder, "groups.json");
            GroupFile.Save(path, groups);
            var loaded = GroupFile.Load(path);
            Assert.AreEqual("Prod", loaded.Single().Name);
            Assert.AreSame(mine, loaded.Single().Resolve(new[] { mine }).Single(), "Matched by URL although the connection id differs");

            var target = new List<EnvironmentGroup> { new EnvironmentGroup { Name = "prod" } };
            Assert.AreEqual(1, GroupFile.Merge(target, loaded));
            Assert.AreEqual(1, target.Count, "Same-name groups are merged");
            Assert.AreEqual(1, target[0].Members.Count);
        }

        [TestMethod]
        public void Ui_ScreensBuildAndShowAResult()
        {
            var result = SampleResult();
            RunSta(() =>
            {
                using (var view = new ResultsView())
                {
                    view.CreateControl();
                    view.ShowRunning(result.Results.Select(r => r.Environment).ToList());
                    view.Show(result);
                    Assert.AreSame(result, view.Result);
                    Assert.IsNotNull(view.ImpactSourceId);
                }

                using (var form = new DiffViewerForm(result, result.Baseline, result.Groups.Last()))
                {
                    form.CreateControl();
                }

                using (var selector = new ComponentSelector(ProviderRegistry.CreateDefault().All))
                {
                    selector.CreateControl();
                    selector.SetQuery(new ComponentQuery { Type = ComponentType.Form, Table = "account", Name = "Account", SubType = 2 });
                    var query = selector.GetQuery(out var problem);
                    Assert.IsNull(problem);
                    Assert.AreEqual(2, query.SubType);
                    selector.SetQuery(new ComponentQuery { Type = ComponentType.View });
                    Assert.IsNull(selector.GetQuery(out problem));
                    StringAssert.Contains(problem, "table");
                }

                using (var environments = new EnvironmentSelector())
                {
                    var a = new SavedConnection(Guid.NewGuid(), "Dev", "Default", "https://dev.crm.dynamics.com", null);
                    var b = new SavedConnection(Guid.NewGuid(), "Prod", "Default", "https://prod.crm.dynamics.com", null);
                    environments.SetData(new[] { a, b }, new List<EnvironmentGroup> { new EnvironmentGroup { Name = "Prod", Members = { ConnectionRef.From(b) } } }, new[] { b.Id });
                    Assert.AreEqual(b.Id, environments.Selected.Single().Id);
                    CollectionAssert.AreEqual(new[] { "Prod" }, environments.GroupsOf(b).ToList());
                }

                using (var options = new OptionsForm(new PluginSettings()))
                {
                    options.CreateControl();
                }
            });
        }

        private static void RunSta(Action action)
        {
            ExceptionDispatchInfo error = null;
            var thread = new Thread(() =>
            {
                try
                {
                    action();
                }
                catch (Exception ex)
                {
                    error = ExceptionDispatchInfo.Capture(ex);
                }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();
            error?.Throw();
        }
    }
}
