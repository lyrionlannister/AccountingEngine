namespace Accounting.Exports;

/// <summary>Formato de archivo de una exportación generada en el servidor.</summary>
public enum ExportFormat
{
    Xlsx,
    Pdf
}

/// <summary>Archivo ya generado, listo para responder como descarga.</summary>
public sealed record ExportFile(byte[] Content, string ContentType, string FileName);

public enum ExportCellKind
{
    Text,
    Money,
    Integer,
    Date
}

/// <summary>
/// Celda de una exportación. El dinero viaja siempre como <see cref="decimal"/> (nunca double): en Excel queda
/// como número con formato de moneda y en PDF se formatea según el país de la empresa.
/// </summary>
public sealed record ExportCell(ExportCellKind Kind, string? Text, decimal? Money, long? Integer, DateOnly? Date)
{
    public static ExportCell OfText(string? text) => new(ExportCellKind.Text, text ?? string.Empty, null, null, null);

    public static ExportCell OfMoney(decimal amount) => new(ExportCellKind.Money, null, amount, null, null);

    public static ExportCell OfInteger(long? value) => new(ExportCellKind.Integer, null, null, value, null);

    public static ExportCell OfDate(DateOnly date) => new(ExportCellKind.Date, null, null, null, date);
}

/// <summary>Columna de la tabla exportada: encabezado, ancho relativo y alineación.</summary>
public sealed record ExportColumn(string Header, double Width, bool AlignRight = false);

/// <summary>Fila de datos; <see cref="IsTotal"/> la pinta en negrita en ambos formatos.</summary>
public sealed record ExportRow(IReadOnlyList<ExportCell> Cells, bool IsTotal = false);

/// <summary>
/// Documento tabular que se exporta igual a Excel (.xlsx) y a PDF: título, subtítulos (período, cuenta, moneda,
/// fecha de generación), columnas y filas. Los escritores no conocen contabilidad; el servicio que arma el
/// documento sí, y es quien garantiza el aislamiento por empresa antes de llegar aquí.
/// </summary>
public sealed record ExportDocument(
    string Title,
    string SheetName,
    IReadOnlyList<string> Subtitles,
    IReadOnlyList<ExportColumn> Columns,
    IReadOnlyList<ExportRow> Rows,
    string CountryCode);
