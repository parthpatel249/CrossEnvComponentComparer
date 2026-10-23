using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;

namespace CrossEnvComponentComparer.Core.Export
{
    /// <summary>
    /// Minimal, dependency-free .xlsx writer (Office Open XML SpreadsheetML): several sheets, a bold header row,
    /// frozen header, auto-filter and column widths. Strings are written inline; numbers as numbers.
    /// </summary>
    public sealed class XlsxWriter
    {
        private const int MaxCellText = 32000;
        private readonly List<Sheet> sheets = new List<Sheet>();

        public Sheet AddSheet(string name, IEnumerable<string> headers, params double[] widths)
        {
            var sheet = new Sheet(SafeSheetName(name, sheets.Select(s => s.Name)), headers.ToList(), widths);
            sheets.Add(sheet);
            return sheet;
        }

        public void Save(string path)
        {
            using (var file = File.Create(path))
            {
                Save(file);
            }
        }

        public void Save(Stream stream)
        {
            using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, true))
            {
                Write(zip, "[Content_Types].xml", ContentTypes());
                Write(zip, "_rels/.rels",
                    "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
                    "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">" +
                    "<Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument\" Target=\"xl/workbook.xml\"/>" +
                    "</Relationships>");
                Write(zip, "xl/workbook.xml", Workbook());
                Write(zip, "xl/_rels/workbook.xml.rels", WorkbookRels());
                Write(zip, "xl/styles.xml", Styles());
                for (var i = 0; i < sheets.Count; i++)
                {
                    Write(zip, $"xl/worksheets/sheet{i + 1}.xml", sheets[i].ToXml());
                }
            }
        }

        private string ContentTypes()
        {
            var sb = new StringBuilder();
            sb.Append("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>");
            sb.Append("<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\">");
            sb.Append("<Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/>");
            sb.Append("<Default Extension=\"xml\" ContentType=\"application/xml\"/>");
            sb.Append("<Override PartName=\"/xl/workbook.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml\"/>");
            sb.Append("<Override PartName=\"/xl/styles.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml\"/>");
            for (var i = 0; i < sheets.Count; i++)
            {
                sb.Append($"<Override PartName=\"/xl/worksheets/sheet{i + 1}.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml\"/>");
            }

            sb.Append("</Types>");
            return sb.ToString();
        }

        private string Workbook()
        {
            var sb = new StringBuilder();
            sb.Append("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>");
            sb.Append("<workbook xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\"><sheets>");
            for (var i = 0; i < sheets.Count; i++)
            {
                sb.Append($"<sheet name=\"{Escape(sheets[i].Name)}\" sheetId=\"{i + 1}\" r:id=\"rId{i + 1}\"/>");
            }

            sb.Append("</sheets></workbook>");
            return sb.ToString();
        }

        private string WorkbookRels()
        {
            var sb = new StringBuilder();
            sb.Append("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>");
            sb.Append("<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">");
            for (var i = 0; i < sheets.Count; i++)
            {
                sb.Append($"<Relationship Id=\"rId{i + 1}\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet\" Target=\"worksheets/sheet{i + 1}.xml\"/>");
            }

            sb.Append($"<Relationship Id=\"rId{sheets.Count + 1}\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles\" Target=\"styles.xml\"/>");
            sb.Append("</Relationships>");
            return sb.ToString();
        }

        /// <summary>Style 0 = normal, 1 = bold header with fill, 2 = wrapped text, 3 = bold.</summary>
        private static string Styles()
        {
            return "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
                   "<styleSheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\">" +
                   "<fonts count=\"2\"><font><sz val=\"11\"/><name val=\"Calibri\"/></font><font><b/><sz val=\"11\"/><name val=\"Calibri\"/></font></fonts>" +
                   "<fills count=\"3\"><fill><patternFill patternType=\"none\"/></fill><fill><patternFill patternType=\"gray125\"/></fill>" +
                   "<fill><patternFill patternType=\"solid\"><fgColor rgb=\"FFDCE6F2\"/><bgColor indexed=\"64\"/></patternFill></fill></fills>" +
                   "<borders count=\"1\"><border><left/><right/><top/><bottom/><diagonal/></border></borders>" +
                   "<cellStyleXfs count=\"1\"><xf numFmtId=\"0\" fontId=\"0\" fillId=\"0\" borderId=\"0\"/></cellStyleXfs>" +
                   "<cellXfs count=\"4\">" +
                   "<xf numFmtId=\"0\" fontId=\"0\" fillId=\"0\" borderId=\"0\" xfId=\"0\"/>" +
                   "<xf numFmtId=\"0\" fontId=\"1\" fillId=\"2\" borderId=\"0\" xfId=\"0\" applyFont=\"1\" applyFill=\"1\"/>" +
                   "<xf numFmtId=\"0\" fontId=\"0\" fillId=\"0\" borderId=\"0\" xfId=\"0\" applyAlignment=\"1\"><alignment vertical=\"top\" wrapText=\"1\"/></xf>" +
                   "<xf numFmtId=\"0\" fontId=\"1\" fillId=\"0\" borderId=\"0\" xfId=\"0\" applyFont=\"1\"/>" +
                   "</cellXfs>" +
                   "<cellStyles count=\"1\"><cellStyle name=\"Normal\" xfId=\"0\" builtinId=\"0\"/></cellStyles>" +
                   "</styleSheet>";
        }

        private static void Write(ZipArchive zip, string name, string content)
        {
            var entry = zip.CreateEntry(name, CompressionLevel.Optimal);
            using (var writer = new StreamWriter(entry.Open(), new UTF8Encoding(false)))
            {
                writer.Write(content);
            }
        }

        internal static string Escape(string value)
        {
            if (string.IsNullOrEmpty(value))
            {
                return string.Empty;
            }

            var sb = new StringBuilder(value.Length);
            foreach (var c in value)
            {
                switch (c)
                {
                    case '&':
                        sb.Append("&amp;");
                        break;
                    case '<':
                        sb.Append("&lt;");
                        break;
                    case '>':
                        sb.Append("&gt;");
                        break;
                    case '"':
                        sb.Append("&quot;");
                        break;
                    default:
                        // XML 1.0 forbids most control characters.
                        if (c >= 0x20 || c == '\t' || c == '\n' || c == '\r')
                        {
                            sb.Append(c);
                        }

                        break;
                }
            }

            return sb.ToString();
        }

        private static string SafeSheetName(string name, IEnumerable<string> existing)
        {
            var clean = new string((name ?? "Sheet").Where(c => "[]:*?/\\".IndexOf(c) < 0).ToArray()).Trim();
            clean = clean.Length == 0 ? "Sheet" : clean.Length > 31 ? clean.Substring(0, 31) : clean;
            var taken = new HashSet<string>(existing, StringComparer.OrdinalIgnoreCase);
            var candidate = clean;
            for (var i = 2; taken.Contains(candidate); i++)
            {
                var suffix = " " + i;
                candidate = (clean.Length + suffix.Length > 31 ? clean.Substring(0, 31 - suffix.Length) : clean) + suffix;
            }

            return candidate;
        }

        internal static string ColumnName(int index)
        {
            var name = string.Empty;
            index++;
            while (index > 0)
            {
                var rem = (index - 1) % 26;
                name = (char)('A' + rem) + name;
                index = (index - 1) / 26;
            }

            return name;
        }

        public sealed class Sheet
        {
            private readonly List<string> headers;
            private readonly double[] widths;
            private readonly List<object[]> rows = new List<object[]>();

            internal Sheet(string name, List<string> headers, double[] widths)
            {
                Name = name;
                this.headers = headers;
                this.widths = widths;
            }

            public string Name { get; }

            /// <summary>When true the sheet is a two-column key/value list without a filter.</summary>
            public bool KeyValue { get; set; }

            public int RowCount => rows.Count;

            public Sheet AddRow(params object[] values)
            {
                rows.Add(values);
                return this;
            }

            internal string ToXml()
            {
                var columnCount = Math.Max(headers.Count, rows.Count == 0 ? 0 : rows.Max(r => r.Length));
                var sb = new StringBuilder();
                sb.Append("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>");
                sb.Append("<worksheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\">");
                if (!KeyValue && headers.Count > 0)
                {
                    sb.Append("<sheetViews><sheetView workbookViewId=\"0\"><pane ySplit=\"1\" topLeftCell=\"A2\" activePane=\"bottomLeft\" state=\"frozen\"/></sheetView></sheetViews>");
                }

                if (widths.Length > 0)
                {
                    sb.Append("<cols>");
                    for (var i = 0; i < widths.Length; i++)
                    {
                        sb.Append($"<col min=\"{i + 1}\" max=\"{i + 1}\" width=\"{widths[i].ToString(CultureInfo.InvariantCulture)}\" customWidth=\"1\"/>");
                    }

                    sb.Append("</cols>");
                }

                sb.Append("<sheetData>");
                var rowIndex = 1;
                if (headers.Count > 0)
                {
                    AppendRow(sb, rowIndex++, headers.Cast<object>().ToArray(), KeyValue ? 3 : 1);
                }

                foreach (var row in rows)
                {
                    AppendRow(sb, rowIndex++, row, 2, KeyValue ? 3 : (int?)null);
                }

                sb.Append("</sheetData>");
                if (!KeyValue && headers.Count > 0 && columnCount > 0)
                {
                    sb.Append($"<autoFilter ref=\"A1:{ColumnName(columnCount - 1)}{Math.Max(1, rowIndex - 1)}\"/>");
                }

                sb.Append("</worksheet>");
                return sb.ToString();
            }

            private static void AppendRow(StringBuilder sb, int rowIndex, object[] values, int style, int? firstColumnStyle = null)
            {
                sb.Append($"<row r=\"{rowIndex}\">");
                for (var c = 0; c < values.Length; c++)
                {
                    var reference = ColumnName(c) + rowIndex;
                    var cellStyle = c == 0 && firstColumnStyle.HasValue ? firstColumnStyle.Value : style;
                    var value = values[c];
                    switch (value)
                    {
                        case null:
                            continue;
                        case int _:
                        case long _:
                        case double _:
                        case decimal _:
                            var number = Convert.ToDouble(value, CultureInfo.InvariantCulture).ToString("R", CultureInfo.InvariantCulture);
                            sb.Append($"<c r=\"{reference}\" s=\"{cellStyle}\"><v>{number}</v></c>");
                            break;
                        default:
                            var text = Convert.ToString(value, CultureInfo.CurrentCulture) ?? string.Empty;
                            if (text.Length > MaxCellText)
                            {
                                text = text.Substring(0, MaxCellText) + " … (truncated)";
                            }

                            sb.Append($"<c r=\"{reference}\" s=\"{cellStyle}\" t=\"inlineStr\"><is><t xml:space=\"preserve\">{Escape(text)}</t></is></c>");
                            break;
                    }
                }

                sb.Append("</row>");
            }
        }
    }
}
