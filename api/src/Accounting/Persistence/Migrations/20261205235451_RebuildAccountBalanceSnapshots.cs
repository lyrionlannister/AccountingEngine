using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Accounting.Persistence.Migrations
{
    /// <summary>
    /// Reconstruye todos los saldos por cuenta y período desde las líneas de asientos contabilizados. Antes, el saldo
    /// solo se actualizaba si el cliente llamaba al recálculo después de contabilizar, así que pudo quedar alguno
    /// desactualizado. El saldo inicial de cada período se calcula desde estos saldos, por eso se corrigen todos
    /// antes de usarlos. Es idempotente: solo toca los saldos que no coinciden con las líneas.
    /// </summary>
    public partial class RebuildAccountBalanceSnapshots : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                INSERT INTO saldos_cuenta (empresa_id, periodo_contable_id, cuenta_id, total_debito, total_credito, calculado_en)
                SELECT a.empresa_id, a.periodo_contable_id, l.cuenta_id, SUM(l.monto_debito), SUM(l.monto_credito), now()
                FROM lineas_asiento l
                JOIN asientos_contables a ON a.id = l.asiento_contable_id
                WHERE a.estado = 'posted'
                GROUP BY a.empresa_id, a.periodo_contable_id, l.cuenta_id
                ON CONFLICT (empresa_id, periodo_contable_id, cuenta_id) DO UPDATE
                    SET total_debito = EXCLUDED.total_debito,
                        total_credito = EXCLUDED.total_credito,
                        calculado_en = EXCLUDED.calculado_en
                    WHERE saldos_cuenta.total_debito <> EXCLUDED.total_debito
                       OR saldos_cuenta.total_credito <> EXCLUDED.total_credito;

                UPDATE saldos_cuenta s
                SET total_debito = 0, total_credito = 0, calculado_en = now()
                WHERE (s.total_debito <> 0 OR s.total_credito <> 0)
                  AND NOT EXISTS (
                      SELECT 1
                      FROM lineas_asiento l
                      JOIN asientos_contables a ON a.id = l.asiento_contable_id
                      WHERE a.estado = 'posted'
                        AND a.empresa_id = s.empresa_id
                        AND a.periodo_contable_id = s.periodo_contable_id
                        AND l.cuenta_id = s.cuenta_id);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Sin vuelta atrás: los saldos anteriores eran incorrectos y no hay nada que restaurar.
        }
    }
}
