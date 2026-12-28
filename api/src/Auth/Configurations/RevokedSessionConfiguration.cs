using Auth.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Auth.Configurations;

public sealed class RevokedSessionConfiguration : IEntityTypeConfiguration<RevokedSession>
{
    public void Configure(EntityTypeBuilder<RevokedSession> builder)
    {
        builder.ToTable("sesiones_revocadas");

        builder.HasKey(e => e.SessionId);
        builder.Property(e => e.SessionId).HasColumnName("sesion_id");
        builder.Property(e => e.UserId).HasColumnName("usuario_id").IsRequired();
        builder.Property(e => e.RevokedAt).HasColumnName("revocada_en").IsRequired();

        builder.HasIndex(e => e.UserId);
    }
}
