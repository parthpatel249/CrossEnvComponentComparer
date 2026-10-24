using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.ExceptionServices;
using System.Text;
using System.Threading;
using System.Xml.Linq;
using CrossEnvComponentComparer.Core.Batch;
using CrossEnvComponentComparer.Core.Compare;
using CrossEnvComponentComparer.Core.Data;
using CrossEnvComponentComparer.Core.Export;
using CrossEnvComponentComparer.Core.Model;
using CrossEnvComponentComparer.Tests.Fakes;
using CrossEnvComponentComparer.UI;
using Microsoft.Crm.Sdk.Messages;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Microsoft.Xrm.Sdk;

namespace CrossEnvComponentComparer.Tests.Batch
{
    [TestClass]
    public class BatchTests
    {
        internal const string Input =
            "Account; Active Accounts; new_/scripts/account.js; Salesperson; Account - Credit check;\n" +
            "Missing thing; view:Account@account; ribbon:new.account.Command.Approve@account; Account script; Only In Test";

        private static readonly ProviderRegistry Registry = ProviderRegistry.CreateDefault();

        // ---------------------------------------------------------------- Parser

        [TestMethod]
        public void Parser_SplitsTrimsAndDeduplicates()
        {
            var tokens = BatchParser.Parse(" a ;b\r\n\nc; a ;;", Registry.All);
            CollectionAssert.AreEqual(new[] { "a", "b", "c" }, tokens.Select(t => t.Name).ToList());
            CollectionAssert.AreEqual(new[] { 1, 2, 3 }, tokens.Select(t => t.Number).ToList());
        }

        [TestMethod]
        public void Parser_PrefixesAndTables()
        {
            var tokens = BatchParser.Parse(
                "view:Active Accounts@account; JS : new_/x.js; security role:Salesperson; ribbon:new.cmd@Contact; Account@account; ribbon:@account", Registry.All);
            Assert.AreEqual(ComponentType.View, tokens[0].ExplicitType);
            Assert.AreEqual("Active Accounts", tokens[0].Name);
            Assert.AreEqual("account", tokens[0].Table);
            Assert.AreEqual(ComponentType.WebResource, tokens[1].ExplicitType);
            Assert.AreEqual("new_/x.js", tokens[1].Name);
            Assert.AreEqual(ComponentType.SecurityRole, tokens[2].ExplicitType);
            Assert.AreEqual(ComponentType.RibbonCommand, tokens[3].ExplicitType);
            Assert.AreEqual("contact", tokens[3].Table);
            Assert.IsNull(tokens[4].ExplicitType);
            Assert.AreEqual("Account", tokens[4].Name);
            Assert.AreEqual("account", tokens[4].Table);
            Assert.AreEqual(string.Empty, tokens[5].Name, "A whole-table ribbon needs no command id");
        }

        [TestMethod]
        public void Parser_StepNamesWithColonsAreNotPrefixes()
        {
            var token = BatchParser.Parse("Contoso.Plugins.AccountPlugin: Update of account", Registry.All).Single();
            Assert.IsNull(token.ExplicitType);
            Assert.AreEqual("Contoso.Plugins.AccountPlugin: Update of account", token.Name);
            Assert.AreEqual(ComponentType.PluginStep, BatchParser.GuessFromSyntax(token));
            Assert.AreEqual(ComponentType.WebResource, BatchParser.GuessFromSyntax(BatchParser.Parse("new_/css/site.CSS", Registry.All).Single()));
            Assert.IsNull(BatchParser.GuessFromSyntax(BatchParser.Parse("Account", Registry.All).Single()));
        }

        [TestMethod]
        public void Parser_EmailLikeAtSignIsNotATable()
        {
            var token = BatchParser.Parse("Notify sales@contoso.com", Registry.All).Single();
            Assert.IsNull(token.Table);
            Assert.AreEqual("Notify sales@contoso.com", token.Name);
        }

        // ---------------------------------------------------------------- Detection

        [TestMethod]
        public void Detection_FindsTypesAcrossEnvironments()
        {
            var lab = new Lab();
            var detections = new ComponentDetector(Registry).Detect(BatchParser.Parse(Input, Registry.All), lab.Environments, lab.Connect);
            TokenDetection D(string raw) => detections.Single(d => d.Token.Raw == raw);

            var account = D("Account");
            Assert.AreEqual(DetectionStatus.Ambiguous, account.Status);
            Assert.AreEqual(2, account.Candidates.Count);
            Assert.AreEqual(ComponentType.Form, account.Candidates[0].Type);
            Assert.AreEqual(2, account.Candidates[0].Query.SubType, "Main form first");
            Assert.IsTrue(account.Candidates[0].Include);
            Assert.IsFalse(account.Candidates[1].Include, "Quick create form is offered but not ticked");
            Assert.AreEqual("Form · Main · account", account.Candidates[0].Description);

            Assert.AreEqual(ComponentType.View, D("Active Accounts").Candidates.Single().Type);
            Assert.AreEqual(ComponentType.WebResource, D("new_/scripts/account.js").Candidates.Single().Type);
            Assert.AreEqual(ComponentType.SecurityRole, D("Salesperson").Candidates.Single().Type);
            Assert.AreEqual(ComponentType.Process, D("Account - Credit check").Candidates.Single().Type);

            var byDisplayName = D("Account script").Candidates.Single();
            Assert.AreEqual("new_/scripts/account.js", byDisplayName.Query.Name, "Display name resolves to the unique name");
            Assert.AreEqual(3, byDisplayName.DuplicateOf, "Same script as entry 3");
            Assert.IsFalse(byDisplayName.Include, "Not compared twice");
            StringAssert.Contains(D("Account script").Message, "Same component as entry 3");

            Assert.AreEqual("Test", D("Only In Test").Candidates.Single().FoundIn, "Not in Dev, found in the next environment");

            var missing = D("Missing thing");
            Assert.AreEqual(DetectionStatus.NotFound, missing.Status);
            StringAssert.Contains(missing.Message, "Not found");

            var explicitView = D("view:Account@account");
            Assert.AreEqual(DetectionStatus.Explicit, explicitView.Status);
            Assert.IsTrue(explicitView.Candidates.Single().Include);

            var ribbon = D("ribbon:new.account.Command.Approve@account");
            Assert.AreEqual(DetectionStatus.Explicit, ribbon.Status);
            Assert.AreEqual("account", ribbon.Candidates.Single().Query.Table);
        }

        [TestMethod]
        public void Detection_UnreachableFirstEnvironment_UsesTheNextOne()
        {
            var lab = new Lab();
            var detections = new ComponentDetector(Registry).Detect(
                BatchParser.Parse("Salesperson", Registry.All),
                lab.Environments,
                e => e.Name == "Dev" ? new ServiceAttempt { Error = "offline" } : lab.Connect(e));
            Assert.AreEqual("Test", detections.Single().Candidates.Single().FoundIn);
        }

        // ---------------------------------------------------------------- Runner

        [TestMethod]
        public void Runner_ComparesEveryTickedComponent()
        {
            var lab = new Lab();
            var batch = lab.Run(Input);
            BatchItemResult Item(string label, ComponentType type) => batch.Items.Single(i => i.Item.Label == label && i.Item.Query.Type == type);

            Assert.AreEqual(8, batch.Items.Count, "10 entries: 1 not recognised, 1 duplicate; 'Account' ticks only the main form");
            Assert.AreEqual(1, batch.Items.Count(i => i.Item.Query.Type == ComponentType.WebResource), "Script entered twice is compared once");
            Assert.AreEqual(1, batch.NotDetected.Count);

            Assert.AreEqual(BatchItemStatus.Aligned, Item("Account", ComponentType.Form).Status);
            var view = Item("Active Accounts", ComponentType.View);
            Assert.AreEqual(BatchItemStatus.Diverged, view.Status);
            CollectionAssert.AreEqual(new[] { "Test" }.ToList(), view.DifferentIn.ToList());

            var script = batch.Items.First(i => i.Item.Query.Type == ComponentType.WebResource);
            Assert.AreEqual("Aligned (with gaps)", script.StatusText);
            CollectionAssert.AreEqual(new[] { "Test" }.ToList(), script.MissingIn.ToList());

            Assert.AreEqual(BatchItemStatus.Diverged, Item("Salesperson", ComponentType.SecurityRole).Status);
            Assert.AreEqual(BatchItemStatus.NotFound, Item("Account", ComponentType.View).Status, "Explicit type not found anywhere is reported, not dropped");
            Assert.AreEqual(BatchItemStatus.Diverged, batch.Items.Single(i => i.Item.Query.Type == ComponentType.RibbonCommand).Status, "Ribbon path works end to end");
            Assert.AreEqual(OverallStatus.Diverged, batch.OverallStatus);
            StringAssert.Contains(batch.Headline, "of 8 components diverged");
            Assert.IsTrue(batch.Qualifiers.Any(q => q.Contains("not recognised")));
        }

        [TestMethod]
        public void Runner_Cancelled_MarksItemsCancelled()
        {
            var lab = new Lab();
            using (var cts = new CancellationTokenSource())
            {
                cts.Cancel();
                var batch = lab.Run("Salesperson; Active Accounts", cts.Token);
                Assert.IsTrue(batch.Items.All(i => i.Status == BatchItemStatus.Cancelled));
            }
        }

        [TestMethod]
        public void Matrix_CellsDescribeEachEnvironment()
        {
            var lab = new Lab();
            var batch = lab.Run("Active Accounts; new_/scripts/account.js");
            var view = batch.Items[0];
            var dev = batch.Environments.Single(e => e.Name == "Dev");
            var test = batch.Environments.Single(e => e.Name == "Test");
            var kinds = new[] { BatchMatrix.Cell(view, dev).Kind, BatchMatrix.Cell(view, test).Kind };
            CollectionAssert.AreEquivalent(new[] { MatrixCellKind.Baseline, MatrixCellKind.Other }, kinds);
            Assert.AreEqual(MatrixCellKind.Missing, BatchMatrix.Cell(batch.Items[1], test).Kind);
            Assert.AreEqual("—", BatchMatrix.Cell(batch.Items[1], test).Short);
        }

        // ---------------------------------------------------------------- Exports

        [TestMethod]
        public void Exports_AllFormats()
        {
            var lab = new Lab();
            var batch = lab.Run(Input);
            var folder = Path.Combine(Path.GetTempPath(), "cecc-batch-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            try
            {
                var xlsx = Path.Combine(folder, "b.xlsx");
                BatchExcelExporter.Export(batch, xlsx);
                using (var zip = ZipFile.OpenRead(xlsx))
                {
                    foreach (var entry in zip.Entries.Where(e => e.FullName.EndsWith(".xml") || e.FullName.EndsWith(".rels")))
                    {
                        using (var s = entry.Open())
                        {
                            XDocument.Load(s);
                        }
                    }

                    var workbook = XDocument.Load(zip.GetEntry("xl/workbook.xml").Open()).ToString();
                    foreach (var sheet in new[] { "Summary", "Components", "Matrix", "Environments", "Differences", "Not recognised" })
                    {
                        StringAssert.Contains(workbook, $"name=\"{sheet}\"");
                    }
                }

                var csv = BatchCsvExporter.Export(batch, Path.Combine(folder, "b.csv"));
                Assert.AreEqual(3, csv.Count);
                StringAssert.Contains(File.ReadAllText(csv[1]), "Missing thing");

                var html = BatchHtmlExporter.Render(batch);
                StringAssert.Contains(html, "Environment matrix");
                StringAssert.Contains(html, "id=\"c1\"");
                Assert.IsFalse(html.Contains("<script"));
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        // ---------------------------------------------------------------- UI

        [TestMethod]
        public void Ui_BatchScreensBuild()
        {
            var lab = new Lab();
            var tokens = BatchParser.Parse(Input, Registry.All);
            var detections = new ComponentDetector(Registry).Detect(tokens, lab.Environments, lab.Connect);
            var batch = lab.Run(Input);
            ExceptionDispatchInfo error = null;
            var thread = new Thread(() =>
            {
                try
                {
                    using (var view = new BatchView())
                    {
                        view.CreateControl();
                        view.ShowDetection(detections);
                        var items = view.SelectedItems();
                        Assert.AreEqual(8, items.Count);
                        view.ShowRunning(items, lab.Environments);
                        view.ShowProgress(new BatchProgress(0, items.Count, items[0], null));
                        view.ShowResult(batch);
                        Assert.AreSame(batch, view.Result);
                    }

                    using (var input = new BatchInputPanel(Registry.All))
                    {
                        input.CreateControl();
                        input.InputText = Input;
                        StringAssert.Contains(input.Normalized, "Only In Test");
                    }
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

        /// <summary>Two fake environments with a mix of components and some deliberate drift.</summary>
        internal sealed class Lab
        {
            private readonly Dictionary<Guid, FakeOrganizationService> services = new Dictionary<Guid, FakeOrganizationService>();

            public Lab(bool rich = false)
            {
                var formXml = TestData.Fixture("form_account_main.xml");
                var js = TestData.Fixture("account.js");
                var ribbon = TestData.Fixture("ribbon_account.xml");
                const string fetch = "<fetch><entity name=\"account\"><attribute name=\"name\" /><filter><condition attribute=\"statecode\" operator=\"eq\" value=\"0\" /></filter></entity></fetch>";
                const string layout = "<grid name=\"resultset\" object=\"1\"><row name=\"result\" id=\"accountid\"><cell name=\"name\" width=\"300\" /></row></grid>";

                Add("Dev", f =>
                {
                    f.Add(TestData.Form(formXml));
                    f.Add(QuickCreate(formXml));
                    f.Add(TestData.View(fetch, layout));
                    f.Add(TestData.WebResource(js));
                    f.Add(Role("Salesperson"));
                    f.Add(Workflow("Account - Credit check"));
                    Ribbon(f, ribbon);
                });
                Add("Test", f =>
                {
                    f.Add(TestData.Form(TestData.RegenerateLayoutIds(formXml)));
                    f.Add(TestData.View(fetch, layout.Replace("</row>", "<cell name=\"telephone1\" width=\"100\" /></row>")));
                    f.Add(Role("Salesperson", "prvDeleteAccount"));
                    f.Add(Workflow("Account - Credit check"));
                    f.Add(Workflow("Only In Test"));
                    Ribbon(f, ribbon.Replace("Sequence=\"45\"", "Sequence=\"55\""));
                });

                if (!rich)
                {
                    return;
                }

                Add("UAT", f =>
                {
                    f.Add(TestData.Form(formXml));
                    f.Add(TestData.View(fetch, layout));
                    f.Add(TestData.WebResource(js));
                    f.Add(Role("Salesperson"));
                    f.Add(Workflow("Account - Credit check"));
                    f.Add(Workflow("Only In Test"));
                    Ribbon(f, ribbon);
                });
                Add("Prod", f =>
                {
                    f.Add(TestData.Form(formXml));
                    f.Add(TestData.View(fetch, layout));
                    f.Add(TestData.WebResource(js.Replace("< 7", "< 8")));
                    f.Add(Role("Salesperson"));
                    f.Add(Workflow("Account - Credit check"));
                    Ribbon(f, ribbon);
                });
                Add("Training", f => f.FailWith = () => new System.ServiceModel.FaultException<OrganizationServiceFault>(
                    new OrganizationServiceFault { ErrorCode = unchecked((int)0x80040220), Message = "Principal user is missing read privileges." }));
            }

            public List<EnvironmentRef> Environments { get; } = new List<EnvironmentRef>();

            public ServiceAttempt Connect(EnvironmentRef environment)
            {
                return ServiceAttempt.Connected(new ReadOnlyOrganizationService(services[environment.Id]));
            }

            public BatchResult Run(string input, CancellationToken cancel = default)
            {
                var tokens = BatchParser.Parse(input, Registry.All);
                var detections = new ComponentDetector(Registry).Detect(tokens, Environments, Connect);
                return BatchRunner.Run(new ComparisonEngine(Registry), BatchItem.FromDetection(detections), Environments, new NormalizationOptions(), 4,
                    Connect, null, cancel, detections);
            }

            private void Add(string name, Action<FakeOrganizationService> setup)
            {
                var env = new EnvironmentRef(Guid.NewGuid(), name, $"https://{name.ToLowerInvariant()}.crm.dynamics.com", new[] { name });
                var fake = new FakeOrganizationService(name);
                setup(fake);
                services[env.Id] = fake;
                Environments.Add(env);
            }

            private static Entity QuickCreate(string formXml)
            {
                var form = TestData.Form(formXml);
                form["type"] = new OptionSetValue(7);
                return form;
            }

            private static Entity Role(string name, string extraPrivilege = null)
            {
                var role = new Entity("role", Guid.NewGuid()) { ["name"] = name, ["modifiedon"] = TestData.Modified };
                role["privileges"] = extraPrivilege;
                return role;
            }

            private static Entity Workflow(string name)
            {
                return new Entity("workflow", Guid.NewGuid())
                {
                    ["name"] = name,
                    ["type"] = new OptionSetValue(1),
                    ["category"] = new OptionSetValue(0),
                    ["statecode"] = new OptionSetValue(1),
                    ["primaryentity"] = "account",
                    ["xaml"] = TestData.Fixture("workflow.xaml"),
                    ["modifiedon"] = TestData.Modified,
                };
            }

            /// <summary>Answers RetrieveEntityRibbon with a zipped ribbon document, and role privilege queries.</summary>
            private static void Ribbon(FakeOrganizationService fake, string ribbonXml)
            {
                fake.OnExecute("RetrieveEntityRibbon", request =>
                {
                    var response = new RetrieveEntityRibbonResponse();
                    response.Results["CompressedEntityXml"] = Zip(ribbonXml);
                    return response;
                });

                fake.QueryHandler = query =>
                {
                    var qe = (Microsoft.Xrm.Sdk.Query.QueryExpression)query;
                    if (qe.EntityName != "roleprivileges")
                    {
                        return null;
                    }

                    var roleId = (Guid)qe.Criteria.Conditions.Single(c => c.AttributeName == "roleid").Values[0];
                    var role = fake.Table("role").Single(r => r.Id == roleId);
                    var privileges = new List<string> { "prvReadAccount", "prvWriteAccount" };
                    if (role.GetAttributeValue<string>("privileges") != null)
                    {
                        privileges.Add(role.GetAttributeValue<string>("privileges"));
                    }

                    return new EntityCollection(privileges.Select(p => new Entity("roleprivileges", Guid.NewGuid())
                    {
                        ["privilegedepthmask"] = 8,
                        ["p.name"] = new AliasedValue("privilege", "name", p),
                    }).ToList());
                };
            }

            private static byte[] Zip(string xml)
            {
                using (var stream = new MemoryStream())
                {
                    using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, true))
                    using (var writer = new StreamWriter(zip.CreateEntry("RibbonXml.xml").Open(), new UTF8Encoding(false)))
                    {
                        writer.Write(xml);
                    }

                    return stream.ToArray();
                }
            }
        }
    }
}
