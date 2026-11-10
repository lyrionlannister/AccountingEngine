using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Accounting.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddJournalEntryDateSequenceIndex : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "ix_asientos_contables_empresa_fecha_secuencia",
                table: "asientos_contables",
                columns: new[] { "empresa_id", "fecha_asiento", "numero_secuencia" },
                descending: new[] { false, true, true });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_asientos_contables_empresa_fecha_secuencia",
                table: "asientos_contables");
        }
    }
}
