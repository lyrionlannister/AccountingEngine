using Accounting.Models;
using Accounting.Persistence;
using Accounting.Services;
using Microsoft.EntityFrameworkCore;

namespace Accounting.Repositories;

/// <summary>
/// Búsqueda global de la empresa activa: cuatro consultas acotadas (una por grupo), con proyección en
/// servidor, sin N+1 y con el filtro por empresa explícito en cada una. El patrón llega ya escapado del
/// servicio y se aplica con ILIKE y ESCAPE '\', así que «%» y «_» del usuario son literales y la búsqueda
/// no distingue mayúsculas. Los campos buscados son los que la persona conoce: descripción, referencia y
/// consecutivo del comprobante; código y nombre de cuenta y tercero; número oficial, serie, consecutivo,
/// receptor y su identificación en la factura. Se apoya en los índices existentes por empresa; el ILIKE de
/// «contiene» no usa índice btree, pero cada grupo se corta con LIMIT y el alcance es una sola empresa.
/// </summary>
public sealed class GlobalSearchRepository : IGlobalSearchRepository
{
    private readonly AppDbContext _context;

    public GlobalSearchRepository(AppDbContext context) => _context = context;

    public async Task<GlobalSearchData> SearchAsync(
        long companyId, string pattern, int limitPerGroup, CancellationToken cancellationToken)
    {
        var journalEntries = await (
            from entry in _context.JournalEntries.AsNoTracking()
                .Where(e => e.CompanyId == companyId)
            join voucherType in _context.VoucherTypes.AsNoTracking()
                    .Where(v => v.CompanyId == companyId)
                on entry.VoucherTypeId equals voucherType.Id
            where EF.Functions.ILike(entry.Description, pattern, "\\")
                  || (entry.SourceReference != null && EF.Functions.ILike(entry.SourceReference, pattern, "\\"))
                  || (entry.SequenceNumber != null
                      && EF.Functions.ILike(entry.SequenceNumber.Value.ToString(), pattern, "\\"))
                  || EF.Functions.ILike(voucherType.Code, pattern, "\\")
            orderby entry.EntryDate descending, entry.SequenceNumber descending
            select new GlobalSearchJournalEntryRow(
                entry.PublicId, voucherType.Code, entry.SequenceNumber, entry.EntryDate, entry.Status,
                entry.Description, entry.SourceReference))
            .Take(limitPerGroup)
            .ToListAsync(cancellationToken);

        var accounts = await _context.Accounts.AsNoTracking()
            .Where(a => a.CompanyId == companyId
                        && (EF.Functions.ILike(a.Code, pattern, "\\")
                            || EF.Functions.ILike(a.Name, pattern, "\\")))
            .OrderBy(a => a.Code)
            .Take(limitPerGroup)
            .Select(a => new GlobalSearchAccountRow(
                a.PublicId, a.Code, a.Name, a.Type, a.AllowsPosting, a.IsActive))
            .ToListAsync(cancellationToken);

        var parties = await _context.Parties.AsNoTracking()
            .Where(p => p.CompanyId == companyId
                        && (EF.Functions.ILike(p.Code, pattern, "\\")
                            || EF.Functions.ILike(p.Name, pattern, "\\")))
            .OrderBy(p => p.Code)
            .Take(limitPerGroup)
            .Select(p => new GlobalSearchPartyRow(p.PublicId, p.Code, p.Name, p.IsActive))
            .ToListAsync(cancellationToken);

        var invoices = await _context.FiscalDocuments.AsNoTracking()
            .Where(d => d.CompanyId == companyId
                        && ((d.OfficialNumber != null && EF.Functions.ILike(d.OfficialNumber, pattern, "\\"))
                            || EF.Functions.ILike(d.Series, pattern, "\\")
                            || (d.Consecutive != null
                                && EF.Functions.ILike(d.Consecutive.Value.ToString(), pattern, "\\"))
                            || EF.Functions.ILike(d.ReceiverName, pattern, "\\")
                            || EF.Functions.ILike(d.ReceiverTaxId, pattern, "\\")))
            .OrderByDescending(d => d.IssuedAt)
            .Take(limitPerGroup)
            .Select(d => new GlobalSearchInvoiceRow(
                d.PublicId, d.OfficialNumber, d.Series, d.Consecutive, d.Type, d.Status,
                d.ReceiverName, d.ReceiverTaxId, d.IssuedAt))
            .ToListAsync(cancellationToken);

        return new GlobalSearchData(journalEntries, accounts, parties, invoices);
    }
}
