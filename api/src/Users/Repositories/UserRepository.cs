using Microsoft.EntityFrameworkCore;
using Npgsql;
using Users.Domain;
using Users.Persistence;
using Users.Services;

namespace Users.Repositories;

public sealed class UserRepository : IUserRepository
{
    private readonly UsersDbContext _context;

    public UserRepository(UsersDbContext context) => _context = context;

    public Task<User?> FindByIdAsync(long id, CancellationToken cancellationToken) =>
        _context.Users.FirstOrDefaultAsync(u => u.Id == id, cancellationToken);

    public Task<User?> FindByPublicIdAsync(Guid publicId, CancellationToken cancellationToken) =>
        _context.Users.AsNoTracking().FirstOrDefaultAsync(u => u.PublicId == publicId, cancellationToken);

    public async Task<IReadOnlyList<User>> FindManyByIdAsync(IReadOnlyCollection<long> ids, CancellationToken cancellationToken) =>
        await _context.Users.AsNoTracking().Where(u => ids.Contains(u.Id)).ToListAsync(cancellationToken);

    public Task<User?> FindByEmailAsync(string email, CancellationToken cancellationToken) =>
        _context.Users.FirstOrDefaultAsync(u => u.Email == email.Trim().ToLowerInvariant(), cancellationToken);

    public Task<bool> ExistsByEmailAsync(string email, CancellationToken cancellationToken) =>
        _context.Users.AnyAsync(u => u.Email == email.Trim().ToLowerInvariant(), cancellationToken);

    public async Task AddAsync(User user, CancellationToken cancellationToken)
    {
        _context.Users.Add(user);

        try
        {
            await _context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.UniqueViolation,
            ConstraintName: "ix_usuarios_correo_normalizado"
        })
        {
            throw new DuplicateEmailException(user.Email);
        }
    }

    public async Task UpdateAsync(User user, CancellationToken cancellationToken)
    {
        _context.Users.Update(user);
        await _context.SaveChangesAsync(cancellationToken);
    }

    public async Task AddSecurityTokenAsync(UserSecurityToken token, CancellationToken cancellationToken)
    {
        _context.SecurityTokens.Add(token);
        await _context.SaveChangesAsync(cancellationToken);
    }

    public Task<UserSecurityToken?> FindSecurityTokenByHashAsync(string tokenHash, CancellationToken cancellationToken) =>
        _context.SecurityTokens.FirstOrDefaultAsync(t => t.TokenHash == tokenHash, cancellationToken);

    public async Task InvalidateSecurityTokensAsync(
        long userId, string purpose, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var pending = await _context.SecurityTokens
            .Where(t => t.UserId == userId && t.Purpose == purpose && t.UsedAt == null)
            .ToListAsync(cancellationToken);

        foreach (var token in pending)
            token.MarkUsed(now);

        await _context.SaveChangesAsync(cancellationToken);
    }

    public async Task SaveSecurityTokenAsync(UserSecurityToken token, CancellationToken cancellationToken)
    {
        _context.SecurityTokens.Update(token);
        await _context.SaveChangesAsync(cancellationToken);
    }

    public async Task ReplaceRecoveryCodesAsync(
        long userId, IReadOnlyList<UserRecoveryCode> codes, CancellationToken cancellationToken)
    {
        var existing = await _context.RecoveryCodes
            .Where(c => c.UserId == userId)
            .ToListAsync(cancellationToken);
        _context.RecoveryCodes.RemoveRange(existing);
        _context.RecoveryCodes.AddRange(codes);
        await _context.SaveChangesAsync(cancellationToken);
    }

    public Task<UserRecoveryCode?> FindUnusedRecoveryCodeAsync(
        long userId, string codeHash, CancellationToken cancellationToken) =>
        _context.RecoveryCodes.FirstOrDefaultAsync(
            c => c.UserId == userId && c.CodeHash == codeHash && c.UsedAt == null, cancellationToken);

    public async Task SaveRecoveryCodeAsync(UserRecoveryCode code, CancellationToken cancellationToken)
    {
        _context.RecoveryCodes.Update(code);
        await _context.SaveChangesAsync(cancellationToken);
    }
}
