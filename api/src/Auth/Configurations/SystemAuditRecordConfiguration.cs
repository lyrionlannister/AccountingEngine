using Auth.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Auth.Configurations;

// Sin FKs hacia usuarios/empresas: son tablas de otros módulos con sus propias migraciones (mismo criterio que
// membresias.usuario_id y sesiones_usuario.usuario_id). Los correos se guardan como foto del momento del evento.
public sealed class SystemAuditRecordConfiguration : IEntityTypeConfiguration<SystemAuditRecord>
{
    public void Configure(EntityTypeBuilder<SystemAuditRecord> builder)
    {
        builder.ToTable("auditoria_sistema");

        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).HasColumnName("id").UseIdentityAlwaysColumn();

        builder.Property(e => e.PublicId)
            .HasColumnName("id_publico")
            .HasDefaultValueSql("uuidv7()")
            .ValueGeneratedOnAdd()
            .IsRequired();

        builder.Property(e => e.Type).HasColumnName("tipo").HasConversion<string>().HasMaxLength(40).IsRequired();
        builder.Property(e => e.OccurredAt).HasColumnName("ocurrido_en").IsRequired();
        builder.Property(e => e.ActorUserId).HasColumnName("actor_usuario_id");
        builder.Property(e => e.ActorEmail).HasColumnName("actor_correo").HasMaxLength(320);
        builder.Property(e => e.SubjectUserId).HasColumnName("usuario_afectado_id");
        builder.Property(e => e.SubjectEmail).HasColumnName("usuario_afectado_correo").HasMaxLength(320);
        builder.Property(e => e.CompanyId).HasColumnName("empresa_id");
        builder.Property(e => e.Ip).HasColumnName("ip").HasMaxLength(45);
        builder.Property(e => e.DetailJson).HasColumnName("detalle").HasColumnType("jsonb");

        builder.HasIndex(e => e.PublicId).IsUnique();
        builder.HasIndex(e => new { e.CompanyId, e.OccurredAt }).HasDatabaseName("ix_auditoria_sistema_empresa_fecha");
        builder.HasIndex(e => new { e.ActorUserId, e.OccurredAt }).HasDatabaseName("ix_auditoria_sistema_actor_fecha");
        builder.HasIndex(e => new { e.SubjectUserId, e.OccurredAt }).HasDatabaseName("ix_auditoria_sistema_afectado_fecha");
        builder.HasIndex(e => e.OccurredAt).HasDatabaseName("ix_auditoria_sistema_fecha");
    }
}
