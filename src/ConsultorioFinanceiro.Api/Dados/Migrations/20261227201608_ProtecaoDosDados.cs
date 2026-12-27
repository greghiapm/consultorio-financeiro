using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ConsultorioFinanceiro.Api.Dados.Migrations
{
    /// <inheritdoc />
    public partial class ProtecaoDosDados : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "AnonimizadoEmUtc",
                table: "Pacientes",
                type: "TEXT",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "Alteracoes",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    OcorridaEmUtc = table.Column<DateTime>(type: "TEXT", nullable: false),
                    Assunto = table.Column<string>(type: "TEXT", maxLength: 30, nullable: false),
                    Acao = table.Column<string>(type: "TEXT", maxLength: 30, nullable: false),
                    RegistroId = table.Column<int>(type: "INTEGER", nullable: true),
                    PacienteId = table.Column<int>(type: "INTEGER", nullable: true),
                    Campo = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                    De = table.Column<string>(type: "TEXT", maxLength: 200, nullable: true),
                    Para = table.Column<string>(type: "TEXT", maxLength: 200, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Alteracoes", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Alteracoes_PacienteId",
                table: "Alteracoes",
                column: "PacienteId");

            // só-inclusão, como o registro de segurança
            migrationBuilder.Sql("""
                CREATE TRIGGER Alteracoes_SemAlteracao BEFORE UPDATE ON Alteracoes
                BEGIN SELECT RAISE(ABORT, 'O registro de alterações não pode ser alterado.'); END;
                """);
            migrationBuilder.Sql("""
                CREATE TRIGGER Alteracoes_SemExclusao BEFORE DELETE ON Alteracoes
                BEGIN SELECT RAISE(ABORT, 'O registro de alterações não pode ser apagado.'); END;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Alteracoes");

            migrationBuilder.DropColumn(
                name: "AnonimizadoEmUtc",
                table: "Pacientes");
        }
    }
}
