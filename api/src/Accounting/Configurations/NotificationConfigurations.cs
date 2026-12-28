using Accounting.Domain.Notifications;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Accounting.Configurations;

public sealed class ReminderConfiguration : IEntityTypeConfiguration<Reminder>
{
    public void Configure(EntityTypeBuilder<Reminder> b)
    {
        b.ToTable("recordatorios");
        b.HasKey(e => e.Id);
        b.Property(e => e.Id).HasColumnName("id").UseIdentityAlwaysColumn();
        b.Property(e => e.PublicId).HasColumnName("id_publico").HasDefaultValueSql("uuidv7()").ValueGeneratedOnAdd().IsRequired();
        b.Property(e => e.CompanyId).HasColumnName("empresa_id").IsRequired();
        b.Property(e => e.OwnerUserId).HasColumnName("usuario_dueno_id").IsRequired();
        b.Property(e => e.AssignedUserId).HasColumnName("usuario_asignado_id");
        b.Property(e => e.Title).HasColumnName("titulo").HasMaxLength(200).IsRequired();
        b.Property(e => e.Detail).HasColumnName("detalle").HasMaxLength(2000);
        b.Property(e => e.DueAtUtc).HasColumnName("vence_en_utc").IsRequired();
        b.Property(e => e.TimeZoneId).HasColumnName("zona_horaria").HasMaxLength(60).IsRequired();
        b.Property(e => e.Recurrence).HasColumnName("recurrencia").HasConversion<string>().HasMaxLength(20).IsRequired();
        b.Property(e => e.Status).HasColumnName("estado").HasConversion<string>().HasMaxLength(20).IsRequired();
        b.Property(e => e.Urgent).HasColumnName("urgente").IsRequired();
        b.Property(e => e.Source).HasColumnName("origen").HasConversion<string>().HasMaxLength(20).IsRequired();
        b.Property(e => e.SeriesId).HasColumnName("serie_id").IsRequired();
        b.Property(e => e.NotifiedAt).HasColumnName("avisado_en");
        b.Property(e => e.CompletedAt).HasColumnName("completado_en");
        b.Property(e => e.CreatedAt).HasColumnName("creado_en").IsRequired();
        b.Property(e => e.UpdatedAt).HasColumnName("actualizado_en").IsRequired();
        b.Ignore(e => e.RecipientUserId);
        b.HasIndex(e => e.PublicId).IsUnique();
        b.HasIndex(e => new { e.CompanyId, e.OwnerUserId, e.Status, e.DueAtUtc }).HasDatabaseName("IX_recordatorios_empresa_dueno_estado_vence");
        b.HasIndex(e => new { e.CompanyId, e.AssignedUserId, e.Status, e.DueAtUtc }).HasDatabaseName("IX_recordatorios_empresa_asignado_estado_vence");
        b.HasIndex(e => new { e.Status, e.DueAtUtc }).HasDatabaseName("IX_recordatorios_estado_vence");
        b.HasIndex(e => new { e.CompanyId, e.SeriesId, e.DueAtUtc }).IsUnique().HasDatabaseName("IX_recordatorios_empresa_serie_vence");
    }
}

public sealed class UserNotificationConfiguration : IEntityTypeConfiguration<UserNotification>
{
    public void Configure(EntityTypeBuilder<UserNotification> b)
    {
        b.ToTable("notificaciones");
        b.HasKey(e => e.Id);
        b.Property(e => e.Id).HasColumnName("id").UseIdentityAlwaysColumn();
        b.Property(e => e.PublicId).HasColumnName("id_publico").HasDefaultValueSql("uuidv7()").ValueGeneratedOnAdd().IsRequired();
        b.Property(e => e.CompanyId).HasColumnName("empresa_id").IsRequired();
        b.Property(e => e.UserId).HasColumnName("usuario_id").IsRequired();
        b.Property(e => e.Kind).HasColumnName("tipo").HasConversion<string>().HasMaxLength(30).IsRequired();
        b.Property(e => e.Title).HasColumnName("titulo").HasMaxLength(200).IsRequired();
        b.Property(e => e.Body).HasColumnName("cuerpo").HasMaxLength(2000);
        b.Property(e => e.Link).HasColumnName("enlace").HasMaxLength(300);
        b.Property(e => e.DedupeKey).HasColumnName("clave_deduplicacion").HasMaxLength(200).IsRequired();
        b.Property(e => e.IsRead).HasColumnName("leida").IsRequired();
        b.Property(e => e.CreatedAt).HasColumnName("creada_en").IsRequired();
        b.Property(e => e.ReadAt).HasColumnName("leida_en");
        b.HasIndex(e => e.PublicId).IsUnique();
        b.HasIndex(e => new { e.CompanyId, e.UserId, e.DedupeKey }).IsUnique().HasDatabaseName("IX_notificaciones_empresa_usuario_clave");
        b.HasIndex(e => new { e.CompanyId, e.UserId, e.IsRead, e.CreatedAt }).HasDatabaseName("IX_notificaciones_empresa_usuario_leida_creada");
    }
}

public sealed class NotificationPreferenceConfiguration : IEntityTypeConfiguration<NotificationPreference>
{
    public void Configure(EntityTypeBuilder<NotificationPreference> b)
    {
        b.ToTable("preferencias_notificacion");
        b.HasKey(e => e.Id);
        b.Property(e => e.Id).HasColumnName("id").UseIdentityAlwaysColumn();
        b.Property(e => e.CompanyId).HasColumnName("empresa_id").IsRequired();
        b.Property(e => e.UserId).HasColumnName("usuario_id").IsRequired();
        b.Property(e => e.TimeZoneId).HasColumnName("zona_horaria").HasMaxLength(60).IsRequired();
        b.Property(e => e.QuietFrom).HasColumnName("silencio_desde");
        b.Property(e => e.QuietUntil).HasColumnName("silencio_hasta");
        b.Property(e => e.RemindersEnabled).HasColumnName("recordatorios_activos").IsRequired();
        b.Property(e => e.SystemEnabled).HasColumnName("sistema_activo").IsRequired();
        b.Property(e => e.UpdatedAt).HasColumnName("actualizada_en").IsRequired();
        b.HasIndex(e => new { e.CompanyId, e.UserId }).IsUnique().HasDatabaseName("IX_preferencias_empresa_usuario");
    }
}
