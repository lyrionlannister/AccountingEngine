using Companies.Domain;
using Companies.Persistence;
using Companies.Services;
using Microsoft.EntityFrameworkCore;

namespace Companies.Repositories;

public sealed class CompanyRepository : ICompanyRepository
{
    private readonly CompaniesDbContext _context;

    public CompanyRepository(CompaniesDbContext context) => _context = context;

    public Task<Company?> FindByIdAsync(long id, CancellationToken cancellationToken) =>
        _context.Companies.FirstOrDefaultAsync(c => c.Id == id, cancellationToken);

    public Task<Company?> FindByPublicIdAsync(Guid publicId, CancellationToken cancellationToken) =>
        _context.Companies.AsNoTracking().FirstOrDefaultAsync(c => c.PublicId == publicId, cancellationToken);

    public async Task<IReadOnlyList<Company>> FindByIdsAsync(IReadOnlyCollection<long> ids, CancellationToken cancellationToken) =>
        await _context.Companies.AsNoTracking().Where(c => ids.Contains(c.Id)).ToListAsync(cancellationToken);

    public async Task SaveAsync(Company company, CancellationToken cancellationToken)
    {
        _context.Companies.Update(company);
        await _context.SaveChangesAsync(cancellationToken);
    }

    public async Task<(Company Company, Membership Membership)> AddWithMembershipAsync(
        Company company, Func<long, Membership> createMembership, CancellationToken cancellationToken)
    {
        await using var transaction = await _context.Database.BeginTransactionAsync(cancellationToken);

        _context.Companies.Add(company);
        await _context.SaveChangesAsync(cancellationToken);

        var membership = createMembership(company.Id);
        _context.Memberships.Add(membership);
        await _context.SaveChangesAsync(cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return (company, membership);
    }
}
