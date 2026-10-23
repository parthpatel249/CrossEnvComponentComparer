using System.Linq;
using CrossEnvComponentComparer.Core.Compare;
using CrossEnvComponentComparer.Core.Data.Providers;
using CrossEnvComponentComparer.Core.Model;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace CrossEnvComponentComparer.Tests.Providers
{
    [TestClass]
    public class FormAndViewProviderTests
    {
        private const string ExtraRow =
            "<row><cell id=\"{e1f2a3b4-0000-4000-8000-000000000099}\" showlabel=\"true\"><labels><label description=\"Tier\" languagecode=\"1033\" /></labels>" +
            "<control id=\"new_tier\" classid=\"{3EF39988-22BB-4f0b-BBBE-64B5A3748AEE}\" datafieldname=\"new_tier\" disabled=\"false\" /></cell></row>";

        private static readonly NormalizationOptions Defaults = new NormalizationOptions();

        private static string Hash(ComponentDefinition d) => VersionHasher.Hash(d.Canonical);

        [TestMethod]
        public void Form_RecreatedLayoutIdsTimestampsAndUser_SameVersion()
        {
            var xml = TestData.Fixture("form_account_main.xml");
            var a = FormProvider.Build(TestData.Form(xml), Defaults);
            var b = FormProvider.Build(TestData.Form(TestData.RegenerateLayoutIds(xml), modifiedBy: "Someone Else"), Defaults);
            Assert.AreEqual(Hash(a), Hash(b));
        }

        [TestMethod]
        public void Form_LayoutIdsCountWhenMaskingIsOff()
        {
            var xml = TestData.Fixture("form_account_main.xml");
            var options = new NormalizationOptions { MaskLayoutIds = false };
            var a = FormProvider.Build(TestData.Form(xml), options);
            var b = FormProvider.Build(TestData.Form(TestData.RegenerateLayoutIds(xml)), options);
            Assert.AreNotEqual(Hash(a), Hash(b));
        }

        [TestMethod]
        public void Form_ItemsDescribeStructure()
        {
            var form = FormProvider.Build(TestData.Form(TestData.Fixture("form_account_main.xml")), Defaults);
            var kinds = form.Items.GroupBy(i => i.Kind).ToDictionary(g => g.Key, g => g.Count());
            Assert.AreEqual(1, kinds["Tab"]);
            Assert.AreEqual(2, kinds["Section"]);
            Assert.AreEqual(2, kinds["Field"]);
            Assert.AreEqual(1, kinds["Header field"]);
            Assert.AreEqual(1, kinds["Subgrid"]);
            Assert.AreEqual(1, kinds["Library"]);
            Assert.AreEqual(2, kinds["Event handler"]);
            Assert.AreEqual("Phone", form.Items.Single(i => i.Kind == "Field" && i.Key == "telephone1").Label);
            StringAssert.StartsWith(SemanticDiff.Summarize(form.Items), "1 tab · 2 sections · 2 fields");
        }

        [TestMethod]
        public void Form_AddedFieldAndRemovedHandler_AreReported()
        {
            var xml = TestData.Fixture("form_account_main.xml");
            var drifted = xml.Replace("<!--EXTRA_ROW-->", ExtraRow);
            drifted = System.Text.RegularExpressions.Regex.Replace(drifted, "<event name=\"onchange\".*?</event>", string.Empty,
                System.Text.RegularExpressions.RegexOptions.Singleline);

            var baseline = FormProvider.Build(TestData.Form(xml), Defaults);
            var variant = FormProvider.Build(TestData.Form(drifted), Defaults);
            Assert.AreNotEqual(Hash(baseline), Hash(variant));

            var diffs = SemanticDiff.Compare(baseline.Items, variant.Items).Select(d => d.Describe()).ToList();
            CollectionAssert.Contains(diffs, "+ Field new_tier (Tier)");
            Assert.IsTrue(diffs.Any(d => d.StartsWith("− Event handler onchange:telephone1")), string.Join("\n", diffs));
            Assert.AreEqual(2, diffs.Count, string.Join("\n", diffs));
        }

        [TestMethod]
        public void Form_FieldMovedOrHidden_IsAChange()
        {
            var xml = TestData.Fixture("form_account_main.xml");
            var hidden = xml.Replace("<cell id=\"{e1f2a3b4-0000-4000-8000-000000000005}\" showlabel=\"true\">",
                "<cell id=\"{e1f2a3b4-0000-4000-8000-000000000005}\" showlabel=\"true\" visible=\"false\">");
            var diffs = SemanticDiff.Compare(
                FormProvider.Build(TestData.Form(xml), Defaults).Items,
                FormProvider.Build(TestData.Form(hidden), Defaults).Items);
            Assert.AreEqual(1, diffs.Count);
            Assert.AreEqual(ChangeKind.Changed, diffs[0].Change);
            StringAssert.Contains(diffs[0].After, "visible=false");
        }

        private const string Fetch =
            "<fetch version=\"1.0\" mapping=\"logical\"><entity name=\"account\"><attribute name=\"name\" /><attribute name=\"accountid\" />" +
            "<order attribute=\"name\" descending=\"false\" /><filter type=\"and\"><condition attribute=\"statecode\" operator=\"eq\" value=\"0\" />" +
            "<condition attribute=\"ownerid\" operator=\"eq\" value=\"{8A1B2C3D-0000-0000-0000-000000000001}\" uiname=\"Ann Admin\" uitype=\"systemuser\" /></filter>" +
            "</entity></fetch>";

        private const string Layout =
            "<grid name=\"resultset\" object=\"10023\" jump=\"name\" select=\"1\" icon=\"1\" preview=\"1\"><row name=\"result\" id=\"accountid\">" +
            "<cell name=\"name\" width=\"300\" /><cell name=\"telephone1\" width=\"100\" /></row></grid>";

        [TestMethod]
        public void View_ObjectTypeCodeUinameAndAttributeOrder_AreNoise()
        {
            var a = ViewProvider.Build(TestData.View(Fetch, Layout), Defaults);
            var noisyFetch = Fetch.Replace("<attribute name=\"name\" /><attribute name=\"accountid\" />", "<attribute name=\"accountid\" /><attribute name=\"name\" />")
                .Replace("uiname=\"Ann Admin\"", "uiname=\"Ann A. (renamed)\"");
            var b = ViewProvider.Build(TestData.View(noisyFetch, Layout.Replace("10023", "10187")), Defaults);
            Assert.AreEqual(Hash(a), Hash(b));
        }

        [TestMethod]
        public void View_ColumnAddedAndFilterChanged_AreReported()
        {
            var a = ViewProvider.Build(TestData.View(Fetch, Layout), Defaults);
            var b = ViewProvider.Build(TestData.View(
                Fetch.Replace("value=\"0\"", "value=\"1\""),
                Layout.Replace("</row>", "<cell name=\"new_tier\" width=\"120\" /></row>")), Defaults);
            var diffs = SemanticDiff.Compare(a.Items, b.Items).Select(d => d.Describe()).ToList();
            CollectionAssert.Contains(diffs, "+ Column new_tier");
            CollectionAssert.Contains(diffs, "~ Filter account.statecode eq: 0 → 1");
            Assert.IsTrue(diffs.Any(d => d.StartsWith("~ Property Column order")));
        }

        [TestMethod]
        public void View_RecordReferenceInFilter_IgnoredOnlyWhenMaskingAllGuids()
        {
            var other = Fetch.Replace("8A1B2C3D-0000-0000-0000-000000000001", "9F9F9F9F-0000-0000-0000-000000000002");
            Assert.AreNotEqual(Hash(ViewProvider.Build(TestData.View(Fetch, Layout), Defaults)), Hash(ViewProvider.Build(TestData.View(other, Layout), Defaults)));
            var maskAll = new NormalizationOptions { MaskAllGuids = true };
            Assert.AreEqual(Hash(ViewProvider.Build(TestData.View(Fetch, Layout), maskAll)), Hash(ViewProvider.Build(TestData.View(other, Layout), maskAll)));
        }
    }
}
