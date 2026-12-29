using Accounting.Exports;
using Microsoft.AspNetCore.Mvc;

namespace Api.Contracts;

/// <summary>Descarga de una exportación: formato pedido y respuesta de archivo sin caché.</summary>
public static class ExportDownload
{
    /// <summary>Solo "xlsx" o "pdf" (sin formato, Excel); cualquier otro valor es error de datos, no un 404.</summary>
    public static ExportFormat ParseFormat(string? format) => format?.Trim().ToLowerInvariant() switch
    {
        null or "" or "xlsx" => ExportFormat.Xlsx,
        "pdf" => ExportFormat.Pdf,
        _ => throw new ArgumentException("El formato de exportación debe ser 'xlsx' o 'pdf'.", nameof(format))
    };

    public static FileContentResult File(ControllerBase controller, ExportFile export)
    {
        // Datos contables de la empresa activa: nunca quedan en cachés compartidas ni del navegador.
        controller.Response.Headers.CacheControl = "no-store";
        return controller.File(export.Content, export.ContentType, export.FileName);
    }
}
