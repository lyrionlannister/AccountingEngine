using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Accounting.Persistence.Migrations
{
    /// <summary>
    /// Catálogo inicial de monedas (decisión D-05, opción b: el catálogo global se carga con una migración
    /// versionada, no por API). Monedas de los primeros mercados y USD, con los decimales de ISO 4217.
    /// Es idempotente: una moneda ya cargada a mano no se duplica ni se modifica.
    /// </summary>
    public partial class SeedInitialCurrencies : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                INSERT INTO monedas (codigo, nombre, decimales, activo) VALUES
                    ('MXN', 'Peso mexicano', 2, true),
                    ('COP', 'Peso colombiano', 2, true),
                    ('USD', 'Dólar estadounidense', 2, true)
                ON CONFLICT (codigo) DO NOTHING;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Solo se quitan las monedas que nada referencia: borrar una moneda usada en asientos, saldos
            // iniciales o tipos de cambio rompería datos contables.
            migrationBuilder.Sql(
                """
                DELETE FROM monedas m
                WHERE m.codigo IN ('MXN', 'COP', 'USD')
                  AND NOT EXISTS (SELECT 1 FROM lineas_asiento l WHERE l.moneda_id = m.id)
                  AND NOT EXISTS (SELECT 1 FROM saldos_iniciales s WHERE s.moneda_id = m.id)
                  AND NOT EXISTS (SELECT 1 FROM tipos_cambio t WHERE t.moneda_origen_id = m.id OR t.moneda_destino_id = m.id);
                """);
        }
    }
}
