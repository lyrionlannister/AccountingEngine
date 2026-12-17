using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Accounting.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddRowLevelSecurityByCompany : Migration
    {
        private static readonly string[] CompanyTables =
        [
            "cuentas", "centros_costo", "terceros", "tipos_comprobante",
            "periodos_contables", "asientos_contables", "saldos_cuenta",
            "saldos_iniciales", "solicitudes_reapertura_periodo",
            "cierres_ejercicio", "auditoria_contable"
        ];

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // RLS por empresa como red de seguridad del filtro global de EF.
            // La app fija app.company_id por conexión (interceptor); sin fijar
            // (migraciones, herramientas del dueño) no se restringe. El rol de
            // aplicación no es dueño de las tablas, así que RLS le aplica.
            foreach (var table in CompanyTables)
            {
                migrationBuilder.Sql($"ALTER TABLE {table} ENABLE ROW LEVEL SECURITY;");
                migrationBuilder.Sql(
                    $"CREATE POLICY aislamiento_empresa ON {table} " +
                    "USING (current_setting('app.company_id', true) IS NULL " +
                    "OR current_setting('app.company_id', true) = '' " +
                    "OR empresa_id = current_setting('app.company_id', true)::bigint) " +
                    "WITH CHECK (current_setting('app.company_id', true) IS NULL " +
                    "OR current_setting('app.company_id', true) = '' " +
                    "OR empresa_id = current_setting('app.company_id', true)::bigint);");
            }

            // Líneas de asiento: aislamiento vía su asiento padre.
            migrationBuilder.Sql("ALTER TABLE lineas_asiento ENABLE ROW LEVEL SECURITY;");
            migrationBuilder.Sql(
                "CREATE POLICY aislamiento_empresa ON lineas_asiento " +
                "USING (current_setting('app.company_id', true) IS NULL " +
                "OR current_setting('app.company_id', true) = '' " +
                "OR EXISTS (SELECT 1 FROM asientos_contables a WHERE a.id = lineas_asiento.asiento_contable_id " +
                "AND a.empresa_id = current_setting('app.company_id', true)::bigint)) " +
                "WITH CHECK (current_setting('app.company_id', true) IS NULL " +
                "OR current_setting('app.company_id', true) = '' " +
                "OR EXISTS (SELECT 1 FROM asientos_contables a WHERE a.id = lineas_asiento.asiento_contable_id " +
                "AND a.empresa_id = current_setting('app.company_id', true)::bigint));");

            // Mínimo privilegio del rol de aplicación: sin TRUNCATE/REFERENCES/TRIGGER.
            migrationBuilder.Sql(
                "DO $$ BEGIN " +
                "IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'motor_contable_app') THEN " +
                "REVOKE TRUNCATE, REFERENCES, TRIGGER ON ALL TABLES IN SCHEMA public FROM motor_contable_app; " +
                "END IF; END $$;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            foreach (var table in CompanyTables)
            {
                migrationBuilder.Sql($"DROP POLICY IF EXISTS aislamiento_empresa ON {table};");
                migrationBuilder.Sql($"ALTER TABLE {table} DISABLE ROW LEVEL SECURITY;");
            }

            migrationBuilder.Sql("DROP POLICY IF EXISTS aislamiento_empresa ON lineas_asiento;");
            migrationBuilder.Sql("ALTER TABLE lineas_asiento DISABLE ROW LEVEL SECURITY;");
        }
    }
}
