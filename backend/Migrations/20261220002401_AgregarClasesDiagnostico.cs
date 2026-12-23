using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Lex.Api.Migrations
{
    /// <inheritdoc />
    public partial class AgregarClasesDiagnostico : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "clase_diagnostico",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    carrera_id = table.Column<int>(type: "integer", nullable: false),
                    titulo = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    fecha_hora_inicio = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    duracion_minutos = table.Column<int>(type: "integer", nullable: false),
                    lugar = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    indicaciones = table.Column<string>(type: "text", nullable: true),
                    cupo = table.Column<int>(type: "integer", nullable: false),
                    inscripcion_desde = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    inscripcion_hasta = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    estado = table.Column<string>(type: "text", nullable: false),
                    creada_por_usuario_id = table.Column<int>(type: "integer", nullable: false),
                    fecha_creacion = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_clase_diagnostico", x => x.id);
                    table.CheckConstraint("ck_clase_diagnostico_cupo", "cupo > 0");
                    table.CheckConstraint("ck_clase_diagnostico_duracion", "duracion_minutos > 0");
                    table.CheckConstraint("ck_clase_diagnostico_fechas", "inscripcion_desde < inscripcion_hasta AND inscripcion_hasta <= fecha_hora_inicio");
                    table.ForeignKey(
                        name: "FK_clase_diagnostico_carrera_carrera_id",
                        column: x => x.carrera_id,
                        principalTable: "carrera",
                        principalColumn: "carrera_id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_clase_diagnostico_usuario_creada_por_usuario_id",
                        column: x => x.creada_por_usuario_id,
                        principalTable: "usuario",
                        principalColumn: "usuario_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "inscripcion_diagnostico",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    clase_diagnostico_id = table.Column<int>(type: "integer", nullable: false),
                    paciente_id = table.Column<int>(type: "integer", nullable: false),
                    cliente_id = table.Column<int>(type: "integer", nullable: false),
                    estado = table.Column<string>(type: "text", nullable: false),
                    motivo_cancelacion = table.Column<string>(type: "text", nullable: true),
                    fecha_inscripcion = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    fecha_confirmacion = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    fecha_promocion = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_inscripcion_diagnostico", x => x.id);
                    table.CheckConstraint("ck_inscripcion_diagnostico_motivo", "(estado = 'Cancelada') = (motivo_cancelacion IS NOT NULL)");
                    table.ForeignKey(
                        name: "FK_inscripcion_diagnostico_clase_diagnostico_clase_diagnostico~",
                        column: x => x.clase_diagnostico_id,
                        principalTable: "clase_diagnostico",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_inscripcion_diagnostico_paciente_paciente_id",
                        column: x => x.paciente_id,
                        principalTable: "paciente",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_inscripcion_diagnostico_perfil_cliente_cliente_id",
                        column: x => x.cliente_id,
                        principalTable: "perfil_cliente",
                        principalColumn: "usuario_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_clase_diagnostico_carrera_id",
                table: "clase_diagnostico",
                column: "carrera_id");

            migrationBuilder.CreateIndex(
                name: "IX_clase_diagnostico_creada_por_usuario_id",
                table: "clase_diagnostico",
                column: "creada_por_usuario_id");

            migrationBuilder.CreateIndex(
                name: "IX_clase_diagnostico_estado_fecha_hora_inicio",
                table: "clase_diagnostico",
                columns: new[] { "estado", "fecha_hora_inicio" });

            migrationBuilder.CreateIndex(
                name: "IX_inscripcion_diagnostico_clase_diagnostico_id_estado_fecha_i~",
                table: "inscripcion_diagnostico",
                columns: new[] { "clase_diagnostico_id", "estado", "fecha_inscripcion" });

            migrationBuilder.CreateIndex(
                name: "IX_inscripcion_diagnostico_cliente_id",
                table: "inscripcion_diagnostico",
                column: "cliente_id");

            migrationBuilder.CreateIndex(
                name: "IX_inscripcion_diagnostico_paciente_id_estado",
                table: "inscripcion_diagnostico",
                columns: new[] { "paciente_id", "estado" });

            migrationBuilder.CreateIndex(
                name: "ux_inscripcion_diagnostico_paciente_activa",
                table: "inscripcion_diagnostico",
                column: "paciente_id",
                unique: true,
                filter: "estado IN ('Inscripta','EnEspera','Confirmada')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "inscripcion_diagnostico");

            migrationBuilder.DropTable(
                name: "clase_diagnostico");
        }
    }
}
