using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Accounting.Persistence.Migrations
{
    /// <summary>
    /// Moneda base única por empresa (MX → MXN, CO → COP): el snapshot de saldo lleva su moneda. Las filas
    /// legadas se rellenan cuando sus líneas contabilizadas usan una sola moneda; si mezclan monedas o no tienen
    /// líneas, <c>moneda_id</c> queda nulo y la fila no entra en la balanza hasta recalcularla (el recálculo la
    /// deja en moneda base). No se asume la tabla <c>empresas</c>: este set de migraciones corre sin el de
    /// Companies en las pruebas de Accounting.
    /// </summary>
    public partial class AddCurrencyToAccountBalanceSnapshot : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "moneda_id",
                table: "saldos_cuenta",
                type: "bigint",
                nullable: true);

            migrationBuilder.Sql(
                """
                UPDATE saldos_cuenta s
                SET moneda_id = monedas.moneda_id
                FROM (
                    SELECT a.empresa_id, a.periodo_contable_id, l.cuenta_id,
                           MIN(l.moneda_id) AS moneda_id
                    FROM asientos_contables a
                    JOIN lineas_asiento l ON l.asiento_contable_id = a.id
                    WHERE a.estado = 'posted'
                    GROUP BY a.empresa_id, a.periodo_contable_id, l.cuenta_id
                    HAVING COUNT(DISTINCT l.moneda_id) = 1
                ) monedas
                WHERE monedas.empresa_id = s.empresa_id
                  AND monedas.periodo_contable_id = s.periodo_contable_id
                  AND monedas.cuenta_id = s.cuenta_id;
                """);

            migrationBuilder.CreateIndex(
                name: "IX_saldos_cuenta_moneda_id",
                table: "saldos_cuenta",
                column: "moneda_id");

            migrationBuilder.AddForeignKey(
                name: "fk_saldos_cuenta_moneda",
                table: "saldos_cuenta",
                column: "moneda_id",
                principalTable: "monedas",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_saldos_cuenta_moneda",
                table: "saldos_cuenta");

            migrationBuilder.DropIndex(
                name: "IX_saldos_cuenta_moneda_id",
                table: "saldos_cuenta");

            migrationBuilder.DropColumn(
                name: "moneda_id",
                table: "saldos_cuenta");
        }
    }
}
