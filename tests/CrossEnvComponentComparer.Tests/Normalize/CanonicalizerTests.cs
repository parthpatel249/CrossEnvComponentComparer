using System.Linq;
using CrossEnvComponentComparer.Core.Normalize;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace CrossEnvComponentComparer.Tests.Normalize
{
    [TestClass]
    public class CanonicalizerTests
    {
        [TestMethod]
        public void Xml_AttributeOrderWhitespaceAndComments_AreIgnored()
        {
            var a = "<root b=\"2\" a=\"1\"><child  x=\"y\"/><!-- note --></root>";
            var b = "<root a=\"1\"   b=\"2\">\r\n  <child x=\"y\"></child>\r\n</root>";
            Assert.AreEqual(XmlCanonicalizer.Canonicalize(a), XmlCanonicalizer.Canonicalize(b));
        }

        [TestMethod]
        public void Xml_OutputIsOneElementPerLine_WithSortedAttributes()
        {
            var text = XmlCanonicalizer.Canonicalize("<a z=\"1\" b=\"2\"><b>text</b><c/></a>");
            Assert.AreEqual("<a b=\"2\" z=\"1\">\n  <b>text</b>\n  <c />\n</a>", text);
        }

        [TestMethod]
        public void Xml_GuidCaseAndBraces_AreNormalized()
        {
            var a = XmlCanonicalizer.Canonicalize("<v id=\"{ABCDEF01-2345-6789-ABCD-EF0123456789}\" />");
            var b = XmlCanonicalizer.Canonicalize("<v id=\"abcdef01-2345-6789-abcd-ef0123456789\" />");
            Assert.AreEqual(a, b);
        }

        [TestMethod]
        public void Xml_MaskedAttributes_IgnoreDifferentGuids()
        {
            var rules = new XmlRules { MaskGuidAttribute = (e, a) => a.Name.LocalName == "id" };
            var a = XmlCanonicalizer.Canonicalize("<cell id=\"{11111111-1111-1111-1111-111111111111}\" ref=\"{22222222-2222-2222-2222-222222222222}\" />", rules);
            var b = XmlCanonicalizer.Canonicalize("<cell id=\"{33333333-3333-3333-3333-333333333333}\" ref=\"{22222222-2222-2222-2222-222222222222}\" />", rules);
            var c = XmlCanonicalizer.Canonicalize("<cell id=\"{33333333-3333-3333-3333-333333333333}\" ref=\"{44444444-4444-4444-4444-444444444444}\" />", rules);
            Assert.AreEqual(a, b, "Generated ids are masked");
            Assert.AreNotEqual(b, c, "Record references still count unless 'mask all GUIDs' is on");
            var maskAll = new XmlRules { MaskAllGuids = true };
            Assert.AreEqual(
                XmlCanonicalizer.Canonicalize("<cell id=\"{33333333-3333-3333-3333-333333333333}\" ref=\"{22222222-2222-2222-2222-222222222222}\" />", maskAll),
                XmlCanonicalizer.Canonicalize("<cell id=\"{33333333-3333-3333-3333-333333333333}\" ref=\"{44444444-4444-4444-4444-444444444444}\" />", maskAll),
                "With 'mask all GUIDs' record references are ignored too");
        }

        [TestMethod]
        public void Xml_UnorderedChildren_AreSorted_OthersKeepOrder()
        {
            var rules = new XmlRules { UnorderedChild = e => e.Name.LocalName == "attribute" };
            var a = XmlCanonicalizer.Canonicalize("<entity><attribute name=\"b\"/><order attribute=\"x\"/><attribute name=\"a\"/><order attribute=\"y\"/></entity>", rules);
            var b = XmlCanonicalizer.Canonicalize("<entity><attribute name=\"a\"/><attribute name=\"b\"/><order attribute=\"x\"/><order attribute=\"y\"/></entity>", rules);
            var c = XmlCanonicalizer.Canonicalize("<entity><attribute name=\"a\"/><attribute name=\"b\"/><order attribute=\"y\"/><order attribute=\"x\"/></entity>", rules);
            Assert.AreEqual(a, b);
            Assert.AreNotEqual(b, c, "Sort order matters");
        }

        [TestMethod]
        public void Xml_SpecialCharacters_AreEscaped()
        {
            var text = XmlCanonicalizer.Canonicalize("<a v=\"x &amp; &quot;y&quot;\">1 &lt; 2</a>");
            Assert.AreEqual("<a v=\"x &amp; &quot;y&quot;\">1 &lt; 2</a>", text);
        }

        [TestMethod]
        public void Json_KeyOrderAndFormatting_AreIgnored()
        {
            var a = JsonCanonicalizer.Canonicalize("{\"b\":1,\"a\":{\"y\":2,\"x\":[3,1]}}");
            var b = JsonCanonicalizer.Canonicalize("{ \"a\": { \"x\": [3, 1], \"y\": 2 }, \"b\": 1 }");
            Assert.AreEqual(a, b);
            Assert.AreNotEqual(a, JsonCanonicalizer.Canonicalize("{\"b\":1,\"a\":{\"y\":2,\"x\":[1,3]}}"), "Array order matters");
        }

        [TestMethod]
        public void Json_DatesAndDecimals_AreKeptVerbatim()
        {
            var text = JsonCanonicalizer.Canonicalize("{\"d\":\"2026-01-15T10:00:00Z\",\"n\":1.50}");
            StringAssert.Contains(text, "2026-01-15T10:00:00Z");
            StringAssert.Contains(text, "1.50");
        }

        [TestMethod]
        public void Json_DroppedAndMaskedProperties()
        {
            var rules = new JsonRules();
            rules.DropProperties.Add("noise");
            rules.MaskProperties.Add("id");
            var a = JsonCanonicalizer.Canonicalize("{\"noise\":1,\"id\":\"a\",\"keep\":true}", rules);
            var b = JsonCanonicalizer.Canonicalize("{\"noise\":2,\"id\":\"b\",\"keep\":true}", rules);
            Assert.AreEqual(a, b);
            Assert.IsFalse(a.Contains("noise"));
        }

        [TestMethod]
        public void Text_WhitespaceKeys_AndBom()
        {
            Assert.AreEqual("a = b;", TextNormalizer.WhitespaceKey("   a   =  b;\t "));
            Assert.AreEqual(
                TextNormalizer.CollapseWhitespace("﻿var x = 1;\r\n\r\n  var y=2;"),
                TextNormalizer.CollapseWhitespace("var x = 1;\nvar y=2;   \n\n"));
            Assert.AreEqual("a\nb", TextNormalizer.Tidy("a   \r\nb\r\n\r\n"));
        }

        [TestMethod]
        public void CanonicalBuilder_FormatsPropertiesAndSections()
        {
            var text = new CanonicalBuilder().Property("name", "X").Property("flag", true).Section("body", "line1\nline2").ToString();
            var lines = text.Split('\n');
            CollectionAssert.AreEqual(new[] { "[properties]", "name = X", "flag = true", "", "[body]", "line1", "line2", "" }, lines.ToArray());
        }
    }
}
