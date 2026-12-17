using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Companies.Persistence.Migrations
{
    /// <summary>
    /// Solo empresas de México y Colombia, cada una con su moneda base (MXN/COP). Si quedara una empresa legada
    /// de otro país, esta migración falla a propósito: hay que corregir o retirar esa empresa antes de aplicarla,
    /// porque no tiene moneda base definida.
    /// </summary>
    public partial class OnlyMexicoAndColombiaCompanies : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddCheckConstraint(
                name: "ck_empresas_codigo_pais",
                table: "empresas",
                sql: "codigo_pais IN ('MX', 'CO')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_empresas_codigo_pais",
                table: "empresas");
        }
    }
}
