using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Lex.Api.Migrations
{
    /// <inheritdoc />
    public partial class AgregarResultadoYDerivacionDiagnostico : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "observacion_paciente",
                table: "inscripcion_diagnostico",
                type: "character varying(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "resultado",
                table: "inscripcion_diagnostico",
                type: "text",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "derivacion_paciente",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    inscripcion_diagnostico_id = table.Column<int>(type: "integer", nullable: false),
                    paciente_id = table.Column<int>(type: "integer", nullable: false),
                    cliente_id = table.Column<int>(type: "integer", nullable: false),
                    canal_id = table.Column<int>(type: "integer", nullable: false),
                    estado = table.Column<string>(type: "text", nullable: false),
                    fecha_derivacion = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    vence_en = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_derivacion_paciente", x => x.id);
                    table.ForeignKey(
                        name: "FK_derivacion_paciente_canal_practica_canal_id",
                        column: x => x.canal_id,
                        principalTable: "canal_practica",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_derivacion_paciente_inscripcion_diagnostico_inscripcion_dia~",
                        column: x => x.inscripcion_diagnostico_id,
                        principalTable: "inscripcion_diagnostico",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_derivacion_paciente_paciente_paciente_id",
                        column: x => x.paciente_id,
                        principalTable: "paciente",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_derivacion_paciente_perfil_cliente_cliente_id",
                        column: x => x.cliente_id,
                        principalTable: "perfil_cliente",
                        principalColumn: "usuario_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.AddCheckConstraint(
                name: "ck_inscripcion_diagnostico_observacion",
                table: "inscripcion_diagnostico",
                sql: "observacion_paciente IS NULL OR resultado IS NOT NULL");

            migrationBuilder.AddCheckConstraint(
                name: "ck_inscripcion_diagnostico_resultado",
                table: "inscripcion_diagnostico",
                sql: "resultado IS NULL OR estado = 'Asistio'");

            migrationBuilder.CreateIndex(
                name: "IX_derivacion_paciente_canal_id_estado_fecha_derivacion",
                table: "derivacion_paciente",
                columns: new[] { "canal_id", "estado", "fecha_derivacion" });

            migrationBuilder.CreateIndex(
                name: "IX_derivacion_paciente_cliente_id",
                table: "derivacion_paciente",
                column: "cliente_id");

            migrationBuilder.CreateIndex(
                name: "IX_derivacion_paciente_inscripcion_diagnostico_id",
                table: "derivacion_paciente",
                column: "inscripcion_diagnostico_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_derivacion_paciente_paciente_id_canal_id_estado",
                table: "derivacion_paciente",
                columns: new[] { "paciente_id", "canal_id", "estado" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "derivacion_paciente");

            migrationBuilder.DropCheckConstraint(
                name: "ck_inscripcion_diagnostico_observacion",
                table: "inscripcion_diagnostico");

            migrationBuilder.DropCheckConstraint(
                name: "ck_inscripcion_diagnostico_resultado",
                table: "inscripcion_diagnostico");

            migrationBuilder.DropColumn(
                name: "observacion_paciente",
                table: "inscripcion_diagnostico");

            migrationBuilder.DropColumn(
                name: "resultado",
                table: "inscripcion_diagnostico");
        }
    }
}
