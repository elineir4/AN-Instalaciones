using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Proyecto2026.BD.Migrations
{
    /// <inheritdoc />
    public partial class AgregarPresupuestoJsonReserva : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "PresupuestoJson",
                table: "Reservas",
                type: "nvarchar(max)",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "PresupuestoJson",
                table: "Reservas");
        }
    }
}
