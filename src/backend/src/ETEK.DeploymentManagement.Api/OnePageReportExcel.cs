using System.Globalization;
using System.IO.Compression;
using System.Security;
using System.Text;
using ETEK.DeploymentManagement.Application.Sys;

namespace ETEK.DeploymentManagement.Api;

/// <summary>Minimal .xlsx writer for the One Page Report (one sheet, no third-party library). Text is written as inline strings, so it is never a formula.</summary>
public static class OnePageReportExcel
{
    private const int Title = 1, Section = 2, Head = 3, Cell = 4, KpiValue = 5;

    public static byte[] Write(OnePageReport r)
    {
        var rows = new StringBuilder();
        var n = 0;
        void Row(IEnumerable<object> cells, int style)
        {
            rows.Append("<row r=\"").Append(++n).Append("\">");
            var c = 0;
            foreach (var v in cells)
            {
                var at = $"{(char)('A' + c++)}{n}";
                if (v is double d) rows.Append($"<c r=\"{at}\" s=\"{style}\"><v>{d.ToString(CultureInfo.InvariantCulture)}</v></c>");
                else rows.Append($"<c r=\"{at}\" s=\"{style}\" t=\"inlineStr\"><is><t xml:space=\"preserve\">{Escape((string)v)}</t></is></c>");
            }
            rows.Append("</row>");
        }

        Row([r.Title], Title);
        Row([$"Tuần: {r.Week}    Ngày: {r.Today}"], 0);
        foreach (var s in r.Sections)
        {
            n++;
            Row([s.Title, "", "", "", "", "", ""], Section);
            foreach (var chunk in s.Kpis.Chunk(5))
            {
                Row(chunk.Select(k => (object)k.Label), Head);
                Row(chunk.Select(k => (object)k.Value), KpiValue);
            }
            foreach (var chart in s.Charts)
            {
                n++;
                Row([chart.Title], 0);
                Row(new object[] { "" }.Concat(chart.Series), Head);
                foreach (var row in chart.Rows) Row(new object[] { row.Label }.Concat(row.Values.Select(v => (object)v)), Cell);
            }
            foreach (var t in s.Tables)
            {
                n++;
                Row([t.Title], 0);
                Row(t.Columns, Head);
                foreach (var row in t.Rows) Row(row, Cell);
            }
        }

        using var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, true))
        {
            void Add(string path, string xml)
            {
                using var w = new StreamWriter(zip.CreateEntry(path).Open(), new UTF8Encoding(false));
                w.Write("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" + xml);
            }
            const string pkg = "http://schemas.openxmlformats.org/package/2006/";
            const string rel = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
            const string main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
            const string ct = "application/vnd.openxmlformats-officedocument.spreadsheetml.";
            Add("[Content_Types].xml", $"<Types xmlns=\"{pkg}content-types\"><Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/><Default Extension=\"xml\" ContentType=\"application/xml\"/><Override PartName=\"/xl/workbook.xml\" ContentType=\"{ct}sheet.main+xml\"/><Override PartName=\"/xl/worksheets/sheet1.xml\" ContentType=\"{ct}worksheet+xml\"/><Override PartName=\"/xl/styles.xml\" ContentType=\"{ct}styles+xml\"/></Types>");
            Add("_rels/.rels", $"<Relationships xmlns=\"{pkg}relationships\"><Relationship Id=\"rId1\" Type=\"{rel}/officeDocument\" Target=\"xl/workbook.xml\"/></Relationships>");
            Add("xl/workbook.xml", $"<workbook xmlns=\"{main}\" xmlns:r=\"{rel}\"><sheets><sheet name=\"ONE PAGE RP\" sheetId=\"1\" r:id=\"rId1\"/></sheets></workbook>");
            Add("xl/_rels/workbook.xml.rels", $"<Relationships xmlns=\"{pkg}relationships\"><Relationship Id=\"rId1\" Type=\"{rel}/worksheet\" Target=\"worksheets/sheet1.xml\"/><Relationship Id=\"rId2\" Type=\"{rel}/styles\" Target=\"styles.xml\"/></Relationships>");
            static string Font(int size, string color, bool bold) => $"<font>{(bold ? "<b/>" : "")}<sz val=\"{size}\"/><color rgb=\"FF{color}\"/><name val=\"Calibri\"/></font>";
            static string Fill(string rgb) => $"<fill><patternFill patternType=\"solid\"><fgColor rgb=\"FF{rgb}\"/></patternFill></fill>";
            static string Xf(int font, int fill, int border) => $"<xf numFmtId=\"0\" fontId=\"{font}\" fillId=\"{fill}\" borderId=\"{border}\" xfId=\"0\" applyFont=\"1\" applyFill=\"1\" applyBorder=\"1\" applyAlignment=\"1\"><alignment vertical=\"center\" wrapText=\"{(fill == 0 && border == 0 ? 0 : 1)}\"/></xf>";
            Add("xl/styles.xml", $"<styleSheet xmlns=\"{main}\"><fonts count=\"5\">{Font(11, "000000", false)}{Font(16, "1F3864", true)}{Font(12, "FFFFFF", true)}{Font(11, "000000", true)}{Font(16, "1F3864", true)}</fonts>"
                + $"<fills count=\"4\"><fill><patternFill patternType=\"none\"/></fill><fill><patternFill patternType=\"gray125\"/></fill>{Fill("00B0F0")}{Fill("FCE4D6")}</fills>"
                + "<borders count=\"2\"><border/><border><left style=\"thin\"/><right style=\"thin\"/><top style=\"thin\"/><bottom style=\"thin\"/></border></borders>"
                + "<cellStyleXfs count=\"1\"><xf/></cellStyleXfs>"
                + $"<cellXfs count=\"6\">{Xf(0, 0, 0)}{Xf(1, 0, 0)}{Xf(2, 2, 0)}{Xf(3, 3, 1)}{Xf(0, 0, 1)}{Xf(4, 0, 1)}</cellXfs></styleSheet>");
            var widths = string.Concat(new[] { 46, 24, 44, 24, 22, 30, 30 }.Select((w, i) => $"<col min=\"{i + 1}\" max=\"{i + 1}\" width=\"{w}\" customWidth=\"1\"/>"));
            Add("xl/worksheets/sheet1.xml", $"<worksheet xmlns=\"{main}\"><sheetPr><pageSetUpPr fitToPage=\"1\"/></sheetPr><cols>{widths}</cols><sheetData>{rows}</sheetData><pageMargins left=\"0.3\" right=\"0.3\" top=\"0.4\" bottom=\"0.4\" header=\"0\" footer=\"0\"/><pageSetup paperSize=\"8\" orientation=\"landscape\" fitToHeight=\"0\"/></worksheet>");
        }
        return ms.ToArray();
    }

    // control characters are not allowed in XML 1.0
    private static string Escape(string s) => SecurityElement.Escape(new string(s.Where(c => c is '\t' or '\n' or '\r' || c >= ' ').ToArray()))!;
}
