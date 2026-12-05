using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Accounting.Persistence.Migrations
{
    /// <summary>
    /// Prohíbe que dos períodos contables de la misma empresa se solapen. Una validación previa en la aplicación no
    /// basta bajo concurrencia: la restricción de exclusión la hace cumplir la base. Los rangos son cerrados ('[]')
    /// porque fecha_fin es el último día incluido del período. Requiere la extensión btree_gist (contrib estándar de
    /// PostgreSQL, "trusted": la puede crear el dueño de la base sin superusuario). Si ya existen períodos solapados,
    /// la migración falla y hay que corregir esos datos antes de aplicarla.
    /// </summary>
    public partial class AddAccountingPeriodOverlapExclusion : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("CREATE EXTENSION IF NOT EXISTS btree_gist;");
            migrationBuilder.Sql(
                """
                ALTER TABLE periodos_contables
                    ADD CONSTRAINT ex_periodos_contables_sin_solapamiento
                    EXCLUDE USING gist (empresa_id WITH =, daterange(fecha_inicio, fecha_fin, '[]') WITH &&);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("ALTER TABLE periodos_contables DROP CONSTRAINT ex_periodos_contables_sin_solapamiento;");
        }
    }
}
