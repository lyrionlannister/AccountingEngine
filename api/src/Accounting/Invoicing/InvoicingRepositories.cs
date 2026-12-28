using Accounting.Domain.Invoicing;
using Accounting.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Accounting.Invoicing;

public interface IFiscalDocumentRepository
{
    Task<FiscalDocument?> FindByPublicIdAsync(long companyId, Guid publicId, CancellationToken ct);
    Task<FiscalDocument?> FindByIdempotencyKeyAsync(long companyId, string key, CancellationToken ct);
    /// <summary>Busca por el identificador del proveedor, del documento o de su nota crédito de anulación.</summary>
    Task<FiscalDocument?> FindByProviderIdAsync(long companyId, string providerId, CancellationToken ct);
    Task<(IReadOnlyList<FiscalDocument> Items, int Total)> ListAsync(long companyId, int page, int pageSize, CancellationToken ct);
    Task AddAsync(FiscalDocument document, CancellationToken ct);
    Task SaveAsync(CancellationToken ct);
}

public interface ICompanyInvoicingConfigurationRepository
{
    Task<CompanyInvoicingConfiguration?> FindActiveAsync(long companyId, CancellationToken ct);
    Task AddAsync(CompanyInvoicingConfiguration configuration, CancellationToken ct);
    Task SaveAsync(CancellationToken ct);
}

public interface IInvoiceIssuerRepository
{
    Task<InvoiceIssuer?> FindActiveAsync(long companyId, CancellationToken ct);
    Task ReplaceActiveAsync(InvoiceIssuer issuer, CancellationToken ct);
    /// <summary>
    /// Empresa dueña del emisor, activo o no. Se usa en el aviso del proveedor, que llega sin sesión: por eso
    /// ignora el filtro por empresa y la tabla no lleva RLS. No expone nada más del emisor.
    /// </summary>
    Task<long?> FindCompanyIdByExternalIdAsync(string externalId, CancellationToken ct);
}

public sealed class FiscalDocumentRepository(AppDbContext db) : IFiscalDocumentRepository
{
    public Task<FiscalDocument?> FindByPublicIdAsync(long companyId, Guid publicId, CancellationToken ct) =>
        db.FiscalDocuments.Include(d => d.Lines).Include(d => d.Events)
            .FirstOrDefaultAsync(d => d.CompanyId == companyId && d.PublicId == publicId, ct);

    public Task<FiscalDocument?> FindByIdempotencyKeyAsync(long companyId, string key, CancellationToken ct) =>
        db.FiscalDocuments.Include(d => d.Lines)
            .FirstOrDefaultAsync(d => d.CompanyId == companyId && d.IdempotencyKey == key, ct);

    public Task<FiscalDocument?> FindByProviderIdAsync(long companyId, string providerId, CancellationToken ct) =>
        db.FiscalDocuments.Include(d => d.Lines).Include(d => d.Events)
            .FirstOrDefaultAsync(d => d.CompanyId == companyId
                && (d.ExternalId == providerId || d.CancellationExternalId == providerId), ct);

    public async Task<(IReadOnlyList<FiscalDocument>, int)> ListAsync(long companyId, int page, int pageSize, CancellationToken ct)
    {
        var query = db.FiscalDocuments.AsNoTracking().Include(d => d.Lines).Where(d => d.CompanyId == companyId)
            .OrderByDescending(d => d.IssuedAt).ThenByDescending(d => d.Id);
        var total = await query.CountAsync(ct);
        var items = await query.Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(ct);
        return (items, total);
    }

    public async Task AddAsync(FiscalDocument document, CancellationToken ct)
    {
        db.FiscalDocuments.Add(document);
        await db.SaveChangesAsync(ct);
    }

    public Task SaveAsync(CancellationToken ct) => db.SaveChangesAsync(ct);
}

public sealed class CompanyInvoicingConfigurationRepository(AppDbContext db) : ICompanyInvoicingConfigurationRepository
{
    public Task<CompanyInvoicingConfiguration?> FindActiveAsync(long companyId, CancellationToken ct) =>
        db.CompanyInvoicingConfigurations.FirstOrDefaultAsync(c => c.CompanyId == companyId && c.IsActive, ct);

    public async Task AddAsync(CompanyInvoicingConfiguration configuration, CancellationToken ct)
    {
        db.CompanyInvoicingConfigurations.Add(configuration);
        await db.SaveChangesAsync(ct);
    }

    public Task SaveAsync(CancellationToken ct) => db.SaveChangesAsync(ct);
}

public sealed class InvoiceIssuerRepository(AppDbContext db) : IInvoiceIssuerRepository
{
    public Task<InvoiceIssuer?> FindActiveAsync(long companyId, CancellationToken ct) =>
        db.InvoiceIssuers.FirstOrDefaultAsync(i => i.CompanyId == companyId && i.IsActive, ct);

    public async Task ReplaceActiveAsync(InvoiceIssuer issuer, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await db.InvoiceIssuers.Where(i => i.CompanyId == issuer.CompanyId && i.IsActive)
            .ExecuteUpdateAsync(u => u.SetProperty(i => i.IsActive, false), ct);
        db.InvoiceIssuers.Add(issuer);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
    }

    public Task<long?> FindCompanyIdByExternalIdAsync(string externalId, CancellationToken ct) =>
        db.InvoiceIssuers.IgnoreQueryFilters().Where(i => i.ExternalId == externalId)
            .Select(i => (long?)i.CompanyId).FirstOrDefaultAsync(ct);
}
