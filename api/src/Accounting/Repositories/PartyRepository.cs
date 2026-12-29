using Accounting.Domain;
using Accounting.Domain.Enums;
using Accounting.Persistence;
using Accounting.Services;
using Microsoft.EntityFrameworkCore;

namespace Accounting.Repositories;

public sealed class PartyRepository : IPartyRepository
{
    private readonly AppDbContext _context;

    public PartyRepository(AppDbContext context) => _context = context;

    public async Task<IReadOnlyList<Party>> FindManyByIdAsync(long companyId, IReadOnlyCollection<long> ids, CancellationToken cancellationToken) =>
        await _context.Parties.AsNoTracking().Where(p => p.CompanyId == companyId && ids.Contains(p.Id)).ToListAsync(cancellationToken);

    public Task AddAsync(Party entity, CancellationToken cancellationToken) =>
        MasterDataInsert.AddAsync(_context, entity, constraint => constraint == "IX_terceros_empresa_id_codigo"
            ? new MasterDataCodeAlreadyExistsException(MasterDataKind.Party, entity.Code)
            : null, cancellationToken);

    public Task<Party?> FindByPublicIdAsync(long companyId, Guid publicId, CancellationToken cancellationToken) =>
        _context.Parties.AsNoTracking().FirstOrDefaultAsync(p => p.CompanyId == companyId && p.PublicId == publicId, cancellationToken);

    public async Task<IReadOnlyList<Party>> FindManyByPublicIdAsync(long companyId, IReadOnlyCollection<Guid> publicIds, CancellationToken cancellationToken) =>
        await _context.Parties.AsNoTracking().Where(p => p.CompanyId == companyId && publicIds.Contains(p.PublicId)).ToListAsync(cancellationToken);

    public Task<Party?> FindForUpdateAsync(long companyId, Guid publicId, CancellationToken cancellationToken) =>
        _context.Parties.FirstOrDefaultAsync(p => p.CompanyId == companyId && p.PublicId == publicId, cancellationToken);

    public Task SaveAsync(CancellationToken cancellationToken) => _context.SaveChangesAsync(cancellationToken);

    public Task<int> CountDraftReferencesAsync(long companyId, long id, CancellationToken cancellationToken) =>
        _context.JournalEntries
            .Where(e => e.CompanyId == companyId && e.Status == JournalEntryStatus.Draft)
            .SelectMany(e => e.Lines)
            .CountAsync(l => l.PartyId == id, cancellationToken);

    public async Task<(IReadOnlyList<Party> Items, int TotalItems)> ListAsync(
        long companyId, bool? isActive, string? searchPattern, int page, int pageSize, CancellationToken cancellationToken)
    {
        var query = _context.Parties.AsNoTracking().Where(p => p.CompanyId == companyId);
        if (isActive is not null)
            query = query.Where(p => p.IsActive == isActive.Value);
        if (searchPattern is not null)
            query = query.Where(p => EF.Functions.ILike(p.Code, searchPattern, "\\")
                                     || EF.Functions.ILike(p.Name, searchPattern, "\\"));

        var totalItems = await query.CountAsync(cancellationToken);
        var items = await query.OrderBy(p => p.Code).Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(cancellationToken);

        return (items, totalItems);
    }
}
