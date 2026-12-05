using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Accounting.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddMasterDataAuditReferences : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_auditoria_contable_una_referencia",
                table: "auditoria_contable");

            migrationBuilder.AddColumn<long>(
                name: "centro_costo_id",
                table: "auditoria_contable",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "cuenta_id",
                table: "auditoria_contable",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "saldo_inicial_id",
                table: "auditoria_contable",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "tercero_id",
                table: "auditoria_contable",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "tipo_comprobante_id",
                table: "auditoria_contable",
                type: "bigint",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_auditoria_contable_centro_costo_id",
                table: "auditoria_contable",
                column: "centro_costo_id");

            migrationBuilder.CreateIndex(
                name: "IX_auditoria_contable_cuenta_id",
                table: "auditoria_contable",
                column: "cuenta_id");

            migrationBuilder.CreateIndex(
                name: "IX_auditoria_contable_saldo_inicial_id",
                table: "auditoria_contable",
                column: "saldo_inicial_id");

            migrationBuilder.CreateIndex(
                name: "IX_auditoria_contable_tercero_id",
                table: "auditoria_contable",
                column: "tercero_id");

            migrationBuilder.CreateIndex(
                name: "IX_auditoria_contable_tipo_comprobante_id",
                table: "auditoria_contable",
                column: "tipo_comprobante_id");

            migrationBuilder.AddCheckConstraint(
                name: "ck_auditoria_contable_una_referencia",
                table: "auditoria_contable",
                sql: "(CASE WHEN asiento_id IS NOT NULL THEN 1 ELSE 0 END) + (CASE WHEN periodo_contable_id IS NOT NULL THEN 1 ELSE 0 END) + (CASE WHEN solicitud_reapertura_id IS NOT NULL THEN 1 ELSE 0 END) + (CASE WHEN saldo_cuenta_id IS NOT NULL THEN 1 ELSE 0 END) + (CASE WHEN cuenta_id IS NOT NULL THEN 1 ELSE 0 END) + (CASE WHEN centro_costo_id IS NOT NULL THEN 1 ELSE 0 END) + (CASE WHEN tercero_id IS NOT NULL THEN 1 ELSE 0 END) + (CASE WHEN tipo_comprobante_id IS NOT NULL THEN 1 ELSE 0 END) + (CASE WHEN saldo_inicial_id IS NOT NULL THEN 1 ELSE 0 END) = 1");

            migrationBuilder.AddForeignKey(
                name: "fk_auditoria_contable_centro_costo",
                table: "auditoria_contable",
                column: "centro_costo_id",
                principalTable: "centros_costo",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_auditoria_contable_cuenta",
                table: "auditoria_contable",
                column: "cuenta_id",
                principalTable: "cuentas",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_auditoria_contable_saldo_inicial",
                table: "auditoria_contable",
                column: "saldo_inicial_id",
                principalTable: "saldos_iniciales",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_auditoria_contable_tercero",
                table: "auditoria_contable",
                column: "tercero_id",
                principalTable: "terceros",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_auditoria_contable_tipo_comprobante",
                table: "auditoria_contable",
                column: "tipo_comprobante_id",
                principalTable: "tipos_comprobante",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_auditoria_contable_centro_costo",
                table: "auditoria_contable");

            migrationBuilder.DropForeignKey(
                name: "fk_auditoria_contable_cuenta",
                table: "auditoria_contable");

            migrationBuilder.DropForeignKey(
                name: "fk_auditoria_contable_saldo_inicial",
                table: "auditoria_contable");

            migrationBuilder.DropForeignKey(
                name: "fk_auditoria_contable_tercero",
                table: "auditoria_contable");

            migrationBuilder.DropForeignKey(
                name: "fk_auditoria_contable_tipo_comprobante",
                table: "auditoria_contable");

            migrationBuilder.DropIndex(
                name: "IX_auditoria_contable_centro_costo_id",
                table: "auditoria_contable");

            migrationBuilder.DropIndex(
                name: "IX_auditoria_contable_cuenta_id",
                table: "auditoria_contable");

            migrationBuilder.DropIndex(
                name: "IX_auditoria_contable_saldo_inicial_id",
                table: "auditoria_contable");

            migrationBuilder.DropIndex(
                name: "IX_auditoria_contable_tercero_id",
                table: "auditoria_contable");

            migrationBuilder.DropIndex(
                name: "IX_auditoria_contable_tipo_comprobante_id",
                table: "auditoria_contable");

            migrationBuilder.DropCheckConstraint(
                name: "ck_auditoria_contable_una_referencia",
                table: "auditoria_contable");

            migrationBuilder.DropColumn(
                name: "centro_costo_id",
                table: "auditoria_contable");

            migrationBuilder.DropColumn(
                name: "cuenta_id",
                table: "auditoria_contable");

            migrationBuilder.DropColumn(
                name: "saldo_inicial_id",
                table: "auditoria_contable");

            migrationBuilder.DropColumn(
                name: "tercero_id",
                table: "auditoria_contable");

            migrationBuilder.DropColumn(
                name: "tipo_comprobante_id",
                table: "auditoria_contable");

            migrationBuilder.AddCheckConstraint(
                name: "ck_auditoria_contable_una_referencia",
                table: "auditoria_contable",
                sql: "(CASE WHEN asiento_id IS NOT NULL THEN 1 ELSE 0 END) + (CASE WHEN periodo_contable_id IS NOT NULL THEN 1 ELSE 0 END) + (CASE WHEN solicitud_reapertura_id IS NOT NULL THEN 1 ELSE 0 END) + (CASE WHEN saldo_cuenta_id IS NOT NULL THEN 1 ELSE 0 END) = 1");
        }
    }
}
