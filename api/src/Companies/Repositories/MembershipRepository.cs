using System.Data.Common;
using Companies.Domain;
using Companies.Domain.Enums;
using Companies.Persistence;
using Companies.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;

namespace Companies.Repositories;

public sealed class MembershipRepository : IMembershipRepository
{
    private readonly CompaniesDbContext _context;

    public MembershipRepository(CompaniesDbContext context) => _context = context;

    public Task<Membership?> FindActiveAsync(long userId, long companyId, CancellationToken cancellationToken) =>
        _context.Memberships.FirstOrDefaultAsync(
            m => m.UserId == userId && m.CompanyId == companyId && m.IsActive, cancellationToken);

    public async Task<IReadOnlyList<Membership>> ListActiveByUserAsync(long userId, CancellationToken cancellationToken) =>
        await _context.Memberships.Where(m => m.UserId == userId && m.IsActive).ToListAsync(cancellationToken);

    public Task<Membership?> FindByUserAndCompanyAsync(long userId, long companyId, CancellationToken cancellationToken) =>
        _context.Memberships.FirstOrDefaultAsync(m => m.UserId == userId && m.CompanyId == companyId, cancellationToken);

    public async Task AddAsync(Membership membership, CancellationToken cancellationToken)
    {
        _context.Memberships.Add(membership);
        await _context.SaveChangesAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<Membership>> ListByUserAsync(long userId, CancellationToken cancellationToken) =>
        await _context.Memberships.Where(m => m.UserId == userId).ToListAsync(cancellationToken);

    public async Task SaveAsync(Membership membership, CancellationToken cancellationToken)
    {
        _context.Memberships.Update(membership);
        await _context.SaveChangesAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<Membership>> ListActiveByCompanyAsync(long companyId, CancellationToken cancellationToken) =>
        await _context.Memberships.AsNoTracking()
            .Where(m => m.CompanyId == companyId && m.IsActive)
            .OrderBy(m => m.GrantedAt).ThenBy(m => m.Id)
            .ToListAsync(cancellationToken);

    public async Task SaveAsync(
        Membership membership,
        Func<DbConnection, DbTransaction, CancellationToken, Task> beforeCommit,
        CancellationToken cancellationToken)
    {
        await using var transaction = await _context.Database.BeginTransactionAsync(cancellationToken);

        if (membership.Id == 0)
            _context.Memberships.Add(membership);

        try
        {
            await _context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.UniqueViolation,
            ConstraintName: "IX_membresias_usuario_id_empresa_id"
        })
        {
            throw new MembershipAlreadyExistsException(membership.UserId, membership.CompanyId);
        }

        await beforeCommit(_context.Database.GetDbConnection(), transaction.GetDbTransaction(), cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task<Membership> ChangeUnderCompanyLockAsync(
        long companyId,
        Guid membershipPublicId,
        Action<Membership, int> change,
        Func<DbConnection, DbTransaction, Membership, CancellationToken, Task> beforeCommit,
        CancellationToken cancellationToken)
    {
        await using var transaction = await _context.Database.BeginTransactionAsync(cancellationToken);

        // Serializa los cambios de miembros de la empresa: el conteo de admins de abajo no cambia hasta el commit.
        await _context.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT 1 FROM empresas WHERE id = {companyId} FOR UPDATE", cancellationToken);

        var membership = await _context.Memberships.FirstOrDefaultAsync(
                m => m.CompanyId == companyId && m.PublicId == membershipPublicId && m.IsActive, cancellationToken)
            ?? throw new CompanyMemberNotFoundException(membershipPublicId, companyId);

        var activeAdmins = await _context.Memberships.CountAsync(
            m => m.CompanyId == companyId && m.IsActive && m.Role == CompanyMembershipRole.Admin, cancellationToken);

        change(membership, activeAdmins);
        await _context.SaveChangesAsync(cancellationToken);

        await beforeCommit(_context.Database.GetDbConnection(), transaction.GetDbTransaction(), membership, cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return membership;
    }
}
