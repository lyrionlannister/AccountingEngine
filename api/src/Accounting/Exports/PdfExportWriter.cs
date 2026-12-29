using System.Globalization;
using System.Text;

namespace Accounting.Exports;

/// <summary>
/// Escritor PDF 1.4 mínimo, sin dependencias (el repo no trae librería de PDF y una pesada no se justifica
/// para tres tablas): página horizontal, fuentes base Helvetica/Helvetica-Bold con codificación WinAnsi
/// (tildes y ñ del español), encabezado de tabla repetido en cada página, filas con ajuste de texto y pie
/// con número de página. El contenido no va comprimido a propósito: es verificable y el tamaño lo acota el
/// límite de filas del servicio de exportación.
/// </summary>
public static class PdfExportWriter
{
    public const string ContentType = "application/pdf";

    private const double PageWidth = 842; // A4 horizontal, en puntos
    private const double PageHeight = 595;
    private const double Margin = 36;
    private const double FontSize = 8.5;
    private const double LineHeight = 11;
    private const double CellPadding = 4;

    public static byte[] Write(ExportDocument document)
    {
        var columnWidths = ColumnWidths(document);
        var pages = Paginate(document, columnWidths);

        // Objetos: 1 catálogo, 2 páginas, 3/4 fuentes, luego por página: página + contenido.
        var objects = new List<byte[]>();
        var pageObjectNumbers = pages.Select((_, i) => 5 + i * 2).ToList();

        objects.Add(Ascii("<< /Type /Catalog /Pages 2 0 R >>"));
        objects.Add(Ascii(
            $"<< /Type /Pages /Kids [{string.Join(" ", pageObjectNumbers.Select(n => $"{n} 0 R"))}] /Count {pages.Count} >>"));
        objects.Add(Ascii("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>"));
        objects.Add(Ascii("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica-Bold /Encoding /WinAnsiEncoding >>"));

        for (var i = 0; i < pages.Count; i++)
        {
            var content = PageContent(document, columnWidths, pages[i], i + 1, pages.Count);
            objects.Add(Ascii(
                $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 {Num(PageWidth)} {Num(PageHeight)}] " +
                $"/Resources << /Font << /F1 3 0 R /F2 4 0 R >> >> /Contents {pageObjectNumbers[i] + 1} 0 R >>"));
            objects.Add(StreamObject(content));
        }

        using var stream = new MemoryStream();
        WriteAscii(stream, "%PDF-1.4\n");
        var offsets = new List<long>();
        for (var i = 0; i < objects.Count; i++)
        {
            offsets.Add(stream.Position);
            WriteAscii(stream, $"{i + 1} 0 obj\n");
            stream.Write(objects[i]);
            WriteAscii(stream, "\nendobj\n");
        }

        var xrefPosition = stream.Position;
        var xref = new StringBuilder();
        xref.Append($"xref\n0 {objects.Count + 1}\n0000000000 65535 f \n");
        foreach (var offset in offsets)
            xref.Append($"{offset:0000000000} 00000 n \n");
        xref.Append($"trailer\n<< /Size {objects.Count + 1} /Root 1 0 R >>\nstartxref\n{xrefPosition}\n%%EOF\n");
        WriteAscii(stream, xref.ToString());
        return stream.ToArray();
    }

    private sealed record PlacedRow(ExportRow Row, IReadOnlyList<IReadOnlyList<string>> Lines, double Height);

    private static List<List<PlacedRow>> Paginate(ExportDocument document, IReadOnlyList<double> columnWidths)
    {
        var placed = document.Rows.Select(row =>
        {
            var lines = row.Cells.Select((cell, i) => Wrap(CellText(cell, document.CountryCode), columnWidths[i])).ToList();
            var height = Math.Max(1, lines.Max(l => l.Count)) * LineHeight + CellPadding * 2;
            return new PlacedRow(row, lines, height);
        }).ToList();

        var pages = new List<List<PlacedRow>>();
        var current = new List<PlacedRow>();
        var available = PageHeight - Margin * 2 - HeaderBlockHeight(document) - TableHeaderHeight(document, columnWidths);
        var used = 0d;
        foreach (var row in placed)
        {
            if (current.Count > 0 && used + row.Height > available)
            {
                pages.Add(current);
                current = new List<PlacedRow>();
                used = 0;
                // Las páginas siguientes no repiten título ni subtítulos: cabe más tabla.
                available = PageHeight - Margin * 2 - TableHeaderHeight(document, columnWidths);
            }

            current.Add(row);
            used += row.Height;
        }

        pages.Add(current);
        return pages;
    }

    private static double HeaderBlockHeight(ExportDocument document) =>
        20 + document.Subtitles.Count * 13 + 10;

    private static double TableHeaderHeight(ExportDocument document, IReadOnlyList<double> columnWidths) =>
        Math.Max(1, document.Columns.Select((c, i) => Wrap(c.Header, columnWidths[i]).Count).Max()) * LineHeight + CellPadding * 2;

    private static byte[] PageContent(
        ExportDocument document, IReadOnlyList<double> columnWidths, IReadOnlyList<PlacedRow> rows,
        int pageNumber, int pageCount)
    {
        var content = new StringBuilder();
        var y = PageHeight - Margin;

        if (pageNumber == 1)
        {
            content.Append(Text(0, Margin, y - 14, 15, bold: true, document.Title));
            y -= 20;
            foreach (var subtitle in document.Subtitles)
            {
                content.Append(Text(0, Margin, y - 9, 9.5, bold: false, subtitle, gray: true));
                y -= 13;
            }

            y -= 10;
        }

        // Encabezado de la tabla.
        var headerHeight = TableHeaderHeight(document, columnWidths);
        content.Append($"0.12 0.22 0.39 rg {Num(Margin)} {Num(y - headerHeight)} {Num(PageWidth - Margin * 2)} {Num(headerHeight)} re f\n");
        var x = Margin;
        for (var i = 0; i < document.Columns.Count; i++)
        {
            var lines = Wrap(document.Columns[i].Header, columnWidths[i]);
            for (var line = 0; line < lines.Count; line++)
            {
                var textX = document.Columns[i].AlignRight
                    ? x + columnWidths[i] - CellPadding - TextWidth(lines[line], FontSize)
                    : x + CellPadding;
                content.Append(Text(1, textX, y - CellPadding - FontSize - line * LineHeight, FontSize, bold: true, lines[line]));
            }

            x += columnWidths[i];
        }

        y -= headerHeight;

        for (var r = 0; r < rows.Count; r++)
        {
            var placed = rows[r];
            if (r % 2 == 1)
                content.Append($"0.96 0.97 0.98 rg {Num(Margin)} {Num(y - placed.Height)} {Num(PageWidth - Margin * 2)} {Num(placed.Height)} re f\n");
            if (placed.Row.IsTotal)
                content.Append($"0.12 0.22 0.39 RG 1 w {Num(Margin)} {Num(y)} m {Num(PageWidth - Margin)} {Num(y)} l S\n");

            x = Margin;
            for (var i = 0; i < placed.Lines.Count; i++)
            {
                for (var line = 0; line < placed.Lines[i].Count; line++)
                {
                    var text = placed.Lines[i][line];
                    var textX = document.Columns[i].AlignRight
                        ? x + columnWidths[i] - CellPadding - TextWidth(text, FontSize)
                        : x + CellPadding;
                    content.Append(Text(0, textX, y - CellPadding - FontSize - line * LineHeight, FontSize, placed.Row.IsTotal, text));
                }

                x += columnWidths[i];
            }

            y -= placed.Height;
            content.Append($"0.85 0.87 0.90 RG 0.5 w {Num(Margin)} {Num(y)} m {Num(PageWidth - Margin)} {Num(y)} l S\n");
        }

        if (rows.Count == 0)
            content.Append(Text(0, Margin, y - 16, 10, bold: false, "Sin registros para los filtros elegidos.", gray: true));

        var footer = $"{document.Title} · Página {pageNumber} de {pageCount}";
        content.Append(Text(0, PageWidth - Margin - TextWidth(footer, 8), Margin - 16, 8, bold: false, footer, gray: true));
        return WinAnsi(content.ToString());
    }

    private static string CellText(ExportCell cell, string countryCode) => cell.Kind switch
    {
        ExportCellKind.Money => ExportMoneyFormatter.Format(cell.Money!.Value, countryCode),
        ExportCellKind.Integer => cell.Integer?.ToString(CultureInfo.InvariantCulture) ?? "—",
        ExportCellKind.Date => cell.Date!.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        _ => cell.Text ?? string.Empty
    };

    private static IReadOnlyList<double> ColumnWidths(ExportDocument document)
    {
        var totalWeight = document.Columns.Sum(c => c.Width);
        var available = PageWidth - Margin * 2;
        return document.Columns.Select(c => available * c.Width / totalWeight).ToList();
    }

    /// <summary>Ancho aproximado de Helvetica: 0.52 em promedio por carácter a este tamaño.</summary>
    private static double TextWidth(string text, double fontSize) => text.Length * fontSize * 0.52;

    private static IReadOnlyList<string> Wrap(string text, double columnWidth)
    {
        var maxChars = Math.Max(4, (int)((columnWidth - CellPadding * 2) / (FontSize * 0.52)));
        var lines = new List<string>();
        foreach (var paragraph in text.Replace("\r", string.Empty).Split('\n'))
        {
            var current = string.Empty;
            foreach (var word in paragraph.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                var candidate = current.Length == 0 ? word : $"{current} {word}";
                if (candidate.Length <= maxChars)
                {
                    current = candidate;
                    continue;
                }

                if (current.Length > 0)
                    lines.Add(current);
                current = word;
                while (current.Length > maxChars)
                {
                    lines.Add(current[..maxChars]);
                    current = current[maxChars..];
                }
            }

            lines.Add(current);
        }

        return lines.Count == 0 ? [""] : lines;
    }

    /// <summary>Texto posicionado; <paramref name="white"/> = 1 para el encabezado oscuro.</summary>
    private static string Text(int white, double x, double y, double size, bool bold, string text, bool gray = false)
    {
        var color = white == 1 ? "1 1 1 rg" : gray ? "0.35 0.35 0.35 rg" : "0 0 0 rg";
        var font = bold ? "F2" : "F1";
        return $"BT {color} /{font} {Num(size)} Tf {Num(x)} {Num(y)} Td ({Escape(text)}) Tj ET\n";
    }

    private static string Escape(string text) =>
        text.Replace("\\", "\\\\").Replace("(", "\\(").Replace(")", "\\)");

    private static string Num(double value) => value.ToString("0.##", CultureInfo.InvariantCulture);

    private static byte[] Ascii(string text) => Encoding.ASCII.GetBytes(text);

    private static void WriteAscii(Stream stream, string text)
    {
        var bytes = Ascii(text);
        stream.Write(bytes, 0, bytes.Length);
    }

    private static byte[] StreamObject(byte[] content)
    {
        using var stream = new MemoryStream();
        WriteAscii(stream, $"<< /Length {content.Length} >>\nstream\n");
        stream.Write(content);
        WriteAscii(stream, "endstream");
        return stream.ToArray();
    }

    /// <summary>
    /// Codifica en WinAnsi (CP1252) sin depender del proveedor de páginas de código: el rango Latin-1
    /// coincide byte a byte y los signos tipográficos habituales se mapean a mano; el resto, '?'.
    /// </summary>
    internal static byte[] WinAnsi(string text)
    {
        var bytes = new List<byte>(text.Length);
        foreach (var c in text)
        {
            bytes.Add(c switch
            {
                <= 'ÿ' => (byte)c,
                '€' => 0x80,
                '‘' => 0x91,
                '’' => 0x92,
                '“' => 0x93,
                '”' => 0x94,
                '–' => 0x96,
                '—' => 0x97,
                '…' => 0x85,
                _ => (byte)'?'
            });
        }

        return bytes.ToArray();
    }
}
