using System;
using System.Collections.Generic;
using System.Linq;
using System.ServiceModel;
using System.Threading;
using CrossEnvComponentComparer.Core.Compare;
using CrossEnvComponentComparer.Core.Data;
using CrossEnvComponentComparer.Core.Model;
using CrossEnvComponentComparer.Tests.Fakes;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Microsoft.Xrm.Sdk;

namespace CrossEnvComponentComparer.Tests.Engine
{
    [TestClass]
    public class ComparisonEngineTests
    {
        private const string ExtraRow =
            "<row><cell id=\"{e1f2a3b4-0000-4000-8000-000000000099}\"><labels><label description=\"Tier\" languagecode=\"1033\" /></labels>" +
            "<control id=\"new_tier\" classid=\"{3EF39988-22BB-4f0b-BBBE-64B5A3748AEE}\" datafieldname=\"new_tier\" /></cell></row>";

        private static readonly Guid FormId = Guid.NewGuid();

        private readonly Dictionary<Guid, FakeOrganizationService> services = new Dictionary<Guid, FakeOrganizationService>();
        private readonly List<EnvironmentRef> environments = new List<EnvironmentRef>();

        private static ComponentQuery AccountForm => new ComponentQuery { Type = ComponentType.Form, Table = "account", Name = "Account", SubType = 2 };

        private EnvironmentRef AddEnvironment(string name, Action<FakeOrganizationService> setup = null)
        {
            var env = new EnvironmentRef(Guid.NewGuid(), name, $"https://{name.ToLowerInvariant()}.crm.dynamics.com", new[] { name.StartsWith("Prod") ? "Prod" : "Non-prod" });
            var fake = new FakeOrganizationService(name);
            setup?.Invoke(fake);
            services[env.Id] = fake;
            environments.Add(env);
            return env;
        }

        private static Action<FakeOrganizationService> WithForm(string xml, string modifiedBy = "Ann Admin", Guid? id = null)
        {
            return fake => fake.Add(TestData.Form(xml, id ?? FormId, modifiedBy: modifiedBy));
        }

        private ServiceAttempt Connect(EnvironmentRef env)
        {
            return ServiceAttempt.Connected(new ReadOnlyOrganizationService(services[env.Id]));
        }

        private ComparisonResult Run(ComponentQuery query = null, Guid? reference = null, Func<EnvironmentRef, ServiceAttempt> connect = null, CancellationToken token = default)
        {
            var engine = new ComparisonEngine(ProviderRegistry.CreateDefault());
            var progress = new List<EnvironmentProgress>();
            var result = engine.Run(
                new ComparisonRequest { Query = query ?? AccountForm, Environments = environments, ReferenceEnvironmentId = reference },
                connect ?? Connect,
                p => { lock (progress) { progress.Add(p); } },
                token);
            Assert.AreEqual(environments.Count, progress.Count(p => p.Result != null), "Every environment reports completion");
            return result;
        }

        [TestMethod]
        public void FiveEnvironments_EveryStateIsReported_AndRunNeverStops()
        {
            var xml = TestData.Fixture("form_account_main.xml");
            var dev = AddEnvironment("Dev", WithForm(xml.Replace("<!--EXTRA_ROW-->", ExtraRow), "Dev Lead"));
            var test = AddEnvironment("Test", WithForm(TestData.RegenerateLayoutIds(xml)));
            var uat = AddEnvironment("UAT", WithForm(xml));
            var prod = AddEnvironment("Prod", WithForm(xml));
            var training = AddEnvironment("Training");
            var restricted = AddEnvironment("Restricted", f => f.FailWith = () => new FaultException<OrganizationServiceFault>(
                new OrganizationServiceFault { ErrorCode = unchecked((int)0x80040220), Message = "Principal user is missing prvReadSystemForm privilege." }));
            var offline = AddEnvironment("Offline");

            var result = Run(connect: env => env.Id == offline.Id
                ? new ServiceAttempt { FailureState = ResultState.Unreachable, Error = "The remote name could not be resolved" }
                : Connect(env));

            ResultState StateOf(EnvironmentRef e) => result.Results.Single(r => r.Environment == e).State;
            Assert.AreEqual(ResultState.Found, StateOf(dev));
            Assert.AreEqual(ResultState.NotFound, StateOf(training));
            Assert.AreEqual(ResultState.NoAccess, StateOf(restricted));
            Assert.AreEqual(ResultState.Unreachable, StateOf(offline));
            StringAssert.Contains(result.Results.Single(r => r.Environment == restricted).Guidance, "System Customizer");
            StringAssert.Contains(result.Results.Single(r => r.Environment == training).Guidance, "not found");

            Assert.AreEqual(2, result.Groups.Count);
            var majority = result.Groups[0];
            Assert.IsTrue(majority.IsMajority && majority.IsBaseline);
            CollectionAssert.AreEquivalent(new[] { "Prod", "Test", "UAT" }, majority.Members.Select(m => m.Environment.Name).ToList());
            Assert.AreEqual("A", majority.Label);
            Assert.AreEqual(8, majority.VersionId.Length);

            var variant = result.Groups[1];
            Assert.AreEqual("Dev", variant.Members.Single().Environment.Name);
            CollectionAssert.Contains(variant.DifferencesFromBaseline.Select(d => d.Describe()).ToList(), "+ Field new_tier (Tier)");
            Assert.AreEqual("Dev Lead", variant.Representative.Audit.ModifiedBy);

            var a = result.Assessment;
            Assert.AreEqual(OverallStatus.Diverged, a.Status);
            Assert.AreEqual(4, a.FoundCount);
            Assert.AreEqual(1, a.MissingCount);
            Assert.AreEqual(2, a.UnverifiedCount);
            Assert.AreEqual(DivergenceLevel.Low, a.Level);
            CollectionAssert.Contains(a.Qualifiers, "Missing in 1 environment(s)");
            CollectionAssert.Contains(a.Qualifiers, "Could not verify 2 environment(s)");
            Assert.IsFalse(a.SafeToDeploy);
        }

        [TestMethod]
        public void AllIdentical_IsAligned_AndSafeToDeploy()
        {
            var xml = TestData.Fixture("form_account_main.xml");
            AddEnvironment("Dev", WithForm(xml));
            AddEnvironment("Test", WithForm(TestData.RegenerateLayoutIds(xml), "Other User"));
            AddEnvironment("Prod", WithForm(xml));

            var result = Run();
            Assert.AreEqual(OverallStatus.Aligned, result.Assessment.Status);
            Assert.IsTrue(result.Assessment.SafeToDeploy);
            Assert.AreEqual(1, result.Groups.Count);
            StringAssert.StartsWith(result.Assessment.Headline, "All 3 environments");
        }

        [TestMethod]
        public void AlignedButMissingSomewhere_IsNotSafeToDeploy()
        {
            var xml = TestData.Fixture("form_account_main.xml");
            AddEnvironment("Dev", WithForm(xml));
            AddEnvironment("Prod");
            var result = Run();
            Assert.AreEqual(OverallStatus.Aligned, result.Assessment.Status);
            Assert.IsFalse(result.Assessment.SafeToDeploy);
            StringAssert.StartsWith(result.Assessment.Headline, "Same version wherever present (1 of 2");
        }

        [TestMethod]
        public void NotFoundAnywhere_GivesGuidance()
        {
            AddEnvironment("Dev");
            AddEnvironment("Test");
            var result = Run();
            Assert.AreEqual(OverallStatus.NotFoundAnywhere, result.Assessment.Status);
            Assert.AreEqual(0, result.Groups.Count);
            StringAssert.Contains(result.Assessment.Detail, "Search");
        }

        [TestMethod]
        public void ReferenceEnvironment_BecomesBaseline_EvenWhenInMinority()
        {
            var xml = TestData.Fixture("form_account_main.xml");
            var dev = AddEnvironment("Dev", WithForm(xml.Replace("<!--EXTRA_ROW-->", ExtraRow)));
            AddEnvironment("Test", WithForm(xml));
            AddEnvironment("Prod", WithForm(xml));

            var result = Run(reference: dev.Id);
            var baseline = result.Baseline;
            Assert.AreEqual("Dev", baseline.Members.Single().Environment.Name);
            Assert.IsFalse(baseline.IsMajority);
            var other = result.Groups.Single(g => !g.IsBaseline);
            CollectionAssert.Contains(other.DifferencesFromBaseline.Select(d => d.Describe()).ToList(), "− Field new_tier (Tier)");
        }

        [TestMethod]
        public void AmbiguousMatch_PicksTheIdOtherEnvironmentsHave()
        {
            var xml = TestData.Fixture("form_account_main.xml");
            var copyId = Guid.NewGuid();
            var dev = AddEnvironment("Dev", f =>
            {
                f.Add(TestData.Form(xml.Replace("<!--EXTRA_ROW-->", ExtraRow), copyId));
                f.Add(TestData.Form(xml, FormId));
            });
            AddEnvironment("Test", WithForm(xml));
            AddEnvironment("Prod", WithForm(xml));

            var result = Run();
            var devResult = result.Results.Single(r => r.Environment == dev);
            Assert.IsTrue(devResult.IsAmbiguous);
            Assert.AreEqual(FormId, devResult.Definition.Id);
            Assert.AreEqual(OverallStatus.Aligned, result.Assessment.Status);
            StringAssert.Contains(devResult.Message, "2 components match");
        }

        [TestMethod]
        public void PreferredId_MatchesRenamedComponent()
        {
            var xml = TestData.Fixture("form_account_main.xml");
            AddEnvironment("Dev", f => f.Add(TestData.Form(xml, FormId, name: "Account (renamed)")));
            AddEnvironment("Test", WithForm(xml));
            var query = AccountForm;
            query.PreferredId = FormId;
            var result = Run(query);
            Assert.AreEqual(2, result.Assessment.FoundCount);
        }

        [TestMethod]
        public void Cancellation_MarksRemainingEnvironmentsCancelled()
        {
            AddEnvironment("Dev", WithForm(TestData.Fixture("form_account_main.xml")));
            using (var cts = new CancellationTokenSource())
            {
                cts.Cancel();
                var result = Run(token: cts.Token);
                Assert.AreEqual(ResultState.Cancelled, result.Results.Single().State);
                Assert.AreEqual(OverallStatus.NoData, result.Assessment.Status);
            }
        }

        [TestMethod]
        public void SlowEnvironment_TimesOutWithoutBlockingOthers()
        {
            var xml = TestData.Fixture("form_account_main.xml");
            AddEnvironment("Fast", WithForm(xml));
            AddEnvironment("Slow", f =>
            {
                f.Add(TestData.Form(xml, FormId));
                f.FailWith = () =>
                {
                    Thread.Sleep(3000);
                    return null;
                };
            });

            var engine = new ComparisonEngine(ProviderRegistry.CreateDefault());
            var result = engine.Run(
                new ComparisonRequest { Query = AccountForm, Environments = environments, Timeout = TimeSpan.FromMilliseconds(300) },
                Connect);
            Assert.AreEqual(ResultState.Found, result.Results.Single(r => r.Environment.Name == "Fast").State);
            var slow = result.Results.Single(r => r.Environment.Name == "Slow");
            Assert.AreEqual(ResultState.Unreachable, slow.State);
            StringAssert.Contains(slow.Message, "No answer");
        }

        [TestMethod]
        public void DeploymentImpact_FromDev()
        {
            var xml = TestData.Fixture("form_account_main.xml");
            var dev = AddEnvironment("Dev", WithForm(xml.Replace("<!--EXTRA_ROW-->", ExtraRow)));
            var test = AddEnvironment("Test", WithForm(xml));
            var uat = AddEnvironment("UAT", WithForm(xml.Replace("<!--EXTRA_ROW-->", ExtraRow)));
            var hotfixed = AddEnvironment("Prod", WithForm(xml.Replace("<!--EXTRA_ROW-->",
                "<row><cell><control id=\"new_hotfix\" datafieldname=\"new_hotfix\" /></cell></row>")));
            var empty = AddEnvironment("Training");

            var rows = DeploymentImpactAnalyzer.Analyze(Run(), dev.Id).ToDictionary(r => r.Target.Environment);
            Assert.AreEqual(ImpactOutcome.Source, rows[dev].Outcome);
            Assert.AreEqual(ImpactOutcome.NoChange, rows[uat].Outcome);
            Assert.AreEqual(ImpactOutcome.WillUpdate, rows[test].Outcome);
            Assert.IsFalse(rows[test].MayOverwriteLocalChanges, "Test only gains a field");
            Assert.AreEqual(ImpactOutcome.WillUpdate, rows[hotfixed].Outcome);
            Assert.IsTrue(rows[hotfixed].MayOverwriteLocalChanges, "Prod has a hotfix field Dev does not have");
            StringAssert.Contains(rows[hotfixed].Summary, "may be overwritten");
            Assert.AreEqual(ImpactOutcome.WillCreate, rows[empty].Outcome);
        }

        [TestMethod]
        public void ErrorClassifier_MapsCommonFailures()
        {
            Assert.AreEqual(ResultState.Unreachable, ErrorClassifier.Classify(new TimeoutException("x")).State);
            Assert.AreEqual(ResultState.Unreachable, ErrorClassifier.Classify(new AggregateException(new CommunicationException("down"))).State);
            Assert.AreEqual(ResultState.NotFound, ErrorClassifier.Classify(new FaultException<OrganizationServiceFault>(
                new OrganizationServiceFault { ErrorCode = unchecked((int)0x80040217), Message = "x does not exist" })).State);
            Assert.AreEqual(ResultState.NoAccess, ErrorClassifier.Classify(new FaultException<OrganizationServiceFault>(
                new OrganizationServiceFault { ErrorCode = unchecked((int)0x80040220), Message = "denied" }), "forms").State);
            Assert.AreEqual(ResultState.Error, ErrorClassifier.Classify(new InvalidOperationException("boom")).State);
        }

        [TestMethod]
        public void OlderPlatformWithoutAColumn_RetriesWithAllColumns()
        {
            var xml = TestData.Fixture("form_account_main.xml");
            var calls = 0;
            AddEnvironment("OnPrem", f =>
            {
                f.Add(TestData.Form(xml, FormId));
                var inner = f;
                f.QueryHandler = query =>
                {
                    calls++;
                    var qe = (Microsoft.Xrm.Sdk.Query.QueryExpression)query;
                    if (!qe.ColumnSet.AllColumns)
                    {
                        throw new FaultException<OrganizationServiceFault>(new OrganizationServiceFault
                        {
                            ErrorCode = unchecked((int)0x80041103),
                            Message = "'systemform' entity doesn't contain attribute with Name = 'formactivationstate'.",
                        });
                    }

                    return new EntityCollection(inner.Table("systemform").ToList());
                };
            });
            AddEnvironment("Online", WithForm(xml));

            var result = Run();
            Assert.AreEqual(2, result.Assessment.FoundCount);
            Assert.AreEqual(2, calls, "First attempt fails, retry with all columns succeeds");
        }

        [TestMethod]
        public void VersionLabels()
        {
            Assert.AreEqual("A", VersionGrouper.LabelFor(0));
            Assert.AreEqual("Z", VersionGrouper.LabelFor(25));
            Assert.AreEqual("AA", VersionGrouper.LabelFor(26));
        }
    }
}
