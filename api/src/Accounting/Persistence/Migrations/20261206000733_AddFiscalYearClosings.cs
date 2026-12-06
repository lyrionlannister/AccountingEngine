using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Accounting.Persistence.Migrations
{
    /// <summary>
    /// Tabla de cierres de ejercicio (uno por empresa y año) y su referencia en el arco exclusivo de la auditoría.
    /// La tabla es de solo inserción: al rol de la aplicación se le quitan UPDATE y DELETE, igual que a la
    /// auditoría, porque un año cerrado no se edita.
    /// </summary>
    public partial class AddFiscalYearClosings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_auditoria_contable_una_referencia",
                table: "auditoria_contable");

            migrationBuilder.AddColumn<long>(
                name: "cierre_ejercicio_id",
                table: "auditoria_contable",
                type: "bigint",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "cierres_ejercicio",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    id_publico = table.Column<Guid>(type: "uuid", nullable: false, defaultValueSql: "uuidv7()"),
                    empresa_id = table.Column<long>(type: "bigint", nullable: false),
                    anio = table.Column<int>(type: "integer", nullable: false),
                    cuenta_utilidad_id = table.Column<long>(type: "bigint", nullable: false),
                    periodo_contable_id = table.Column<long>(type: "bigint", nullable: false),
                    cerrado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    cerrado_por = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_cierres_ejercicio", x => x.id);
                    table.CheckConstraint("ck_cierres_ejercicio_anio", "anio BETWEEN 1900 AND 9999");
                    table.ForeignKey(
                        name: "fk_cierres_ejercicio_cuenta_utilidad",
                        column: x => x.cuenta_utilidad_id,
                        principalTable: "cuentas",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_cierres_ejercicio_periodo_contable",
                        column: x => x.periodo_contable_id,
                        principalTable: "periodos_contables",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_auditoria_contable_cierre_ejercicio_id",
                table: "auditoria_contable",
                column: "cierre_ejercicio_id");

            migrationBuilder.AddCheckConstraint(
                name: "ck_auditoria_contable_una_referencia",
                table: "auditoria_contable",
                sql: "(CASE WHEN asiento_id IS NOT NULL THEN 1 ELSE 0 END) + (CASE WHEN periodo_contable_id IS NOT NULL THEN 1 ELSE 0 END) + (CASE WHEN solicitud_reapertura_id IS NOT NULL THEN 1 ELSE 0 END) + (CASE WHEN saldo_cuenta_id IS NOT NULL THEN 1 ELSE 0 END) + (CASE WHEN cuenta_id IS NOT NULL THEN 1 ELSE 0 END) + (CASE WHEN centro_costo_id IS NOT NULL THEN 1 ELSE 0 END) + (CASE WHEN tercero_id IS NOT NULL THEN 1 ELSE 0 END) + (CASE WHEN tipo_comprobante_id IS NOT NULL THEN 1 ELSE 0 END) + (CASE WHEN saldo_inicial_id IS NOT NULL THEN 1 ELSE 0 END) + (CASE WHEN cierre_ejercicio_id IS NOT NULL THEN 1 ELSE 0 END) = 1");

            migrationBuilder.CreateIndex(
                name: "IX_cierres_ejercicio_cuenta_utilidad_id",
                table: "cierres_ejercicio",
                column: "cuenta_utilidad_id");

            migrationBuilder.CreateIndex(
                name: "ix_cierres_ejercicio_empresa_anio",
                table: "cierres_ejercicio",
                columns: new[] { "empresa_id", "anio" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_cierres_ejercicio_id_publico",
                table: "cierres_ejercicio",
                column: "id_publico",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_cierres_ejercicio_periodo_contable_id",
                table: "cierres_ejercicio",
                column: "periodo_contable_id");

            migrationBuilder.AddForeignKey(
                name: "fk_auditoria_contable_cierre_ejercicio",
                table: "auditoria_contable",
                column: "cierre_ejercicio_id",
                principalTable: "cierres_ejercicio",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.Sql("REVOKE UPDATE, DELETE ON cierres_ejercicio FROM motor_contable_app;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_auditoria_contable_cierre_ejercicio",
                table: "auditoria_contable");

            migrationBuilder.DropTable(
                name: "cierres_ejercicio");

            migrationBuilder.DropIndex(
                name: "IX_auditoria_contable_cierre_ejercicio_id",
                table: "auditoria_contable");

            migrationBuilder.DropCheckConstraint(
                name: "ck_auditoria_contable_una_referencia",
                table: "auditoria_contable");

            migrationBuilder.DropColumn(
                name: "cierre_ejercicio_id",
                table: "auditoria_contable");

            migrationBuilder.AddCheckConstraint(
                name: "ck_auditoria_contable_una_referencia",
                table: "auditoria_contable",
                sql: "(CASE WHEN asiento_id IS NOT NULL THEN 1 ELSE 0 END) + (CASE WHEN periodo_contable_id IS NOT NULL THEN 1 ELSE 0 END) + (CASE WHEN solicitud_reapertura_id IS NOT NULL THEN 1 ELSE 0 END) + (CASE WHEN saldo_cuenta_id IS NOT NULL THEN 1 ELSE 0 END) + (CASE WHEN cuenta_id IS NOT NULL THEN 1 ELSE 0 END) + (CASE WHEN centro_costo_id IS NOT NULL THEN 1 ELSE 0 END) + (CASE WHEN tercero_id IS NOT NULL THEN 1 ELSE 0 END) + (CASE WHEN tipo_comprobante_id IS NOT NULL THEN 1 ELSE 0 END) + (CASE WHEN saldo_inicial_id IS NOT NULL THEN 1 ELSE 0 END) = 1");
        }
    }
}
