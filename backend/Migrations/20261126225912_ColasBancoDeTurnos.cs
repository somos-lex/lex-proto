using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Lex.Api.Migrations
{
    /// <inheritdoc />
    public partial class ColasBancoDeTurnos : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Limpieza de un primer intento de canales (migracion
            // 20261117020117_CanalesBancoDeTurnos) que solo existio en la rama
            // wip/canales-nov16 y nunca llego a main, pero que SI se aplico contra
            // la base real de Supabase antes de ser abandonada. Esa version tenia
            // otro esquema para "canal_practica" (materia_id + tipo_paciente, sin
            // "nombre") mas las tablas horario_canal/sesion_canal/cola_estudiante/
            // cola_paciente y la columna practica_clinica.sesion_canal_id, que
            // chocan de nombre con lo que esta migracion crea a continuacion
            // (42P07: relation "canal_practica" already exists). Como este DROP
            // corre antes de cualquier CreateTable de esta migracion, solo puede
            // encontrar las tablas VIEJAS: en una base limpia, o en una que ya
            // tiene aplicado el esquema NUEVO (este Up no se vuelve a ejecutar),
            // los IF EXISTS no encuentran nada y no hacen nada. CASCADE se lleva
            // puestos los indices, FKs y secuencias de identity propias de cada
            // tabla vieja.
            migrationBuilder.Sql(
                """
                DROP TABLE IF EXISTS cola_estudiante CASCADE;
                DROP TABLE IF EXISTS cola_paciente CASCADE;
                DROP TABLE IF EXISTS horario_canal CASCADE;
                DROP TABLE IF EXISTS sesion_canal CASCADE;
                DROP TABLE IF EXISTS canal_practica CASCADE;
                ALTER TABLE practica_clinica DROP COLUMN IF EXISTS sesion_canal_id;
                """);

            migrationBuilder.AddColumn<int>(
                name: "emparejamiento_id",
                table: "practica_clinica",
                type: "integer",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "canal_practica",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    materia_id = table.Column<int>(type: "integer", nullable: false),
                    nombre = table.Column<string>(type: "text", nullable: false),
                    tipo_paciente = table.Column<string>(type: "text", nullable: false),
                    duracion_minutos = table.Column<int>(type: "integer", nullable: false),
                    requisitos_previos = table.Column<string>(type: "text", nullable: true),
                    activo = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_canal_practica", x => x.id);
                    table.ForeignKey(
                        name: "FK_canal_practica_materia_materia_id",
                        column: x => x.materia_id,
                        principalTable: "materia",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "entrada_cola",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    canal_id = table.Column<int>(type: "integer", nullable: false),
                    lado = table.Column<string>(type: "text", nullable: false),
                    estudiante_id = table.Column<int>(type: "integer", nullable: true),
                    cliente_id = table.Column<int>(type: "integer", nullable: true),
                    paciente_id = table.Column<int>(type: "integer", nullable: true),
                    estado = table.Column<string>(type: "text", nullable: false),
                    fecha_ingreso = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    vence_en = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    lugar = table.Column<string>(type: "text", nullable: true),
                    requisitos_aceptados = table.Column<bool>(type: "boolean", nullable: true),
                    fecha_aceptacion_requisitos = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_entrada_cola", x => x.id);
                    table.CheckConstraint("ck_entrada_cola_lado", "(lado = 'Estudiante' AND estudiante_id IS NOT NULL AND cliente_id IS NULL AND paciente_id IS NULL) OR (lado = 'Paciente' AND estudiante_id IS NULL AND cliente_id IS NOT NULL AND paciente_id IS NOT NULL)");
                    table.ForeignKey(
                        name: "FK_entrada_cola_canal_practica_canal_id",
                        column: x => x.canal_id,
                        principalTable: "canal_practica",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_entrada_cola_paciente_paciente_id",
                        column: x => x.paciente_id,
                        principalTable: "paciente",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_entrada_cola_perfil_cliente_cliente_id",
                        column: x => x.cliente_id,
                        principalTable: "perfil_cliente",
                        principalColumn: "usuario_id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_entrada_cola_perfil_estudiante_estudiante_id",
                        column: x => x.estudiante_id,
                        principalTable: "perfil_estudiante",
                        principalColumn: "usuario_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "suspension_canal",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    usuario_id = table.Column<int>(type: "integer", nullable: false),
                    canal_id = table.Column<int>(type: "integer", nullable: false),
                    fecha_creacion = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    hasta = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_suspension_canal", x => x.id);
                    table.ForeignKey(
                        name: "FK_suspension_canal_canal_practica_canal_id",
                        column: x => x.canal_id,
                        principalTable: "canal_practica",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_suspension_canal_usuario_usuario_id",
                        column: x => x.usuario_id,
                        principalTable: "usuario",
                        principalColumn: "usuario_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "emparejamiento",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    entrada_estudiante_id = table.Column<int>(type: "integer", nullable: false),
                    entrada_paciente_id = table.Column<int>(type: "integer", nullable: false),
                    fecha_propuesta = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    fecha_hora_propuesta = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    vence_aceptacion_en = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    aceptado_estudiante_en = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    aceptado_paciente_en = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    reconfirmar_hasta = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    reconfirmado_estudiante_en = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    reconfirmado_paciente_en = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    estado = table.Column<string>(type: "text", nullable: false),
                    motivo_caida = table.Column<string>(type: "text", nullable: true),
                    parte_responsable = table.Column<string>(type: "text", nullable: true),
                    practica_clinica_id = table.Column<int>(type: "integer", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_emparejamiento", x => x.id);
                    table.ForeignKey(
                        name: "FK_emparejamiento_entrada_cola_entrada_estudiante_id",
                        column: x => x.entrada_estudiante_id,
                        principalTable: "entrada_cola",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_emparejamiento_entrada_cola_entrada_paciente_id",
                        column: x => x.entrada_paciente_id,
                        principalTable: "entrada_cola",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_emparejamiento_practica_clinica_practica_clinica_id",
                        column: x => x.practica_clinica_id,
                        principalTable: "practica_clinica",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "franja_entrada",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    entrada_id = table.Column<int>(type: "integer", nullable: false),
                    dia_semana = table.Column<string>(type: "text", nullable: false),
                    hora_inicio = table.Column<TimeOnly>(type: "time without time zone", nullable: false),
                    hora_fin = table.Column<TimeOnly>(type: "time without time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_franja_entrada", x => x.id);
                    table.ForeignKey(
                        name: "FK_franja_entrada_entrada_cola_entrada_id",
                        column: x => x.entrada_id,
                        principalTable: "entrada_cola",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "planton",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    usuario_id = table.Column<int>(type: "integer", nullable: false),
                    canal_id = table.Column<int>(type: "integer", nullable: false),
                    motivo = table.Column<string>(type: "text", nullable: false),
                    emparejamiento_id = table.Column<int>(type: "integer", nullable: false),
                    fecha = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_planton", x => x.id);
                    table.ForeignKey(
                        name: "FK_planton_canal_practica_canal_id",
                        column: x => x.canal_id,
                        principalTable: "canal_practica",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_planton_emparejamiento_emparejamiento_id",
                        column: x => x.emparejamiento_id,
                        principalTable: "emparejamiento",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_planton_usuario_usuario_id",
                        column: x => x.usuario_id,
                        principalTable: "usuario",
                        principalColumn: "usuario_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_practica_clinica_emparejamiento_id",
                table: "practica_clinica",
                column: "emparejamiento_id");

            migrationBuilder.CreateIndex(
                name: "IX_canal_practica_materia_id_nombre",
                table: "canal_practica",
                columns: new[] { "materia_id", "nombre" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_emparejamiento_practica_clinica_id",
                table: "emparejamiento",
                column: "practica_clinica_id");

            migrationBuilder.CreateIndex(
                name: "ux_emparejamiento_entrada_estudiante_vivo",
                table: "emparejamiento",
                column: "entrada_estudiante_id",
                unique: true,
                filter: "estado IN ('PendienteAceptacion','Confirmado')");

            migrationBuilder.CreateIndex(
                name: "ux_emparejamiento_entrada_paciente_vivo",
                table: "emparejamiento",
                column: "entrada_paciente_id",
                unique: true,
                filter: "estado IN ('PendienteAceptacion','Confirmado')");

            migrationBuilder.CreateIndex(
                name: "IX_entrada_cola_canal_id_estado_fecha_ingreso",
                table: "entrada_cola",
                columns: new[] { "canal_id", "estado", "fecha_ingreso" });

            migrationBuilder.CreateIndex(
                name: "IX_entrada_cola_cliente_id",
                table: "entrada_cola",
                column: "cliente_id");

            migrationBuilder.CreateIndex(
                name: "IX_entrada_cola_estudiante_id",
                table: "entrada_cola",
                column: "estudiante_id");

            migrationBuilder.CreateIndex(
                name: "IX_entrada_cola_paciente_id",
                table: "entrada_cola",
                column: "paciente_id");

            migrationBuilder.CreateIndex(
                name: "ux_entrada_cola_estudiante_activa",
                table: "entrada_cola",
                columns: new[] { "canal_id", "estudiante_id" },
                unique: true,
                filter: "estado IN ('Esperando','EnPropuesta')");

            migrationBuilder.CreateIndex(
                name: "ux_entrada_cola_paciente_activa",
                table: "entrada_cola",
                columns: new[] { "canal_id", "paciente_id" },
                unique: true,
                filter: "estado IN ('Esperando','EnPropuesta')");

            migrationBuilder.CreateIndex(
                name: "IX_franja_entrada_entrada_id",
                table: "franja_entrada",
                column: "entrada_id");

            migrationBuilder.CreateIndex(
                name: "IX_planton_canal_id",
                table: "planton",
                column: "canal_id");

            migrationBuilder.CreateIndex(
                name: "IX_planton_emparejamiento_id",
                table: "planton",
                column: "emparejamiento_id");

            migrationBuilder.CreateIndex(
                name: "IX_planton_usuario_id_canal_id_fecha",
                table: "planton",
                columns: new[] { "usuario_id", "canal_id", "fecha" });

            migrationBuilder.CreateIndex(
                name: "IX_suspension_canal_canal_id",
                table: "suspension_canal",
                column: "canal_id");

            migrationBuilder.CreateIndex(
                name: "IX_suspension_canal_usuario_id_canal_id",
                table: "suspension_canal",
                columns: new[] { "usuario_id", "canal_id" });

            migrationBuilder.AddForeignKey(
                name: "FK_practica_clinica_emparejamiento_emparejamiento_id",
                table: "practica_clinica",
                column: "emparejamiento_id",
                principalTable: "emparejamiento",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_practica_clinica_emparejamiento_emparejamiento_id",
                table: "practica_clinica");

            migrationBuilder.DropTable(
                name: "franja_entrada");

            migrationBuilder.DropTable(
                name: "planton");

            migrationBuilder.DropTable(
                name: "suspension_canal");

            migrationBuilder.DropTable(
                name: "emparejamiento");

            migrationBuilder.DropTable(
                name: "entrada_cola");

            migrationBuilder.DropTable(
                name: "canal_practica");

            migrationBuilder.DropIndex(
                name: "IX_practica_clinica_emparejamiento_id",
                table: "practica_clinica");

            migrationBuilder.DropColumn(
                name: "emparejamiento_id",
                table: "practica_clinica");
        }
    }
}
