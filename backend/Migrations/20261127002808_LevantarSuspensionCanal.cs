using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Lex.Api.Migrations
{
    /// <inheritdoc />
    public partial class LevantarSuspensionCanal : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "levantada_en",
                table: "suspension_canal",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "levantada_por_usuario_id",
                table: "suspension_canal",
                type: "integer",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_suspension_canal_levantada_por_usuario_id",
                table: "suspension_canal",
                column: "levantada_por_usuario_id");

            migrationBuilder.AddForeignKey(
                name: "FK_suspension_canal_usuario_levantada_por_usuario_id",
                table: "suspension_canal",
                column: "levantada_por_usuario_id",
                principalTable: "usuario",
                principalColumn: "usuario_id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_suspension_canal_usuario_levantada_por_usuario_id",
                table: "suspension_canal");

            migrationBuilder.DropIndex(
                name: "IX_suspension_canal_levantada_por_usuario_id",
                table: "suspension_canal");

            migrationBuilder.DropColumn(
                name: "levantada_en",
                table: "suspension_canal");

            migrationBuilder.DropColumn(
                name: "levantada_por_usuario_id",
                table: "suspension_canal");
        }
    }
}
