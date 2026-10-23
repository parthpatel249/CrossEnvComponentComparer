using System;
using System.Collections.Generic;
using System.Linq;
using CrossEnvComponentComparer.Core.Compare;
using CrossEnvComponentComparer.Core.Data.Providers;
using CrossEnvComponentComparer.Core.Model;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Microsoft.Xrm.Sdk;

namespace CrossEnvComponentComparer.Tests.Providers
{
    [TestClass]
    public class OtherProviderTests
    {
        private static readonly NormalizationOptions Defaults = new NormalizationOptions();

        private static string Hash(ComponentDefinition d) => VersionHasher.Hash(d.Canonical);

        private static List<string> Diff(ComponentDefinition a, ComponentDefinition b) =>
            SemanticDiff.Compare(a.Items, b.Items).Select(d => d.Describe()).ToList();

        // ---------- Security roles ----------

        private static Entity Role() => new Entity("role", Guid.NewGuid())
        {
            ["name"] = "Salesperson",
            ["isinherited"] = new OptionSetValue(1),
            ["modifiedon"] = TestData.Modified,
            ["modifiedby"] = TestData.User("Ann Admin"),
        };

        private static KeyValuePair<string, int> P(string name, int depth) => new KeyValuePair<string, int>(name, depth);

        [TestMethod]
        public void Role_PrivilegeOrderIsIrrelevant_DepthChangeIsReported()
        {
            var a = SecurityRoleProvider.Build(Role(), new[] { P("prvReadAccount", 2), P("prvWriteAccount", 1), P("prvExportToExcel", 8) });
            var b = SecurityRoleProvider.Build(Role(), new[] { P("prvExportToExcel", 8), P("prvWriteAccount", 1), P("prvReadAccount", 2) });
            var c = SecurityRoleProvider.Build(Role(), new[] { P("prvExportToExcel", 8), P("prvWriteAccount", 1), P("prvReadAccount", 8), P("prvDeleteAccount", 1) });
            Assert.AreEqual(Hash(a), Hash(b));
            var diffs = Diff(a, c);
            CollectionAssert.Contains(diffs, "~ Privilege prvReadAccount (Account › Read): Business Unit → Organization");
            CollectionAssert.Contains(diffs, "+ Privilege prvDeleteAccount (Account › Delete)");
        }

        [TestMethod]
        public void Role_FriendlyNamesAndDepths()
        {
            Assert.AreEqual("Account › AppendTo", SecurityRoleProvider.FriendlyName("prvAppendToAccount"));
            Assert.AreEqual("Contact › Append", SecurityRoleProvider.FriendlyName("prvAppendContact"));
            Assert.AreEqual("ExportToExcel", SecurityRoleProvider.FriendlyName("prvExportToExcel"));
            Assert.AreEqual("Parent: Child Business Units", SecurityRoleProvider.DepthName(4));
            Assert.AreEqual("User", SecurityRoleProvider.DepthName(1));
        }

        // ---------- Plugin steps ----------

        private static Entity Step(string filtering, string runAs = null) => new Entity("sdkmessageprocessingstep", Guid.NewGuid())
        {
            ["name"] = "Contoso.Plugins.AccountPlugin: Update of account",
            ["eventhandler"] = new EntityReference("plugintype", Guid.NewGuid()) { Name = "Contoso.Plugins.AccountPlugin" },
            ["sdkmessageid"] = new EntityReference("sdkmessage", Guid.NewGuid()) { Name = "Update" },
            ["filter.primaryobjecttypecode"] = new AliasedValue("sdkmessagefilter", "primaryobjecttypecode", "account"),
            ["stage"] = new OptionSetValue(20),
            ["mode"] = new OptionSetValue(0),
            ["rank"] = 1,
            ["filteringattributes"] = filtering,
            ["impersonatinguserid"] = runAs == null ? null : TestData.User(runAs),
            ["statecode"] = new OptionSetValue(0),
            ["modifiedon"] = TestData.Modified,
        };

        private static Entity Image(string alias, string attributes) => new Entity("sdkmessageprocessingstepimage", Guid.NewGuid())
        {
            ["entityalias"] = alias,
            ["imagetype"] = new OptionSetValue(0),
            ["messagepropertyname"] = "Target",
            ["attributes"] = attributes,
        };

        [TestMethod]
        public void Step_AttributeOrderAndCase_AreIgnored()
        {
            var a = PluginStepProvider.Build(Step("name,telephone1"), new[] { Image("pre", "name,revenue") });
            var b = PluginStepProvider.Build(Step("Telephone1, name"), new[] { Image("pre", "revenue,name") });
            Assert.AreEqual(Hash(a), Hash(b));
        }

        [TestMethod]
        public void Step_FilteringAttributeRunAsAndImageChanges_AreReported()
        {
            var a = PluginStepProvider.Build(Step("name,telephone1"), new[] { Image("pre", "name") });
            var b = PluginStepProvider.Build(Step("name,telephone1,creditlimit", "Integration User"), new[] { Image("pre", "name,creditlimit") });
            var diffs = Diff(a, b);
            CollectionAssert.Contains(diffs, "+ Filtering attribute creditlimit");
            CollectionAssert.Contains(diffs, "~ Property Run as: Calling user → Integration User");
            Assert.IsTrue(diffs.Any(d => d.StartsWith("~ Image pre")), string.Join("\n", diffs));
        }

        // ---------- Processes ----------

        private static Entity Flow(string clientData) => new Entity("workflow", Guid.NewGuid())
        {
            ["name"] = "Notify sales on new account",
            ["category"] = new OptionSetValue(5),
            ["statecode"] = new OptionSetValue(1),
            ["primaryentity"] = "none",
            ["clientdata"] = clientData,
            ["modifiedon"] = TestData.Modified,
        };

        private static Entity Workflow(string xaml, int state = 1) => new Entity("workflow", Guid.NewGuid())
        {
            ["name"] = "Account - Credit check",
            ["category"] = new OptionSetValue(0),
            ["statecode"] = new OptionSetValue(state),
            ["primaryentity"] = "account",
            ["triggeroncreate"] = true,
            ["triggeronupdateattributelist"] = "creditlimit,name",
            ["xaml"] = xaml,
            ["modifiedon"] = TestData.Modified,
        };

        [TestMethod]
        public void Flow_KeyOrderAndDesignerIds_AreNoise_ActionChangeIsReported()
        {
            var json = TestData.Fixture("flow_clientdata.json");
            var a = ProcessProvider.Build(Flow(json), Defaults);
            var noisy = json.Replace("8f1e1c2a-1111-4c55-9a4e-2b2a5e7d0002", Guid.NewGuid().ToString())
                .Replace("\"schemaVersion\": \"1.0.0.0\"", "\"schemaVersion\":\"1.0.0.0\"");
            Assert.AreEqual(Hash(a), Hash(ProcessProvider.Build(Flow(noisy), Defaults)));

            var changed = ProcessProvider.Build(Flow(json.Replace("sales@contoso.com", "sales-team@contoso.com")), Defaults);
            CollectionAssert.AreEqual(new[] { "~ Action Send_an_email: changed" }, Diff(a, changed));
            Assert.IsTrue(a.Items.Any(i => i.Kind == "Trigger" && i.Key == "When_an_account_is_created"));
            Assert.AreEqual(3, a.Items.Count(i => i.Kind == "Action"));
        }

        [TestMethod]
        public void Workflow_StepChangeAndStateChange_AreReported()
        {
            var xaml = TestData.Fixture("workflow.xaml");
            var a = ProcessProvider.Build(Workflow(xaml), Defaults);
            var b = ProcessProvider.Build(Workflow(xaml.Replace(">10000<", ">25000<"), state: 0), Defaults);
            var diffs = Diff(a, b);
            CollectionAssert.Contains(diffs, "~ Property State: Activated → Draft");
            CollectionAssert.Contains(diffs, "~ Step ConditionStep1: Credit limit above 10000: changed");
            Assert.AreEqual(2, diffs.Count, string.Join("\n", diffs));
            Assert.AreEqual(2, a.Items.Count(i => i.Kind == "Trigger attribute"));
        }

        // ---------- Classic ribbon ----------

        private const string ExtraButton = "<Button Id=\"new.account.Button.Reject\" Command=\"new.account.Command.Reject\" Sequence=\"46\" LabelText=\"Reject\" />";

        private const string ExtraCommand =
            "<CommandDefinition Id=\"new.account.Command.Reject\"><EnableRules /><DisplayRules /><Actions>" +
            "<JavaScriptFunction FunctionName=\"Contoso.Account.reject\" Library=\"$webresource:new_/scripts/account.js\" /></Actions></CommandDefinition>";

        private static ComponentQuery RibbonQuery(string name = null) => new ComponentQuery { Type = ComponentType.RibbonCommand, Table = "account", Name = name };

        [TestMethod]
        public void Ribbon_StandardElementsExcludedByDefault()
        {
            var ribbon = RibbonCommandProvider.Build(TestData.Fixture("ribbon_account.xml"), RibbonQuery(), Defaults);
            var keys = ribbon.Items.Select(i => i.Kind + ":" + i.Key).ToList();
            CollectionAssert.AreEquivalent(new[] { "Button:new.account.Button.Approve", "Command:new.account.Command.Approve", "Enable rule:new.account.EnableRule.IsActive" }, keys);
            Assert.IsFalse(ribbon.Audit.Available);

            var all = RibbonCommandProvider.Build(TestData.Fixture("ribbon_account.xml"), RibbonQuery(), new NormalizationOptions { IncludeStandardRibbonElements = true });
            Assert.AreEqual(2, all.Items.Count(i => i.Kind == "Button"));
        }

        [TestMethod]
        public void Ribbon_AddedButton_IsReported_AndFocusFiltersToOneCommand()
        {
            var xml = TestData.Fixture("ribbon_account.xml");
            var drifted = xml.Replace("<!--EXTRA_BUTTON-->", ExtraButton).Replace("<!--EXTRA_COMMAND-->", ExtraCommand);
            var a = RibbonCommandProvider.Build(xml, RibbonQuery(), Defaults);
            var b = RibbonCommandProvider.Build(drifted, RibbonQuery(), Defaults);
            var diffs = Diff(a, b);
            CollectionAssert.Contains(diffs, "+ Button new.account.Button.Reject (Reject)");
            CollectionAssert.Contains(diffs, "+ Command new.account.Command.Reject");

            var focusA = RibbonCommandProvider.Build(xml, RibbonQuery("new.account.Command.Approve"), Defaults);
            var focusB = RibbonCommandProvider.Build(drifted, RibbonQuery("new.account.Command.Approve"), Defaults);
            Assert.AreEqual(Hash(focusA), Hash(focusB), "Unrelated commands do not affect a focused comparison");
            Assert.AreEqual(1, focusA.Items.Count(i => i.Kind == "Display rule"), "Referenced standard rule is included when focused");

            Assert.IsNull(RibbonCommandProvider.Build(xml, RibbonQuery("does.not.exist"), Defaults));
        }

        // ---------- Modern commands ----------

        [TestMethod]
        public void ModernCommand_SystemColumnsIgnored_FormulaChangeReported()
        {
            Entity Command(string formula, DateTime modified) => new Entity("appaction", Guid.NewGuid())
            {
                ["appactionid"] = Guid.NewGuid(),
                ["uniquename"] = "new_account_approve",
                ["name"] = "Approve",
                ["buttonlabeltext"] = "Approve",
                ["visibilityformula"] = formula,
                ["location"] = new OptionSetValue(0),
                ["modifiedon"] = modified,
                ["versionnumber"] = 12345L,
                ["solutionid"] = Guid.NewGuid(),
            };

            var a = ModernCommandProvider.Build(Command("Self.Selected.Item.Status = 0", TestData.Modified), Defaults);
            var b = ModernCommandProvider.Build(Command("Self.Selected.Item.Status = 0", DateTime.UtcNow), Defaults);
            var c = ModernCommandProvider.Build(Command("Self.Selected.Item.Status = 1", DateTime.UtcNow), Defaults);
            Assert.AreEqual(Hash(a), Hash(b));
            CollectionAssert.AreEqual(new[] { "~ Property visibilityformula: Self.Selected.Item.Status = 0 → Self.Selected.Item.Status = 1" }, Diff(a, c));
        }
    }
}
