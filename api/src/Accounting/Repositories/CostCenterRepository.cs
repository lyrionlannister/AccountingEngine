using Accounting.Domain;
using Accounting.Domain.Enums;
using Accounting.Persistence;
using Accounting.Services;
using Microsoft.EntityFrameworkCore;

namespace Accounting.Repositories;

public sealed class CostCenterRepository : ICostCenterRepository
{
    private readonly AppDbContext _context;

    public CostCenterRepository(AppDbContext context) => _context = context;

    public async Task<IReadOnlyList<CostCenter>> FindManyByIdAsync(long companyId, IReadOnlyCollection<long> ids, CancellationToken cancellationToken) =>
        await _context.CostCenters.AsNoTracking().Where(c => c.CompanyId == companyId && ids.Contains(c.Id)).ToListAsync(cancellationToken);

    public Task AddAsync(CostCenter entity, CancellationToken cancellationToken) =>
        MasterDataInsert.AddAsync(_context, entity, constraint => constraint == "IX_centros_costo_empresa_id_codigo"
            ? new MasterDataCodeAlreadyExistsException(MasterDataKind.CostCenter, entity.Code)
            : null, cancellationToken);

    public Task<CostCenter?> FindByPublicIdAsync(long companyId, Guid publicId, CancellationToken cancellationToken) =>
        _context.CostCenters.AsNoTracking().FirstOrDefaultAsync(c => c.CompanyId == companyId && c.PublicId == publicId, cancellationToken);

    public async Task<IReadOnlyList<CostCenter>> FindManyByPublicIdAsync(long companyId, IReadOnlyCollection<Guid> publicIds, CancellationToken cancellationToken) =>
        await _context.CostCenters.AsNoTracking().Where(c => c.CompanyId == companyId && publicIds.Contains(c.PublicId)).ToListAsync(cancellationToken);

    public Task<CostCenter?> FindForUpdateAsync(long companyId, Guid publicId, CancellationToken cancellationToken) =>
        _context.CostCenters.FirstOrDefaultAsync(c => c.CompanyId == companyId && c.PublicId == publicId, cancellationToken);

    public Task SaveAsync(CancellationToken cancellationToken) => _context.SaveChangesAsync(cancellationToken);

    public Task<int> CountDraftReferencesAsync(long companyId, long id, CancellationToken cancellationToken) =>
        _context.JournalEntries
            .Where(e => e.CompanyId == companyId && e.Status == JournalEntryStatus.Draft)
            .SelectMany(e => e.Lines)
            .CountAsync(l => l.CostCenterId == id, cancellationToken);

    public async Task<(IReadOnlyList<CostCenter> Items, int TotalItems)> ListAsync(
        long companyId, bool? isActive, int page, int pageSize, CancellationToken cancellationToken)
    {
        var query = _context.CostCenters.AsNoTracking().Where(c => c.CompanyId == companyId);
        if (isActive is not null)
            query = query.Where(c => c.IsActive == isActive.Value);

        var totalItems = await query.CountAsync(cancellationToken);
        var items = await query.OrderBy(c => c.Code).Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(cancellationToken);

        return (items, totalItems);
    }
}
