using System;
using System.Collections.Generic;
using System.Linq;

namespace CrossEnvComponentComparer.Core.Diff
{
    public enum DiffRowKind
    {
        Same,
        Modified,
        Removed,
        Added,
    }

    /// <summary>One row of a side-by-side diff. Removed rows have only a left side; Added rows only a right side.</summary>
    public sealed class DiffRow
    {
        public DiffRow(DiffRowKind kind, int? leftLine, string leftText, int? rightLine, string rightText)
        {
            Kind = kind;
            LeftLine = leftLine;
            LeftText = leftText;
            RightLine = rightLine;
            RightText = rightText;
        }

        public DiffRowKind Kind { get; }

        public int? LeftLine { get; }

        public string LeftText { get; }

        public int? RightLine { get; }

        public string RightText { get; }
    }

    public sealed class DiffResult
    {
        public DiffResult(IReadOnlyList<DiffRow> rows)
        {
            Rows = rows;
            Added = rows.Count(r => r.Kind == DiffRowKind.Added);
            Removed = rows.Count(r => r.Kind == DiffRowKind.Removed);
            Modified = rows.Count(r => r.Kind == DiffRowKind.Modified);
        }

        public IReadOnlyList<DiffRow> Rows { get; }

        public int Added { get; }

        public int Removed { get; }

        public int Modified { get; }

        public int ChangedLines => Added + Removed + Modified;

        public bool HasChanges => ChangedLines > 0;
    }

    /// <summary>
    /// Line diff using Myers' O(ND) algorithm in linear space (middle-snake bisection),
    /// turned into side-by-side rows where adjacent removals and additions are paired as modifications.
    /// </summary>
    public static class LineDiff
    {
        private enum Op
        {
            Equal,
            Delete,
            Insert,
        }

        public static DiffResult Compare(string left, string right, Func<string, string> lineKey = null)
        {
            return Compare(SplitLines(left), SplitLines(right), lineKey);
        }

        public static DiffResult Compare(IList<string> left, IList<string> right, Func<string, string> lineKey = null)
        {
            var ids = new Dictionary<string, int>(StringComparer.Ordinal);
            int[] Encode(IList<string> lines) => lines.Select(l =>
            {
                var key = lineKey == null ? l : lineKey(l);
                if (!ids.TryGetValue(key, out var id))
                {
                    ids[key] = id = ids.Count;
                }

                return id;
            }).ToArray();

            var a = Encode(left);
            var b = Encode(right);
            var edits = new List<(Op op, int ai, int bi)>(a.Length + b.Length);
            DiffRange(a, 0, a.Length, b, 0, b.Length, edits);
            return new DiffResult(ToRows(edits, left, right));
        }

        public static IList<string> SplitLines(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return new List<string>();
            }

            return text.Replace("\r\n", "\n").Replace('\r', '\n').TrimEnd('\n').Split('\n');
        }

        private static void DiffRange(int[] a, int aStart, int aEnd, int[] b, int bStart, int bEnd, List<(Op, int, int)> output)
        {
            while (aStart < aEnd && bStart < bEnd && a[aStart] == b[bStart])
            {
                output.Add((Op.Equal, aStart++, bStart++));
            }

            var suffix = 0;
            while (aEnd > aStart && bEnd > bStart && a[aEnd - 1] == b[bEnd - 1])
            {
                aEnd--;
                bEnd--;
                suffix++;
            }

            if (aStart == aEnd)
            {
                for (var j = bStart; j < bEnd; j++)
                {
                    output.Add((Op.Insert, aStart, j));
                }
            }
            else if (bStart == bEnd)
            {
                for (var i = aStart; i < aEnd; i++)
                {
                    output.Add((Op.Delete, i, bStart));
                }
            }
            else
            {
                var split = MiddleSnake(a, aStart, aEnd, b, bStart, bEnd);
                var degenerate = split == null
                    || (split.Value.x == aStart && split.Value.y == bStart)
                    || (split.Value.x == aEnd && split.Value.y == bEnd);
                if (degenerate)
                {
                    for (var i = aStart; i < aEnd; i++)
                    {
                        output.Add((Op.Delete, i, bStart));
                    }

                    for (var j = bStart; j < bEnd; j++)
                    {
                        output.Add((Op.Insert, aEnd, j));
                    }
                }
                else
                {
                    DiffRange(a, aStart, split.Value.x, b, bStart, split.Value.y, output);
                    DiffRange(a, split.Value.x, aEnd, b, split.Value.y, bEnd, output);
                }
            }

            for (var k = 0; k < suffix; k++)
            {
                output.Add((Op.Equal, aEnd + k, bEnd + k));
            }
        }

        /// <summary>Finds the middle snake of the shortest edit script (Myers 1986, section 4b).</summary>
        private static (int x, int y)? MiddleSnake(int[] a, int aStart, int aEnd, int[] b, int bStart, int bEnd)
        {
            var n = aEnd - aStart;
            var m = bEnd - bStart;
            var maxD = (n + m + 1) / 2;
            var vOffset = maxD;
            var vLength = 2 * maxD + 2;
            var v1 = new int[vLength];
            var v2 = new int[vLength];
            for (var i = 0; i < vLength; i++)
            {
                v1[i] = -1;
                v2[i] = -1;
            }

            v1[vOffset + 1] = 0;
            v2[vOffset + 1] = 0;
            var delta = n - m;
            var front = delta % 2 != 0;
            int k1Start = 0, k1End = 0, k2Start = 0, k2End = 0;

            for (var d = 0; d < maxD; d++)
            {
                for (var k1 = -d + k1Start; k1 <= d - k1End; k1 += 2)
                {
                    var k1Offset = vOffset + k1;
                    int x1;
                    if (k1 == -d || (k1 != d && v1[k1Offset - 1] < v1[k1Offset + 1]))
                    {
                        x1 = v1[k1Offset + 1];
                    }
                    else
                    {
                        x1 = v1[k1Offset - 1] + 1;
                    }

                    var y1 = x1 - k1;
                    while (x1 < n && y1 < m && a[aStart + x1] == b[bStart + y1])
                    {
                        x1++;
                        y1++;
                    }

                    v1[k1Offset] = x1;
                    if (x1 > n)
                    {
                        k1End += 2;
                    }
                    else if (y1 > m)
                    {
                        k1Start += 2;
                    }
                    else if (front)
                    {
                        var k2Offset = vOffset + delta - k1;
                        if (k2Offset >= 0 && k2Offset < vLength && v2[k2Offset] != -1)
                        {
                            var x2 = n - v2[k2Offset];
                            if (x1 >= x2)
                            {
                                return (aStart + x1, bStart + y1);
                            }
                        }
                    }
                }

                for (var k2 = -d + k2Start; k2 <= d - k2End; k2 += 2)
                {
                    var k2Offset = vOffset + k2;
                    int x2;
                    if (k2 == -d || (k2 != d && v2[k2Offset - 1] < v2[k2Offset + 1]))
                    {
                        x2 = v2[k2Offset + 1];
                    }
                    else
                    {
                        x2 = v2[k2Offset - 1] + 1;
                    }

                    var y2 = x2 - k2;
                    while (x2 < n && y2 < m && a[aStart + n - x2 - 1] == b[bStart + m - y2 - 1])
                    {
                        x2++;
                        y2++;
                    }

                    v2[k2Offset] = x2;
                    if (x2 > n)
                    {
                        k2End += 2;
                    }
                    else if (y2 > m)
                    {
                        k2Start += 2;
                    }
                    else if (!front)
                    {
                        var k1Offset = vOffset + delta - k2;
                        if (k1Offset >= 0 && k1Offset < vLength && v1[k1Offset] != -1)
                        {
                            var x1 = v1[k1Offset];
                            var y1 = vOffset + x1 - k1Offset;
                            if (x1 >= n - x2)
                            {
                                return (aStart + x1, bStart + y1);
                            }
                        }
                    }
                }
            }

            return null;
        }

        private static List<DiffRow> ToRows(List<(Op op, int ai, int bi)> edits, IList<string> left, IList<string> right)
        {
            var rows = new List<DiffRow>(edits.Count);
            var deletes = new List<int>();
            var inserts = new List<int>();

            void Flush()
            {
                var paired = Math.Min(deletes.Count, inserts.Count);
                for (var i = 0; i < paired; i++)
                {
                    rows.Add(new DiffRow(DiffRowKind.Modified, deletes[i] + 1, left[deletes[i]], inserts[i] + 1, right[inserts[i]]));
                }

                for (var i = paired; i < deletes.Count; i++)
                {
                    rows.Add(new DiffRow(DiffRowKind.Removed, deletes[i] + 1, left[deletes[i]], null, null));
                }

                for (var i = paired; i < inserts.Count; i++)
                {
                    rows.Add(new DiffRow(DiffRowKind.Added, null, null, inserts[i] + 1, right[inserts[i]]));
                }

                deletes.Clear();
                inserts.Clear();
            }

            foreach (var (op, ai, bi) in edits)
            {
                switch (op)
                {
                    case Op.Equal:
                        Flush();
                        rows.Add(new DiffRow(DiffRowKind.Same, ai + 1, left[ai], bi + 1, right[bi]));
                        break;
                    case Op.Delete:
                        deletes.Add(ai);
                        break;
                    default:
                        inserts.Add(bi);
                        break;
                }
            }

            Flush();
            return rows;
        }
    }
}
