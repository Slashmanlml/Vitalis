using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Vitalis.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class FacturaVinculadaAlTurno : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "ObraSocialId",
                table: "facturas",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "TurnoId",
                table: "facturas",
                type: "integer",
                nullable: true);

            // Facturas emitidas antes del vínculo (H-41): se vinculan con el turno
            // atendido del mismo paciente que terminó en las 4 horas previas a la
            // factura (la demo factura entre 20 y 90 minutos después de atender).
            // Cada factura toma el turno más cercano y cada turno queda con una sola
            // factura; lo que no encaja queda sin turno, como factura anterior al
            // vínculo. Se hace antes del índice único para no violarlo.
            if (migrationBuilder.ActiveProvider == "Npgsql.EntityFrameworkCore.PostgreSQL")
            {
                migrationBuilder.Sql("""
                    WITH candidatos AS (
                        SELECT f."Id" AS factura_id, t."Id" AS turno_id, t."ObraSocialId" AS os_id,
                               ROW_NUMBER() OVER (PARTITION BY f."Id" ORDER BY f."Fecha" - t."FechaHora") AS por_factura
                        FROM facturas f
                        JOIN turnos t ON t."PacienteId" = f."PacienteId"
                                     AND t."Estado" = 'Atendido'
                                     AND t."FechaHora" <= f."Fecha"
                                     AND t."FechaHora" >= f."Fecha" - INTERVAL '4 hours'
                    ), elegidos AS (
                        SELECT factura_id, turno_id, os_id,
                               ROW_NUMBER() OVER (PARTITION BY turno_id ORDER BY factura_id) AS por_turno
                        FROM candidatos
                        WHERE por_factura = 1
                    )
                    UPDATE facturas f
                    SET "TurnoId" = e.turno_id, "ObraSocialId" = e.os_id
                    FROM elegidos e
                    WHERE e.factura_id = f."Id" AND e.por_turno = 1;
                    """);
            }

            migrationBuilder.CreateIndex(
                name: "IX_facturas_ObraSocialId",
                table: "facturas",
                column: "ObraSocialId");

            migrationBuilder.CreateIndex(
                name: "IX_facturas_TurnoId",
                table: "facturas",
                column: "TurnoId",
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_facturas_obras_sociales_ObraSocialId",
                table: "facturas",
                column: "ObraSocialId",
                principalTable: "obras_sociales",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_facturas_turnos_TurnoId",
                table: "facturas",
                column: "TurnoId",
                principalTable: "turnos",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_facturas_obras_sociales_ObraSocialId",
                table: "facturas");

            migrationBuilder.DropForeignKey(
                name: "FK_facturas_turnos_TurnoId",
                table: "facturas");

            migrationBuilder.DropIndex(
                name: "IX_facturas_ObraSocialId",
                table: "facturas");

            migrationBuilder.DropIndex(
                name: "IX_facturas_TurnoId",
                table: "facturas");

            migrationBuilder.DropColumn(
                name: "ObraSocialId",
                table: "facturas");

            migrationBuilder.DropColumn(
                name: "TurnoId",
                table: "facturas");
        }
    }
}
