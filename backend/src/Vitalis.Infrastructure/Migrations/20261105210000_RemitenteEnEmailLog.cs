using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Vitalis.Infrastructure.Migrations
{
    /// <summary>
    /// Guarda de qué casilla salió cada correo. Desde que los correos se
    /// sectorizan (turnos desde recepción, consultas y recetas desde los
    /// médicos), el registro tiene que poder mostrarlo. Columna opcional: los
    /// registros anteriores quedan con null y nada se pierde.
    /// </summary>
    public partial class RemitenteEnEmailLog : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Remitente",
                table: "email_logs",
                type: "character varying(150)",
                maxLength: 150,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Remitente",
                table: "email_logs");
        }
    }
}
