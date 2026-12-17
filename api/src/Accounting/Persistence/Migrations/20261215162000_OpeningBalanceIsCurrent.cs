using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Accounting.Persistence.Migrations
{
    /// <summary>
    /// Apertura corregible antes de contabilizar: cada saldo inicial lleva si es el vigente. Al corregir, las
    /// filas anteriores quedan no vigentes (no se borran: la auditoría las referencia) y el índice único pasa a
    /// ser filtrado sobre las vigentes.
    /// </summary>
    public partial class OpeningBalanceIsCurrent : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_saldos_iniciales_empresa_id_periodo_contable_id_cuenta_id",
                table: "saldos_iniciales");

            migrationBuilder.AddColumn<bool>(
                name: "vigente",
                table: "saldos_iniciales",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.CreateIndex(
                name: "ix_saldos_iniciales_vigentes_empresa_periodo_cuenta",
                table: "saldos_iniciales",
                columns: new[] { "empresa_id", "periodo_contable_id", "cuenta_id" },
                unique: true,
                filter: "vigente");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Solo vuelve el índice único total si no hay correcciones: con filas no vigentes duplicadas por
            // cuenta, la creación del índice falla y hay que resolver esas filas antes de bajar.
            migrationBuilder.DropIndex(
                name: "ix_saldos_iniciales_vigentes_empresa_periodo_cuenta",
                table: "saldos_iniciales");

            migrationBuilder.DropColumn(
                name: "vigente",
                table: "saldos_iniciales");

            migrationBuilder.CreateIndex(
                name: "IX_saldos_iniciales_empresa_id_periodo_contable_id_cuenta_id",
                table: "saldos_iniciales",
                columns: new[] { "empresa_id", "periodo_contable_id", "cuenta_id" },
                unique: true);
        }
    }
}
