using Accounting.Domain.Invoicing;
using Accounting.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Accounting.Invoicing;

public interface IFiscalDocumentRepository
{
    Task<FiscalDocument?> FindByPublicIdAsync(long companyId, Guid publicId, CancellationToken ct);
    Task<FiscalDocument?> FindByIdempotencyKeyAsync(long companyId, string key, CancellationToken ct);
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

public sealed class FiscalDocumentRepository(AppDbContext db) : IFiscalDocumentRepository
{
    public Task<FiscalDocument?> FindByPublicIdAsync(long companyId, Guid publicId, CancellationToken ct) =>
        db.FiscalDocuments.Include(d => d.Lines).Include(d => d.Events)
            .FirstOrDefaultAsync(d => d.CompanyId == companyId && d.PublicId == publicId, ct);

    public Task<FiscalDocument?> FindByIdempotencyKeyAsync(long companyId, string key, CancellationToken ct) =>
        db.FiscalDocuments.Include(d => d.Lines)
            .FirstOrDefaultAsync(d => d.CompanyId == companyId && d.IdempotencyKey == key, ct);

    public async Task<(IReadOnlyList<FiscalDocument>, int)> ListAsync(long companyId, int page, int pageSize, CancellationToken ct)
    {
        var query = db.FiscalDocuments.Include(d => d.Lines).Where(d => d.CompanyId == companyId)
            .OrderByDescending(d => d.IssuedAt);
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
