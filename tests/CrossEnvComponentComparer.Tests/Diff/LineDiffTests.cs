using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using CrossEnvComponentComparer.Core.Diff;
using CrossEnvComponentComparer.Core.Normalize;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace CrossEnvComponentComparer.Tests.Diff
{
    [TestClass]
    public class LineDiffTests
    {
        [TestMethod]
        public void IdenticalTexts_HaveNoChanges()
        {
            var result = LineDiff.Compare("a\nb\nc", "a\nb\nc");
            Assert.IsFalse(result.HasChanges);
            Assert.AreEqual(3, result.Rows.Count);
        }

        [TestMethod]
        public void EmptyInputs()
        {
            Assert.AreEqual(0, LineDiff.Compare("", "").Rows.Count);
            Assert.AreEqual(2, LineDiff.Compare("", "a\nb").Added);
            Assert.AreEqual(2, LineDiff.Compare("a\nb", null).Removed);
        }

        [TestMethod]
        public void Insertion_Deletion_Modification()
        {
            var result = LineDiff.Compare("a\nb\nc\nd", "a\nX\nc\nd\ne");
            var kinds = result.Rows.Select(r => r.Kind).ToList();
            CollectionAssert.AreEqual(
                new[] { DiffRowKind.Same, DiffRowKind.Modified, DiffRowKind.Same, DiffRowKind.Same, DiffRowKind.Added },
                kinds);
            Assert.AreEqual("b", result.Rows[1].LeftText);
            Assert.AreEqual("X", result.Rows[1].RightText);
            Assert.AreEqual(5, result.Rows[4].RightLine);
        }

        [TestMethod]
        public void LineKey_IgnoresWhitespaceDifferences()
        {
            var result = LineDiff.Compare("var x = 1;\nvar y = 2;", "var  x =  1;\n  var y = 2;", TextNormalizer.WhitespaceKey);
            Assert.IsFalse(result.HasChanges);
            Assert.AreEqual("var  x =  1;", result.Rows[0].RightText, "Original text is shown");
        }

        [TestMethod]
        public void RandomEdits_RowsReconstructBothSides_AndScriptIsMinimalForSimpleCases()
        {
            var random = new Random(12345);
            for (var round = 0; round < 300; round++)
            {
                var left = Enumerable.Range(0, random.Next(0, 40)).Select(_ => "L" + random.Next(0, 8)).ToList();
                var right = left.ToList();
                var edits = random.Next(0, 6);
                for (var e = 0; e < edits; e++)
                {
                    var op = random.Next(3);
                    if (op == 0 || right.Count == 0)
                    {
                        right.Insert(random.Next(0, right.Count + 1), "N" + random.Next(0, 8));
                    }
                    else if (op == 1)
                    {
                        right.RemoveAt(random.Next(0, right.Count));
                    }
                    else
                    {
                        right[random.Next(0, right.Count)] = "M" + random.Next(0, 8);
                    }
                }

                var result = LineDiff.Compare(left, right);
                CollectionAssert.AreEqual(left, result.Rows.Where(r => r.LeftLine.HasValue).Select(r => r.LeftText).ToList(), $"left, round {round}");
                CollectionAssert.AreEqual(right, result.Rows.Where(r => r.RightLine.HasValue).Select(r => r.RightText).ToList(), $"right, round {round}");
                Assert.IsTrue(result.Rows.Where(r => r.Kind == DiffRowKind.Same).All(r => r.LeftText == r.RightText));
                var lcsLength = Lcs(left, right);
                Assert.AreEqual(lcsLength, result.Rows.Count(r => r.Kind == DiffRowKind.Same), $"Myers finds a longest common subsequence, round {round}");
            }
        }

        [TestMethod]
        public void LargeInput_IsFast()
        {
            var left = Enumerable.Range(0, 20000).Select(i => "line " + i).ToList();
            var right = left.ToList();
            for (var i = 0; i < right.Count; i += 97)
            {
                right[i] = "changed " + i;
            }

            right.InsertRange(5000, Enumerable.Range(0, 300).Select(i => "inserted " + i));
            var watch = Stopwatch.StartNew();
            var result = LineDiff.Compare(left, right);
            watch.Stop();
            Assert.IsTrue(watch.ElapsedMilliseconds < 5000, $"took {watch.ElapsedMilliseconds} ms");
            Assert.AreEqual(300, result.Added);
        }

        private static int Lcs(IList<string> a, IList<string> b)
        {
            var dp = new int[a.Count + 1, b.Count + 1];
            for (var i = 1; i <= a.Count; i++)
            {
                for (var j = 1; j <= b.Count; j++)
                {
                    dp[i, j] = a[i - 1] == b[j - 1] ? dp[i - 1, j - 1] + 1 : Math.Max(dp[i - 1, j], dp[i, j - 1]);
                }
            }

            return dp[a.Count, b.Count];
        }
    }
}
