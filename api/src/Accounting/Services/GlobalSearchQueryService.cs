using Accounting.DTOs;
using Shared;

namespace Accounting.Services;

/// <summary>
/// Buscador global (Ctrl+K): lectura transversal para cualquier rol de la empresa (Admin, Accountant y
/// Viewer) sobre comprobantes, cuentas del plan (PUC en Colombia), terceros y facturas de la empresa activa,
/// en una sola respuesta agrupada por tipo.
///
/// El texto se recorta y se acota: con menos de <see cref="MinQueryLength"/> caracteres no se toca la base
/// de datos y los grupos vuelven vacíos, y un texto más largo que <see cref="MaxQueryLength"/> se trunca.
/// El límite por grupo se acota entre 1 y <see cref="MaxLimitPerGroup"/>; pedir más no trae más filas.
///
/// El patrón LIKE se escapa aquí, en un solo sitio: «%», «_» y «\» del texto del usuario se buscan como
/// caracteres literales, nunca como comodines. Sin ese escape, buscar «%» devolvería la empresa entera.
/// </summary>
public sealed class GlobalSearchQueryService(
    IGlobalSearchRepository search, ICurrentCompanyContext currentCompany)
{
    /// <summary>Caracteres mínimos para buscar; con menos, grupos vacíos sin consultar.</summary>
    public const int MinQueryLength = 2;

    /// <summary>Tope del texto buscado; lo que pase de aquí se trunca antes de armar el patrón.</summary>
    public const int MaxQueryLength = 100;

    /// <summary>Filas por grupo cuando la petición no pide límite.</summary>
    public const int DefaultLimitPerGroup = 5;

    /// <summary>Techo duro de filas por grupo, pida lo que pida la petición.</summary>
    public const int MaxLimitPerGroup = 10;

    public async Task<GlobalSearchResultDto> SearchAsync(
        long companyId, string? query, int? limit, CancellationToken cancellationToken)
    {
        RoleGuard.Require(currentCompany.Role, "Admin", "Accountant", "Viewer");

        var text = Normalize(query);
        var limitPerGroup = Math.Clamp(limit ?? DefaultLimitPerGroup, 1, MaxLimitPerGroup);

        if (text.Length < MinQueryLength)
            return new GlobalSearchResultDto(text, limitPerGroup, [], [], [], []);

        var data = await search.SearchAsync(
            companyId, ContainsPattern(text), limitPerGroup, cancellationToken);

        return new GlobalSearchResultDto(
            text,
            limitPerGroup,
            data.JournalEntries.Select(e => new GlobalSearchJournalEntryDto(
                e.PublicId, e.VoucherTypeCode, e.SequenceNumber, e.EntryDate, e.Status.ToString(),
                e.Description, e.SourceReference, $"/polizas/{e.PublicId}")).ToList(),
            data.Accounts.Select(a => new GlobalSearchAccountDto(
                a.PublicId, a.Code, a.Name, a.Type.ToString(), a.AllowsPosting, a.IsActive,
                a.AllowsPosting
                    ? $"/libro-mayor?account={a.PublicId}"
                    : $"/cuentas?q={Uri.EscapeDataString(a.Code)}")).ToList(),
            data.Parties.Select(p => new GlobalSearchPartyDto(
                p.PublicId, p.Code, p.Name, p.IsActive,
                $"/maestros?tab=parties&q={Uri.EscapeDataString(p.Code)}")).ToList(),
            data.Invoices.Select(i => new GlobalSearchInvoiceDto(
                i.PublicId, i.OfficialNumber, i.Series, i.Consecutive, i.Type.ToString(), i.Status.ToString(),
                i.ReceiverName, i.ReceiverTaxId, i.IssuedAt, $"/facturacion/{i.PublicId}")).ToList());
    }

    /// <summary>Texto buscado ya limpio: sin espacios de los bordes y truncado al tope.</summary>
    internal static string Normalize(string? query)
    {
        var text = (query ?? string.Empty).Trim();
        return text.Length <= MaxQueryLength ? text : text[..MaxQueryLength].TrimEnd();
    }

    /// <summary>
    /// Patrón LIKE de «contiene» con el texto escapado: la barra invertida es el carácter de escape (el
    /// repositorio lo declara con ESCAPE '\'), así que se escapa primero y después «%» y «_».
    /// </summary>
    internal static string ContainsPattern(string text) =>
        $"%{text.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_")}%";
}
