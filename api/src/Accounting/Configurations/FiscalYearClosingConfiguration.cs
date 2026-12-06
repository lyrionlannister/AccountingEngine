using Accounting.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Accounting.Configurations;

public sealed class FiscalYearClosingConfiguration : IEntityTypeConfiguration<FiscalYearClosing>
{
    public void Configure(EntityTypeBuilder<FiscalYearClosing> builder)
    {
        builder.ToTable("cierres_ejercicio", t =>
            t.HasCheckConstraint("ck_cierres_ejercicio_anio", "anio BETWEEN 1900 AND 9999"));

        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).HasColumnName("id").UseIdentityAlwaysColumn();

        builder.Property(e => e.PublicId)
            .HasColumnName("id_publico")
            .HasDefaultValueSql("uuidv7()")
            .ValueGeneratedOnAdd()
            .IsRequired();

        builder.Property(e => e.CompanyId).HasColumnName("empresa_id").IsRequired();
        builder.Property(e => e.Year).HasColumnName("anio").IsRequired();
        builder.Property(e => e.RetainedEarningsAccountId).HasColumnName("cuenta_utilidad_id").IsRequired();
        builder.Property(e => e.AccountingPeriodId).HasColumnName("periodo_contable_id").IsRequired();
        builder.Property(e => e.ClosedAt).HasColumnName("cerrado_en").IsRequired();
        builder.Property(e => e.ClosedBy).HasColumnName("cerrado_por").HasMaxLength(100).IsRequired();

        builder.HasOne<Account>()
            .WithMany()
            .HasForeignKey(e => e.RetainedEarningsAccountId)
            .HasConstraintName("fk_cierres_ejercicio_cuenta_utilidad")
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<AccountingPeriod>()
            .WithMany()
            .HasForeignKey(e => e.AccountingPeriodId)
            .HasConstraintName("fk_cierres_ejercicio_periodo_contable")
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(e => e.PublicId).IsUnique();
        // Un solo cierre por empresa y año, también bajo cierres concurrentes.
        builder.HasIndex(e => new { e.CompanyId, e.Year }).IsUnique().HasDatabaseName("ix_cierres_ejercicio_empresa_anio");
    }
}
