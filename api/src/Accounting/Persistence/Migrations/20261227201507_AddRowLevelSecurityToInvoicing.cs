using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Accounting.Persistence.Migrations
{
    /// <summary>
    /// Extiende las políticas RLS por empresa a la facturación electrónica. Suscripciones, recordatorios y
    /// notificaciones quedan fuera a propósito: el webhook de pagos y el worker los leen sin empresa activa, y una
    /// política los dejaría sin ver ninguna fila; ahí el aislamiento lo da el filtro global de EF.
    /// </summary>
    public partial class AddRowLevelSecurityToInvoicing : Migration
    {
        private static readonly string[] CompanyTables =
            ["documentos_fiscales", "eventos_documento_fiscal", "configuracion_facturacion_empresa"];

        private const string Unrestricted =
            "current_setting('app.company_id', true) IS NULL OR current_setting('app.company_id', true) = ''";

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            foreach (var table in CompanyTables)
                CreatePolicy(migrationBuilder, table, "empresa_id = current_setting('app.company_id', true)::bigint");

            // Las líneas no llevan empresa_id: se aíslan por su documento.
            CreatePolicy(migrationBuilder, "lineas_documento_fiscal",
                "EXISTS (SELECT 1 FROM documentos_fiscales d WHERE d.id = lineas_documento_fiscal.documento_fiscal_id " +
                "AND d.empresa_id = current_setting('app.company_id', true)::bigint)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            foreach (var table in CompanyTables.Append("lineas_documento_fiscal"))
            {
                migrationBuilder.Sql($"DROP POLICY IF EXISTS aislamiento_empresa ON {table};");
                migrationBuilder.Sql($"ALTER TABLE {table} DISABLE ROW LEVEL SECURITY;");
            }
        }

        private static void CreatePolicy(MigrationBuilder migrationBuilder, string table, string belongsToCompany)
        {
            migrationBuilder.Sql($"ALTER TABLE {table} ENABLE ROW LEVEL SECURITY;");
            migrationBuilder.Sql(
                $"CREATE POLICY aislamiento_empresa ON {table} " +
                $"USING ({Unrestricted} OR {belongsToCompany}) WITH CHECK ({Unrestricted} OR {belongsToCompany});");
        }
    }
}
