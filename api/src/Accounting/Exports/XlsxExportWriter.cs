using System.Globalization;
using System.IO.Compression;
using System.Text;

namespace Accounting.Exports;

/// <summary>
/// Escritor .xlsx (OpenXML) mínimo, sin dependencias: el repo no trae ninguna librería de Excel/PDF y agregar
/// una pesada (ClosedXML/EPPlus) solo para tres tablas no se justifica. Genera el paquete ZIP con las partes
/// obligatorias de SpreadsheetML: tipos de contenido, workbook, hoja y estilos. Las celdas de texto van como
/// <c>inlineStr</c> (nunca como fórmula, así un texto que empieza por "=" no se ejecuta en Excel) y el dinero
/// como número decimal con formato #,##0.00, para que el contador pueda sumar y filtrar en la hoja.
/// </summary>
public static class XlsxExportWriter
{
    public const string ContentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    // Índices de cellXfs en styles.xml; deben coincidir con el orden declarado allí.
    private const int StyleDefault = 0;
    private const int StyleTitle = 1;
    private const int StyleSubtitle = 2;
    private const int StyleHeader = 3;
    private const int StyleMoney = 4;
    private const int StyleMoneyTotal = 5;
    private const int StyleDate = 6;
    private const int StyleInteger = 7;
    private const int StyleTextTotal = 8;
    private const int StyleDateTotal = 9;
    private const int StyleIntegerTotal = 10;

    public static byte[] Write(ExportDocument document)
    {
        using var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            WriteEntry(zip, "[Content_Types].xml", ContentTypesXml);
            WriteEntry(zip, "_rels/.rels", RootRelsXml);
            WriteEntry(zip, "xl/workbook.xml", WorkbookXml(document.SheetName));
            WriteEntry(zip, "xl/_rels/workbook.xml.rels", WorkbookRelsXml);
            WriteEntry(zip, "xl/styles.xml", StylesXml);
            WriteEntry(zip, "xl/worksheets/sheet1.xml", SheetXml(document));
        }

        return stream.ToArray();
    }

    private static void WriteEntry(ZipArchive zip, string name, string content)
    {
        var entry = zip.CreateEntry(name, CompressionLevel.Optimal);
        using var writer = new StreamWriter(entry.Open(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        writer.Write(content);
    }

    private const string ContentTypesXml =
        """<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types"><Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/><Default Extension="xml" ContentType="application/xml"/><Override PartName="/xl/workbook.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"/><Override PartName="/xl/worksheets/sheet1.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"/><Override PartName="/xl/styles.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml"/></Types>""";

    private const string RootRelsXml =
        """<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="xl/workbook.xml"/></Relationships>""";

    private const string WorkbookRelsXml =
        """<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet" Target="worksheets/sheet1.xml"/><Relationship Id="rId2" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles" Target="styles.xml"/></Relationships>""";

    private static string WorkbookXml(string sheetName) =>
        $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><workbook xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main" xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships"><sheets><sheet name="{Escape(SafeSheetName(sheetName))}" sheetId="1" r:id="rId1"/></sheets></workbook>""";

    /// <summary>Excel limita el nombre de hoja a 31 caracteres y prohíbe \ / ? * [ ] : en él.</summary>
    internal static string SafeSheetName(string name)
    {
        var cleaned = new string(name.Select(c => "\\/?*[]:".Contains(c) ? ' ' : c).ToArray()).Trim();
        if (cleaned.Length == 0)
            cleaned = "Exportación";
        return cleaned.Length <= 31 ? cleaned : cleaned[..31].TrimEnd();
    }

    private const string StylesXml =
        """
        <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
        <styleSheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main">
          <numFmts count="2">
            <numFmt numFmtId="164" formatCode="#,##0.00;[Red]-#,##0.00"/>
            <numFmt numFmtId="165" formatCode="yyyy-mm-dd"/>
          </numFmts>
          <fonts count="5">
            <font><sz val="11"/><name val="Calibri"/></font>
            <font><b/><sz val="14"/><name val="Calibri"/></font>
            <font><sz val="10"/><color rgb="FF595959"/><name val="Calibri"/></font>
            <font><b/><sz val="11"/><color rgb="FFFFFFFF"/><name val="Calibri"/></font>
            <font><b/><sz val="11"/><name val="Calibri"/></font>
          </fonts>
          <fills count="3">
            <fill><patternFill patternType="none"/></fill>
            <fill><patternFill patternType="gray125"/></fill>
            <fill><patternFill patternType="solid"><fgColor rgb="FF1F3864"/></patternFill></fill>
          </fills>
          <borders count="2">
            <border/>
            <border><bottom style="thin"><color rgb="FFBFBFBF"/></bottom></border>
          </borders>
          <cellStyleXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0"/></cellStyleXfs>
          <cellXfs count="11">
            <xf numFmtId="0" fontId="0" fillId="0" borderId="1" xfId="0" applyBorder="1"/>
            <xf numFmtId="0" fontId="1" fillId="0" borderId="0" xfId="0" applyFont="1"/>
            <xf numFmtId="0" fontId="2" fillId="0" borderId="0" xfId="0" applyFont="1"/>
            <xf numFmtId="0" fontId="3" fillId="2" borderId="0" xfId="0" applyFont="1" applyFill="1"><alignment horizontal="center" vertical="center" wrapText="1"/></xf>
            <xf numFmtId="164" fontId="0" fillId="0" borderId="1" xfId="0" applyNumberFormat="1" applyBorder="1"/>
            <xf numFmtId="164" fontId="4" fillId="0" borderId="1" xfId="0" applyNumberFormat="1" applyFont="1" applyBorder="1"/>
            <xf numFmtId="165" fontId="0" fillId="0" borderId="1" xfId="0" applyNumberFormat="1" applyBorder="1"/>
            <xf numFmtId="0" fontId="0" fillId="0" borderId="1" xfId="0" applyBorder="1"><alignment horizontal="right"/></xf>
            <xf numFmtId="0" fontId="4" fillId="0" borderId="1" xfId="0" applyFont="1" applyBorder="1"/>
            <xf numFmtId="165" fontId="4" fillId="0" borderId="1" xfId="0" applyNumberFormat="1" applyFont="1" applyBorder="1"/>
            <xf numFmtId="0" fontId="4" fillId="0" borderId="1" xfId="0" applyFont="1" applyBorder="1"><alignment horizontal="right"/></xf>
          </cellXfs>
          <cellStyles count="1"><cellStyle name="Normal" xfId="0" builtinId="0"/></cellStyles>
        </styleSheet>
        """;

    private static string SheetXml(ExportDocument document)
    {
        var builder = new StringBuilder();
        builder.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        builder.Append("""<worksheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main">""");

        // Anchos: el peso relativo de cada columna se traduce a unidades de carácter de Excel.
        builder.Append("<cols>");
        for (var i = 0; i < document.Columns.Count; i++)
        {
            var width = Math.Clamp(document.Columns[i].Width * 2.2, 10, 60).ToString("0.0", CultureInfo.InvariantCulture);
            builder.Append($"""<col min="{i + 1}" max="{i + 1}" width="{width}" customWidth="1"/>""");
        }

        builder.Append("</cols>");

        var headerRow = 2 + document.Subtitles.Count + 1;
        builder.Append($"""<sheetViews><sheetView workbookViewId="0"><pane ySplit="{headerRow}" topLeftCell="A{headerRow + 1}" activePane="bottomLeft" state="frozen"/></sheetView></sheetViews>""");
        builder.Append("<sheetData>");

        var row = 1;
        AppendTextRow(builder, row++, document.Title, StyleTitle);
        foreach (var subtitle in document.Subtitles)
            AppendTextRow(builder, row++, subtitle, StyleSubtitle);
        row++; // fila en blanco antes del encabezado

        builder.Append($"""<row r="{row}" ht="30" customHeight="1">""");
        for (var i = 0; i < document.Columns.Count; i++)
            AppendInlineString(builder, CellReference(i, row), StyleHeader, document.Columns[i].Header);
        builder.Append("</row>");
        row++;

        foreach (var exportRow in document.Rows)
        {
            builder.Append($"""<row r="{row}">""");
            for (var i = 0; i < exportRow.Cells.Count; i++)
                AppendCell(builder, CellReference(i, row), exportRow.Cells[i], exportRow.IsTotal);
            builder.Append("</row>");
            row++;
        }

        builder.Append("</sheetData>");
        if (document.Rows.Count > 0)
        {
            var lastColumn = ColumnName(document.Columns.Count - 1);
            builder.Append($"""<autoFilter ref="A{headerRow}:{lastColumn}{row - 1}"/>""");
        }

        builder.Append("</worksheet>");
        return builder.ToString();
    }

    private static void AppendTextRow(StringBuilder builder, int row, string text, int style)
    {
        builder.Append($"""<row r="{row}">""");
        AppendInlineString(builder, CellReference(0, row), style, text);
        builder.Append("</row>");
    }

    private static void AppendCell(StringBuilder builder, string reference, ExportCell cell, bool isTotal)
    {
        switch (cell.Kind)
        {
            case ExportCellKind.Money:
                builder.Append($"""<c r="{reference}" s="{(isTotal ? StyleMoneyTotal : StyleMoney)}"><v>{cell.Money!.Value.ToString(CultureInfo.InvariantCulture)}</v></c>""");
                break;
            case ExportCellKind.Integer when cell.Integer is not null:
                builder.Append($"""<c r="{reference}" s="{(isTotal ? StyleIntegerTotal : StyleInteger)}"><v>{cell.Integer.Value.ToString(CultureInfo.InvariantCulture)}</v></c>""");
                break;
            case ExportCellKind.Date:
                // Serial de Excel: días desde el 30 de diciembre de 1899.
                var serial = cell.Date!.Value.DayNumber - new DateOnly(1899, 12, 30).DayNumber;
                builder.Append($"""<c r="{reference}" s="{(isTotal ? StyleDateTotal : StyleDate)}"><v>{serial.ToString(CultureInfo.InvariantCulture)}</v></c>""");
                break;
            default:
                AppendInlineString(builder, reference, isTotal ? StyleTextTotal : StyleDefault, cell.Text ?? string.Empty);
                break;
        }
    }

    private static void AppendInlineString(StringBuilder builder, string reference, int style, string text)
    {
        builder.Append($"""<c r="{reference}" s="{style}" t="inlineStr"><is><t xml:space="preserve">{Escape(text)}</t></is></c>""");
    }

    internal static string ColumnName(int index)
    {
        var name = string.Empty;
        var value = index + 1;
        while (value > 0)
        {
            var remainder = (value - 1) % 26;
            name = (char)('A' + remainder) + name;
            value = (value - 1) / 26;
        }

        return name;
    }

    private static string CellReference(int columnIndex, int row) => $"{ColumnName(columnIndex)}{row}";

    /// <summary>Escapa XML y retira caracteres de control que Excel rechaza dentro de una celda.</summary>
    internal static string Escape(string text)
    {
        var cleaned = new string(text.Where(c => c is '\t' or '\n' or '\r' || !char.IsControl(c)).ToArray());
        return cleaned.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;").Replace("\"", "&quot;");
    }
}
