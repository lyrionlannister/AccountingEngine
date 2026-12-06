using Accounting.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Accounting.Configurations;

public sealed class AuditTrailEntryConfiguration : IEntityTypeConfiguration<AuditTrailEntry>
{
    public void Configure(EntityTypeBuilder<AuditTrailEntry> builder)
    {
        builder.ToTable("auditoria_contable", t =>
            t.HasCheckConstraint(
                "ck_auditoria_contable_una_referencia",
                "(CASE WHEN asiento_id IS NOT NULL THEN 1 ELSE 0 END) + "
                + "(CASE WHEN periodo_contable_id IS NOT NULL THEN 1 ELSE 0 END) + "
                + "(CASE WHEN solicitud_reapertura_id IS NOT NULL THEN 1 ELSE 0 END) + "
                + "(CASE WHEN saldo_cuenta_id IS NOT NULL THEN 1 ELSE 0 END) + "
                + "(CASE WHEN cuenta_id IS NOT NULL THEN 1 ELSE 0 END) + "
                + "(CASE WHEN centro_costo_id IS NOT NULL THEN 1 ELSE 0 END) + "
                + "(CASE WHEN tercero_id IS NOT NULL THEN 1 ELSE 0 END) + "
                + "(CASE WHEN tipo_comprobante_id IS NOT NULL THEN 1 ELSE 0 END) + "
                + "(CASE WHEN saldo_inicial_id IS NOT NULL THEN 1 ELSE 0 END) + "
                + "(CASE WHEN cierre_ejercicio_id IS NOT NULL THEN 1 ELSE 0 END) = 1"));

        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).HasColumnName("id").UseIdentityAlwaysColumn();

        builder.Property(e => e.PublicId)
            .HasColumnName("id_publico")
            .HasDefaultValueSql("uuidv7()")
            .ValueGeneratedOnAdd()
            .IsRequired();

        builder.Property(e => e.CompanyId).HasColumnName("empresa_id").IsRequired();
        builder.Property(e => e.Operation).HasColumnName("operacion").HasConversion<string>().HasMaxLength(40).IsRequired();
        builder.Property(e => e.Actor).HasColumnName("actor").HasMaxLength(100).IsRequired();
        builder.Property(e => e.OccurredAt).HasColumnName("ocurrido_en").IsRequired();
        builder.Property(e => e.JournalEntryId).HasColumnName("asiento_id");
        builder.Property(e => e.AccountingPeriodId).HasColumnName("periodo_contable_id");
        builder.Property(e => e.PeriodReopenRequestId).HasColumnName("solicitud_reapertura_id");
        builder.Property(e => e.AccountBalanceSnapshotId).HasColumnName("saldo_cuenta_id");
        builder.Property(e => e.AccountId).HasColumnName("cuenta_id");
        builder.Property(e => e.CostCenterId).HasColumnName("centro_costo_id");
        builder.Property(e => e.PartyId).HasColumnName("tercero_id");
        builder.Property(e => e.VoucherTypeId).HasColumnName("tipo_comprobante_id");
        builder.Property(e => e.OpeningBalanceId).HasColumnName("saldo_inicial_id");
        builder.Property(e => e.FiscalYearClosingId).HasColumnName("cierre_ejercicio_id");
        builder.Property(e => e.Notes).HasColumnName("notas").HasMaxLength(1000);

        builder.HasOne(e => e.JournalEntry)
            .WithMany()
            .HasForeignKey(e => e.JournalEntryId)
            .HasConstraintName("fk_auditoria_contable_asiento")
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(e => e.AccountingPeriod)
            .WithMany()
            .HasForeignKey(e => e.AccountingPeriodId)
            .HasConstraintName("fk_auditoria_contable_periodo_contable")
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(e => e.PeriodReopenRequest)
            .WithMany()
            .HasForeignKey(e => e.PeriodReopenRequestId)
            .HasConstraintName("fk_auditoria_contable_solicitud_reapertura")
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(e => e.AccountBalanceSnapshot)
            .WithMany()
            .HasForeignKey(e => e.AccountBalanceSnapshotId)
            .HasConstraintName("fk_auditoria_contable_saldo_cuenta")
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(e => e.Account)
            .WithMany()
            .HasForeignKey(e => e.AccountId)
            .HasConstraintName("fk_auditoria_contable_cuenta")
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(e => e.CostCenter)
            .WithMany()
            .HasForeignKey(e => e.CostCenterId)
            .HasConstraintName("fk_auditoria_contable_centro_costo")
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(e => e.Party)
            .WithMany()
            .HasForeignKey(e => e.PartyId)
            .HasConstraintName("fk_auditoria_contable_tercero")
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(e => e.VoucherType)
            .WithMany()
            .HasForeignKey(e => e.VoucherTypeId)
            .HasConstraintName("fk_auditoria_contable_tipo_comprobante")
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(e => e.OpeningBalance)
            .WithMany()
            .HasForeignKey(e => e.OpeningBalanceId)
            .HasConstraintName("fk_auditoria_contable_saldo_inicial")
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(e => e.FiscalYearClosing)
            .WithMany()
            .HasForeignKey(e => e.FiscalYearClosingId)
            .HasConstraintName("fk_auditoria_contable_cierre_ejercicio")
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(e => e.PublicId).IsUnique();
        builder.HasIndex(e => new { e.CompanyId, e.OccurredAt }).HasDatabaseName("ix_auditoria_contable_empresa_fecha");
    }
}
