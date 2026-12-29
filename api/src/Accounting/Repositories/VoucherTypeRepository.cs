using Accounting.Domain;
using Accounting.Domain.Enums;
using Accounting.Persistence;
using Accounting.Services;
using Microsoft.EntityFrameworkCore;

namespace Accounting.Repositories;

public sealed class VoucherTypeRepository : IVoucherTypeRepository
{
    private readonly AppDbContext _context;

    public VoucherTypeRepository(AppDbContext context) => _context = context;

    public Task<VoucherType?> FindByIdAsync(long companyId, long id, CancellationToken cancellationToken) =>
        _context.VoucherTypes.FirstOrDefaultAsync(v => v.CompanyId == companyId && v.Id == id, cancellationToken);

    public Task AddAsync(VoucherType entity, CancellationToken cancellationToken) =>
        MasterDataInsert.AddAsync(_context, entity, constraint => constraint == "IX_tipos_comprobante_empresa_id_codigo"
            ? new MasterDataCodeAlreadyExistsException(MasterDataKind.VoucherType, entity.Code)
            : null, cancellationToken);

    public Task<VoucherType?> FindByPublicIdAsync(long companyId, Guid publicId, CancellationToken cancellationToken) =>
        _context.VoucherTypes.AsNoTracking().FirstOrDefaultAsync(v => v.CompanyId == companyId && v.PublicId == publicId, cancellationToken);

    public Task<VoucherType?> FindForUpdateAsync(long companyId, Guid publicId, CancellationToken cancellationToken) =>
        _context.VoucherTypes.FirstOrDefaultAsync(v => v.CompanyId == companyId && v.PublicId == publicId, cancellationToken);

    public Task SaveAsync(CancellationToken cancellationToken) => _context.SaveChangesAsync(cancellationToken);

    public Task<int> CountDraftEntriesAsync(long companyId, long voucherTypeId, CancellationToken cancellationToken) =>
        _context.JournalEntries.CountAsync(
            e => e.CompanyId == companyId && e.VoucherTypeId == voucherTypeId && e.Status == JournalEntryStatus.Draft,
            cancellationToken);

    public Task<bool> HasEntriesAsync(long companyId, long voucherTypeId, CancellationToken cancellationToken) =>
        _context.JournalEntries.AnyAsync(
            e => e.CompanyId == companyId && e.VoucherTypeId == voucherTypeId && e.Status != JournalEntryStatus.Voided,
            cancellationToken);

    public async Task<(IReadOnlyList<VoucherType> Items, int TotalItems)> ListAsync(
        long companyId, bool? isActive, int page, int pageSize, CancellationToken cancellationToken)
    {
        var query = _context.VoucherTypes.AsNoTracking().Where(v => v.CompanyId == companyId);
        if (isActive is not null)
            query = query.Where(v => v.IsActive == isActive.Value);

        var totalItems = await query.CountAsync(cancellationToken);
        var items = await query.OrderBy(v => v.Code).Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(cancellationToken);

        return (items, totalItems);
    }
}
