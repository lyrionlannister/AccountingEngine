using Auth.Domain;
using Auth.Models;
using Microsoft.EntityFrameworkCore;

namespace Auth.Persistence;

public sealed class AuthDbContext : DbContext
{
    public AuthDbContext(DbContextOptions<AuthDbContext> options) : base(options)
    {
    }

    public DbSet<UserSession> Sessions => Set<UserSession>();

    public DbSet<RevokedSession> RevokedSessions => Set<RevokedSession>();

    public DbSet<SystemAuditRecord> SystemAudit => Set<SystemAuditRecord>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AuthDbContext).Assembly);
    }
}
