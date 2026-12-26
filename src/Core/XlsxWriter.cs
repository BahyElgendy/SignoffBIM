using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Xml;

namespace SignoffBIM.Core;

public sealed record SheetData(string Name, string[] Headers, List<object[]> Rows, double[] Widths);

/// <summary>
/// Minimal .xlsx writer. Deliberately dependency-free: add-ins share Revit's process,
/// so a bundled Excel library can clash with another add-in's version.
/// </summary>
public static class XlsxWriter
{
    private const string Main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private const string Rel = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private const string Pkg = "http://schemas.openxmlformats.org/package/2006/relationships";
    private const string Decl = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>";

    private const int MaxCell = 32767; // Excel's limit for one cell

    /// <summary>Writes beside the old report and replaces it only when complete, so a failure leaves the old one as it was.</summary>
    public static void Write(string path, IReadOnlyList<SheetData> sheets)
    {
        string unfinished = $"{path}.{System.Guid.NewGuid():N}.tmp";
        try
        {
            WriteFile(unfinished, sheets);
            File.Move(unfinished, path, true);
        }
        finally { File.Delete(unfinished); }
    }

    private static void WriteFile(string path, IReadOnlyList<SheetData> sheets)
    {
        using var file = File.Create(path);
        using var zip = new ZipArchive(file, ZipArchiveMode.Create);
        var n = Enumerable.Range(1, sheets.Count).ToList();

        Add(zip, "[Content_Types].xml", Decl +
            "<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\">" +
            "<Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/>" +
            "<Default Extension=\"xml\" ContentType=\"application/xml\"/>" +
            "<Override PartName=\"/xl/workbook.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml\"/>" +
            "<Override PartName=\"/xl/styles.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml\"/>" +
            string.Concat(n.Select(i => $"<Override PartName=\"/xl/worksheets/sheet{i}.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml\"/>")) +
            "</Types>");
        Add(zip, "_rels/.rels", Decl + $"<Relationships xmlns=\"{Pkg}\"><Relationship Id=\"rId1\" Type=\"{Rel}/officeDocument\" Target=\"xl/workbook.xml\"/></Relationships>");
        Add(zip, "xl/workbook.xml", Decl + $"<workbook xmlns=\"{Main}\" xmlns:r=\"{Rel}\"><sheets>" +
            string.Concat(n.Select(i => $"<sheet name=\"{sheets[i - 1].Name}\" sheetId=\"{i}\" r:id=\"rId{i}\"/>")) + "</sheets></workbook>");
        Add(zip, "xl/_rels/workbook.xml.rels", Decl + $"<Relationships xmlns=\"{Pkg}\">" +
            string.Concat(n.Select(i => $"<Relationship Id=\"rId{i}\" Type=\"{Rel}/worksheet\" Target=\"worksheets/sheet{i}.xml\"/>")) +
            $"<Relationship Id=\"rId{sheets.Count + 1}\" Type=\"{Rel}/styles\" Target=\"styles.xml\"/></Relationships>");
        Add(zip, "xl/styles.xml", Decl + $"<styleSheet xmlns=\"{Main}\">" +
            "<fonts count=\"2\"><font><sz val=\"11\"/><name val=\"Calibri\"/></font><font><b/><sz val=\"11\"/><color rgb=\"FFFFFFFF\"/><name val=\"Calibri\"/></font></fonts>" +
            "<fills count=\"3\"><fill><patternFill patternType=\"none\"/></fill><fill><patternFill patternType=\"gray125\"/></fill><fill><patternFill patternType=\"solid\"><fgColor rgb=\"FF1F4E79\"/></patternFill></fill></fills>" +
            "<borders count=\"1\"><border/></borders><cellStyleXfs count=\"1\"><xf/></cellStyleXfs>" +
            "<cellXfs count=\"2\"><xf xfId=\"0\"/><xf xfId=\"0\" fontId=\"1\" fillId=\"2\" applyFont=\"1\" applyFill=\"1\"/></cellXfs></styleSheet>");
        foreach (int i in n) WriteSheet(zip, i, sheets[i - 1]);
    }

    private static void WriteSheet(ZipArchive zip, int index, SheetData s)
    {
        using var stream = zip.CreateEntry($"xl/worksheets/sheet{index}.xml").Open();
        using var w = XmlWriter.Create(stream, new XmlWriterSettings { Encoding = new UTF8Encoding(false) });
        w.WriteStartElement("worksheet", Main);
        w.WriteRaw("<sheetViews><sheetView workbookViewId=\"0\"><pane ySplit=\"1\" topLeftCell=\"A2\" activePane=\"bottomLeft\" state=\"frozen\"/></sheetView></sheetViews><cols>");
        for (int c = 0; c < s.Widths.Length; c++)
            w.WriteRaw($"<col min=\"{c + 1}\" max=\"{c + 1}\" width=\"{s.Widths[c].ToString(CultureInfo.InvariantCulture)}\" customWidth=\"1\"/>");
        w.WriteRaw("</cols>");
        w.WriteStartElement("sheetData", Main);
        WriteRow(w, 1, s.Headers, 1);
        for (int r = 0; r < s.Rows.Count; r++) WriteRow(w, r + 2, s.Rows[r], 0);
        w.WriteEndElement();
        w.WriteRaw($"<autoFilter ref=\"A1:{(char)('A' + s.Headers.Length - 1)}{s.Rows.Count + 1}\"/>");
        w.WriteEndElement();
    }

    private static void WriteRow(XmlWriter w, int row, IEnumerable<object> cells, int style)
    {
        w.WriteStartElement("row", Main);
        w.WriteAttributeString("r", row.ToString(CultureInfo.InvariantCulture));
        int col = 0;
        foreach (object cell in cells)
        {
            w.WriteStartElement("c", Main);
            w.WriteAttributeString("r", $"{(char)('A' + col++)}{row}");
            w.WriteAttributeString("s", style.ToString(CultureInfo.InvariantCulture));
            if (cell is long or int)
            {
                w.WriteElementString("v", Main, string.Format(CultureInfo.InvariantCulture, "{0}", cell));
            }
            else
            {
                // Inline strings are never evaluated, so a mark such as "=A1" stays plain text.
                w.WriteAttributeString("t", "inlineStr");
                w.WriteStartElement("is", Main);
                w.WriteStartElement("t", Main);
                w.WriteAttributeString("xml", "space", null, "preserve");
                w.WriteString(CellText(cell?.ToString() ?? ""));
                w.WriteEndElement();
                w.WriteEndElement();
            }
            w.WriteEndElement();
        }
        w.WriteEndElement();
    }

    /// <summary>Drops characters Excel cannot store and shortens text that would make it call the file damaged.</summary>
    public static string CellText(string text)
    {
        // Whole characters only: emoji and rare letters are stored as pairs.
        string clean = string.Concat(text.EnumerateRunes().Where(r => r.Value > 0xFFFF || XmlConvert.IsXmlChar((char)r.Value)).Select(r => r.ToString()));
        if (clean.Length <= MaxCell) return clean;
        int cut = MaxCell - 60;
        int space = clean.LastIndexOf(' ', cut, 100); // do not cut a word or an element id in two
        if (space > 0) cut = space;
        else if (char.IsHighSurrogate(clean[cut - 1])) cut--;
        return $"{clean[..cut]} ... ({(clean.Length - cut).ToString(CultureInfo.InvariantCulture)} more characters left out)";
    }

    private static void Add(ZipArchive zip, string name, string xml)
    {
        using var writer = new StreamWriter(zip.CreateEntry(name).Open(), new UTF8Encoding(false));
        writer.Write(xml);
    }
}
