using System.Linq;
using System.Text;
using CrossEnvComponentComparer.Core.Compare;
using CrossEnvComponentComparer.Core.Data.Providers;
using CrossEnvComponentComparer.Core.Diff;
using CrossEnvComponentComparer.Core.Model;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace CrossEnvComponentComparer.Tests.Providers
{
    [TestClass]
    public class WebResourceProviderTests
    {
        private static readonly NormalizationOptions Defaults = new NormalizationOptions();

        private static string Hash(ComponentDefinition d) => VersionHasher.Hash(d.Canonical);

        [TestMethod]
        public void Functions_AreDetected()
        {
            var names = ScriptAnalyzer.Functions(TestData.Fixture("account.js")).Select(f => f.Key).ToList();
            CollectionAssert.AreEquivalent(new[] { "onLoad", "onPhoneChange", "legacyHelper", "arrowHelper" }, names);
        }

        [TestMethod]
        public void FunctionBodies_IgnoreBracesInStringsAndComments()
        {
            var body = ScriptAnalyzer.Functions(TestData.Fixture("account.js")).Single(f => f.Key == "onPhoneChange").Value;
            StringAssert.Contains(body, "Too short");
            Assert.IsTrue(body.TrimEnd().EndsWith("}"));
            Assert.IsFalse(body.Contains("legacyHelper"));
        }

        [TestMethod]
        public void LineEndingsBomAndWhitespace_AreIgnoredByDefault()
        {
            var js = TestData.Fixture("account.js").Replace("\r\n", "\n");
            var a = WebResourceProvider.Build(TestData.WebResource(js), Defaults);
            var b = WebResourceProvider.Build(TestData.WebResource(js.Replace("\n", "\r\n").Replace("    ", "\t"), encoding: new UTF8Encoding(true)), Defaults);
            Assert.AreEqual(Hash(a), Hash(b));

            var strict = new NormalizationOptions { IgnoreScriptWhitespace = false };
            Assert.AreNotEqual(
                Hash(WebResourceProvider.Build(TestData.WebResource(js), strict)),
                Hash(WebResourceProvider.Build(TestData.WebResource(js.Replace("    ", "\t")), strict)));
        }

        [TestMethod]
        public void ChangedFunction_IsReported_AndDiffShowsTheLine()
        {
            var js = TestData.Fixture("account.js");
            var changed = js.Replace("value.length < 7", "value.length < 10");
            var a = WebResourceProvider.Build(TestData.WebResource(js), Defaults);
            var b = WebResourceProvider.Build(TestData.WebResource(changed), Defaults);

            var diffs = SemanticDiff.Compare(a.Items, b.Items).Select(d => d.Describe()).ToList();
            CollectionAssert.AreEqual(new[] { "~ Function onPhoneChange: changed" }, diffs);

            var lines = LineDiff.Compare(a.DisplayText, b.DisplayText, a.LineKey);
            Assert.AreEqual(1, lines.Modified);
            StringAssert.Contains(lines.Rows.Single(r => r.Kind == DiffRowKind.Modified).RightText, "< 10");
        }

        [TestMethod]
        public void AddedFunction_IsReported()
        {
            var js = TestData.Fixture("account.js");
            var a = WebResourceProvider.Build(TestData.WebResource(js), Defaults);
            var b = WebResourceProvider.Build(TestData.WebResource(js + "\nfunction approve(ctx) {\n  return true;\n}\n"), Defaults);
            var diffs = SemanticDiff.Compare(a.Items, b.Items).Select(d => d.Describe()).ToList();
            CollectionAssert.Contains(diffs, "+ Function approve");
        }

        [TestMethod]
        public void Resx_IsComparedAsXmlWithStrings()
        {
            const string resx = "<root><data name=\"Greeting\"><value>Hello</value></data><data name=\"Bye\"><value>Bye</value></data></root>";
            var a = WebResourceProvider.Build(TestData.WebResource(resx, "new_/strings.resx", 12), Defaults);
            var b = WebResourceProvider.Build(TestData.WebResource(resx.Replace("Hello", "Hi"), "new_/strings.resx", 12), Defaults);
            CollectionAssert.AreEqual(new[] { "~ Resource string Greeting: Hello → Hi" }, SemanticDiff.Compare(a.Items, b.Items).Select(d => d.Describe()).ToList());
        }
    }
}
