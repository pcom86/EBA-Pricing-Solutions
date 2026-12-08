#nullable enable

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Xml;

namespace TenderTool.Application.Import;

public static class CtrWorkbookWriter
{
    internal static readonly DateTimeOffset ZipEntryTimestamp = new(1980, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private const string MainNamespace =
        "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private const string OfficeRelationshipNamespace =
        "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private const string PackageRelationshipNamespace =
        "http://schemas.openxmlformats.org/package/2006/relationships";
    private const string ContentTypeNamespace =
        "http://schemas.openxmlformats.org/package/2006/content-types";
    private const string XmlNamespace = "http://www.w3.org/XML/1998/namespace";

    internal sealed record WorkbookSheet(
        string Name,
        IReadOnlyDictionary<(int Row, int Column), CtrCellValue?> Cells,
        IReadOnlySet<int>? DateColumns = null);

    internal static void Write(string path, IReadOnlyList<WorkbookSheet> sheets)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        ArgumentNullException.ThrowIfNull(sheets);
        using var file = new FileStream(path, FileMode.Create, FileAccess.ReadWrite);
        Write(file, sheets);
    }

    internal static void Write(Stream destination, IReadOnlyList<WorkbookSheet> sheets)
    {
        ArgumentNullException.ThrowIfNull(destination);
        ArgumentNullException.ThrowIfNull(sheets);
        using var archive = new ZipArchive(destination, ZipArchiveMode.Create, leaveOpen: true);
        WritePackageParts(archive, sheets);
    }

    private static void WritePackageParts(
        ZipArchive archive,
        IReadOnlyList<WorkbookSheet> sheets)
    {
        WriteXml(archive, "[Content_Types].xml", writer => WriteContentTypes(writer, sheets));
        WriteXml(archive, "_rels/.rels", WriteRootRelationships);
        WriteXml(archive, "xl/workbook.xml", writer => WriteWorkbook(writer, sheets));
        WriteXml(
            archive,
            "xl/_rels/workbook.xml.rels",
            writer => WriteWorkbookRelationships(writer, sheets));
        WriteXml(archive, "xl/styles.xml", WriteStyles);
        for (var index = 0; index < sheets.Count; index++)
        {
            var sheetNumber = index + 1;
            WriteXml(
                archive,
                $"xl/worksheets/sheet{sheetNumber}.xml",
                writer => WriteWorksheet(writer, sheets[index]));
        }
    }

    private static void WriteXml(
        ZipArchive archive,
        string partName,
        Action<XmlWriter> writePart)
    {
        var entry = archive.CreateEntry(partName, CompressionLevel.Optimal);
        entry.LastWriteTime = ZipEntryTimestamp;
        using var stream = entry.Open();
        using var writer = XmlWriter.Create(stream, new XmlWriterSettings
        {
            Encoding = new UTF8Encoding(false),
            CloseOutput = false
        });
        writer.WriteStartDocument();
        writePart(writer);
        writer.WriteEndDocument();
    }

    private static void WriteContentTypes(
        XmlWriter writer,
        IReadOnlyList<WorkbookSheet> sheets)
    {
        writer.WriteStartElement("Types", ContentTypeNamespace);
        WriteDefaultContentType(writer, "rels", "application/vnd.openxmlformats-package.relationships+xml");
        WriteDefaultContentType(writer, "xml", "application/xml");
        WriteOverride(writer, "/xl/workbook.xml", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml");
        WriteOverride(writer, "/xl/styles.xml", "application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml");
        for (var index = 0; index < sheets.Count; index++)
        {
            WriteOverride(
                writer,
                $"/xl/worksheets/sheet{index + 1}.xml",
                "application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml");
        }

        writer.WriteEndElement();
    }

    private static void WriteDefaultContentType(
        XmlWriter writer,
        string extension,
        string contentType)
    {
        writer.WriteStartElement("Default", ContentTypeNamespace);
        writer.WriteAttributeString("Extension", extension);
        writer.WriteAttributeString("ContentType", contentType);
        writer.WriteEndElement();
    }

    private static void WriteOverride(
        XmlWriter writer,
        string partName,
        string contentType)
    {
        writer.WriteStartElement("Override", ContentTypeNamespace);
        writer.WriteAttributeString("PartName", partName);
        writer.WriteAttributeString("ContentType", contentType);
        writer.WriteEndElement();
    }

    private static void WriteRootRelationships(XmlWriter writer)
    {
        writer.WriteStartElement("Relationships", PackageRelationshipNamespace);
        WriteRelationship(
            writer,
            "rId1",
            "http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument",
            "xl/workbook.xml");
        writer.WriteEndElement();
    }

    private static void WriteWorkbook(
        XmlWriter writer,
        IReadOnlyList<WorkbookSheet> sheets)
    {
        writer.WriteStartElement("workbook", MainNamespace);
        writer.WriteAttributeString("xmlns", "r", null, OfficeRelationshipNamespace);
        writer.WriteStartElement("sheets", MainNamespace);
        for (var index = 0; index < sheets.Count; index++)
        {
            writer.WriteStartElement("sheet", MainNamespace);
            writer.WriteAttributeString("name", sheets[index].Name);
            writer.WriteAttributeString("sheetId", (index + 1).ToString(CultureInfo.InvariantCulture));
            writer.WriteAttributeString("r", "id", OfficeRelationshipNamespace, $"rId{index + 1}");
            writer.WriteEndElement();
        }

        writer.WriteEndElement();
        writer.WriteEndElement();
    }

    private static void WriteWorkbookRelationships(
        XmlWriter writer,
        IReadOnlyList<WorkbookSheet> sheets)
    {
        writer.WriteStartElement("Relationships", PackageRelationshipNamespace);
        for (var index = 0; index < sheets.Count; index++)
        {
            WriteRelationship(
                writer,
                $"rId{index + 1}",
                $"{OfficeRelationshipNamespace}/worksheet",
                $"worksheets/sheet{index + 1}.xml");
        }

        WriteRelationship(
            writer,
            $"rId{sheets.Count + 1}",
            $"{OfficeRelationshipNamespace}/styles",
            "styles.xml");
        writer.WriteEndElement();
    }

    private static void WriteRelationship(
        XmlWriter writer,
        string id,
        string type,
        string target)
    {
        writer.WriteStartElement("Relationship", PackageRelationshipNamespace);
        writer.WriteAttributeString("Id", id);
        writer.WriteAttributeString("Type", type);
        writer.WriteAttributeString("Target", target);
        writer.WriteEndElement();
    }

    private static void WriteStyles(XmlWriter writer)
    {
        writer.WriteStartElement("styleSheet", MainNamespace);
        writer.WriteRaw($"""
            <fonts count="1"><font><sz val="11"/><name val="Calibri"/></font></fonts>
            <fills count="2"><fill><patternFill patternType="none"/></fill><fill><patternFill patternType="gray125"/></fill></fills>
            <borders count="1"><border><left/><right/><top/><bottom/><diagonal/></border></borders>
            <cellStyleXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0"/></cellStyleXfs>
            <cellXfs count="2"><xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0"/><xf numFmtId="14" fontId="0" fillId="0" borderId="0" xfId="0" applyNumberFormat="1"/></cellXfs>
            <cellStyles count="1"><cellStyle name="Normal" xfId="0" builtinId="0"/></cellStyles>
            """);
        writer.WriteEndElement();
    }

    private static void WriteWorksheet(XmlWriter writer, WorkbookSheet sheet)
    {
        writer.WriteStartElement("worksheet", MainNamespace);
        writer.WriteStartElement("sheetData", MainNamespace);
        WriteRows(writer, sheet);
        writer.WriteEndElement();
        writer.WriteEndElement();
    }

    private static void WriteRows(XmlWriter writer, WorkbookSheet sheet)
    {
        var rows = sheet.Cells
            .Where(cell => cell.Value is not null)
            .GroupBy(cell => cell.Key.Row)
            .OrderBy(row => row.Key);
        foreach (var row in rows)
        {
            WriteRow(writer, sheet, row.Key, row);
        }
    }

    private static void WriteRow(
        XmlWriter writer,
        WorkbookSheet sheet,
        int rowNumber,
        IEnumerable<KeyValuePair<(int Row, int Column), CtrCellValue?>> cells)
    {
        writer.WriteStartElement("row", MainNamespace);
        writer.WriteAttributeString("r", rowNumber.ToString(CultureInfo.InvariantCulture));
        foreach (var cell in cells.OrderBy(cell => cell.Key.Column))
        {
            WriteCell(writer, sheet, cell.Key.Row, cell.Key.Column, cell.Value!);
        }

        writer.WriteEndElement();
    }

    private static void WriteCell(
        XmlWriter writer,
        WorkbookSheet sheet,
        int row,
        int column,
        CtrCellValue value)
    {
        var reference = CellReference(row, column);
        switch (value.Kind)
        {
            case CtrCellValueKind.Text:
                WriteTextCell(writer, reference, value.TextValue ?? string.Empty);
                break;
            case CtrCellValueKind.Integer:
                WriteNumberCell(writer, reference, value.IntegerValue!.Value, false);
                break;
            case CtrCellValueKind.Number:
                var isDate = row == 3 && sheet.DateColumns?.Contains(column) == true;
                WriteNumberCell(writer, reference, value.NumberValue!.Value, isDate);
                break;
        }
    }

    private static void WriteTextCell(XmlWriter writer, string reference, string text)
    {
        writer.WriteStartElement("c", MainNamespace);
        writer.WriteAttributeString("r", reference);
        writer.WriteAttributeString("t", "inlineStr");
        if (text.Length != 0)
        {
            writer.WriteStartElement("is", MainNamespace);
            writer.WriteStartElement("t", MainNamespace);
            writer.WriteAttributeString("xml", "space", XmlNamespace, "preserve");
            writer.WriteString(text);
            writer.WriteEndElement();
            writer.WriteEndElement();
        }
        writer.WriteEndElement();
    }

    private static void WriteNumberCell(
        XmlWriter writer,
        string reference,
        decimal value,
        bool isDate)
    {
        writer.WriteStartElement("c", MainNamespace);
        writer.WriteAttributeString("r", reference);
        if (isDate)
        {
            writer.WriteAttributeString("s", "1");
        }

        writer.WriteElementString(
            "v",
            MainNamespace,
            value.ToString(CultureInfo.InvariantCulture));
        writer.WriteEndElement();
    }

    private static string CellReference(int row, int column) =>
        $"{ColumnName(column)}{row.ToString(CultureInfo.InvariantCulture)}";

    private static string ColumnName(int column)
    {
        var name = new StringBuilder();
        while (column > 0)
        {
            column--;
            name.Insert(0, (char)('A' + column % 26));
            column /= 26;
        }

        return name.ToString();
    }
}
