using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ConsultorioFinanceiro.Api.Dados.Migrations
{
    /// <inheritdoc />
    public partial class ConveniosPorConta : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Convenios",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    UsuariaId = table.Column<int>(type: "INTEGER", nullable: false),
                    Nome = table.Column<string>(type: "TEXT", maxLength: 60, nullable: false, collation: "NOCASE"),
                    DiaVencimento = table.Column<int>(type: "INTEGER", nullable: true),
                    Ativo = table.Column<bool>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Convenios", x => x.Id);
                    table.UniqueConstraint("AK_Convenios_UsuariaId_Id", x => new { x.UsuariaId, x.Id });
                    table.ForeignKey(
                        name: "FK_Convenios_Usuarias_UsuariaId",
                        column: x => x.UsuariaId,
                        principalTable: "Usuarias",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "TiposDeConvenio",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    UsuariaId = table.Column<int>(type: "INTEGER", nullable: false),
                    ConvenioId = table.Column<int>(type: "INTEGER", nullable: false),
                    Nome = table.Column<string>(type: "TEXT", maxLength: 60, nullable: false, collation: "NOCASE")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TiposDeConvenio", x => x.Id);
                    table.UniqueConstraint("AK_TiposDeConvenio_UsuariaId_Id", x => new { x.UsuariaId, x.Id });
                    table.ForeignKey(
                        name: "FK_TiposDeConvenio_Convenios_UsuariaId_ConvenioId",
                        columns: x => new { x.UsuariaId, x.ConvenioId },
                        principalTable: "Convenios",
                        principalColumns: new[] { "UsuariaId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_TiposDeConvenio_Usuarias_UsuariaId",
                        column: x => x.UsuariaId,
                        principalTable: "Usuarias",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Convenios_UsuariaId_Nome",
                table: "Convenios",
                columns: new[] { "UsuariaId", "Nome" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_TiposDeConvenio_ConvenioId_Nome",
                table: "TiposDeConvenio",
                columns: new[] { "ConvenioId", "Nome" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_TiposDeConvenio_UsuariaId_ConvenioId",
                table: "TiposDeConvenio",
                columns: new[] { "UsuariaId", "ConvenioId" });

            migrationBuilder.AddColumn<int>(
                name: "ConvenioId",
                table: "Sessoes",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "TipoId",
                table: "Sessoes",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "TipoId",
                table: "Regras",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "ConvenioId",
                table: "Recebimentos",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ConvenioId",
                table: "Pacientes",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ConvenioId",
                table: "Cobrancas",
                type: "INTEGER",
                nullable: true);

            // Até aqui os convênios eram fixos (CABEFI e Hospitalar). Cada conta passa a ter os dela: os que já
            // estavam em uso viram cadastros da conta, com os mesmos tipos de atendimento, valores e dia de pagamento.
            // Tudo é copiado antes de as colunas antigas saírem.
            const string Nome = "CASE {0} WHEN 'Cabefi' THEN 'CABEFI' WHEN 'Hospitalar' THEN 'Hospitalar' END";
            const string Tipo = "CASE {0} WHEN 'Inicial' THEN 'Atendimento inicial' WHEN 'Regular' THEN 'Atendimento regular' "
                + "WHEN 'GuiaSimples' THEN 'Guia simples' WHEN 'GuiaDupla' THEN 'Guia dupla' END";
            const string EmUso = """
                SELECT UsuariaId, Modalidade, Tipo FROM Regras
                UNION SELECT UsuariaId, Modalidade, Tipo FROM Sessoes WHERE Tipo IS NOT NULL
                """;
            const string Antigos = "('Cabefi', 'Hospitalar')";

            migrationBuilder.Sql($"""
                INSERT INTO Convenios (UsuariaId, Nome, DiaVencimento, Ativo)
                SELECT u.UsuariaId, {string.Format(Nome, "u.Modalidade")},
                    (SELECT v.Dia FROM VencimentosDeConvenio v WHERE v.UsuariaId = u.UsuariaId AND v.Convenio = u.Modalidade), 1
                FROM (
                    SELECT UsuariaId, Modalidade FROM Regras
                    UNION SELECT UsuariaId, Modalidade FROM Pacientes
                    UNION SELECT UsuariaId, Modalidade FROM Sessoes
                    UNION SELECT UsuariaId, Modalidade FROM Cobrancas
                    UNION SELECT UsuariaId, Convenio FROM Recebimentos WHERE Convenio IS NOT NULL
                    UNION SELECT UsuariaId, Convenio FROM VencimentosDeConvenio
                ) u
                WHERE u.Modalidade IN {Antigos};
                """);
            migrationBuilder.Sql($"""
                INSERT INTO TiposDeConvenio (UsuariaId, ConvenioId, Nome)
                SELECT e.UsuariaId, c.Id, {string.Format(Tipo, "e.Tipo")}
                FROM ({EmUso}) e
                JOIN Convenios c ON c.UsuariaId = e.UsuariaId AND c.Nome = {string.Format(Nome, "e.Modalidade")}
                ORDER BY e.UsuariaId, c.Id, {string.Format(Tipo, "e.Tipo")};
                """);
            string ConvenioDe(string tabela, string coluna) =>
                $"(SELECT c.Id FROM Convenios c WHERE c.UsuariaId = {tabela}.UsuariaId AND c.Nome = {string.Format(Nome, $"{tabela}.{coluna}")})";
            string TipoDe(string tabela) => $"""
                (SELECT t.Id FROM TiposDeConvenio t JOIN Convenios c ON c.Id = t.ConvenioId
                 WHERE t.UsuariaId = {tabela}.UsuariaId AND c.Nome = {string.Format(Nome, $"{tabela}.Modalidade")}
                   AND t.Nome = {string.Format(Tipo, $"{tabela}.Tipo")})
                """;
            migrationBuilder.Sql($"UPDATE Regras SET TipoId = {TipoDe("Regras")};");
            migrationBuilder.Sql($"""
                UPDATE Sessoes SET ConvenioId = {ConvenioDe("Sessoes", "Modalidade")}, TipoId = {TipoDe("Sessoes")}, Modalidade = 'Convenio'
                WHERE Modalidade IN {Antigos};
                """);
            foreach (var tabela in new[] { "Pacientes", "Cobrancas" })
                migrationBuilder.Sql($"""
                    UPDATE {tabela} SET ConvenioId = {ConvenioDe(tabela, "Modalidade")}, Modalidade = 'Convenio'
                    WHERE Modalidade IN {Antigos};
                    """);
            migrationBuilder.Sql($"UPDATE Recebimentos SET ConvenioId = {ConvenioDe("Recebimentos", "Convenio")} WHERE Convenio IS NOT NULL;");

            // quem pagou passa a ser o paciente ou um convênio cadastrado
            migrationBuilder.DropCheckConstraint(name: "CK_Recebimentos_Pagador", table: "Recebimentos");
            migrationBuilder.AddCheckConstraint(name: "CK_Recebimentos_Pagador", table: "Recebimentos",
                sql: "(PacienteId IS NULL) <> (ConvenioId IS NULL)");

            migrationBuilder.DropTable(
                name: "VencimentosDeConvenio");

            migrationBuilder.DropIndex(
                name: "IX_Regras_UsuariaId_Modalidade_Tipo_VigenteDesde",
                table: "Regras");

            migrationBuilder.DropColumn(
                name: "Tipo",
                table: "Sessoes");

            migrationBuilder.DropColumn(
                name: "Modalidade",
                table: "Regras");

            migrationBuilder.DropColumn(
                name: "Tipo",
                table: "Regras");

            migrationBuilder.DropColumn(
                name: "Convenio",
                table: "Recebimentos");

            migrationBuilder.CreateIndex(
                name: "IX_Sessoes_UsuariaId_ConvenioId",
                table: "Sessoes",
                columns: new[] { "UsuariaId", "ConvenioId" });

            migrationBuilder.CreateIndex(
                name: "IX_Sessoes_UsuariaId_TipoId",
                table: "Sessoes",
                columns: new[] { "UsuariaId", "TipoId" });

            migrationBuilder.CreateIndex(
                name: "IX_Regras_TipoId_VigenteDesde",
                table: "Regras",
                columns: new[] { "TipoId", "VigenteDesde" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Regras_UsuariaId_TipoId",
                table: "Regras",
                columns: new[] { "UsuariaId", "TipoId" });

            migrationBuilder.CreateIndex(
                name: "IX_Recebimentos_UsuariaId_ConvenioId",
                table: "Recebimentos",
                columns: new[] { "UsuariaId", "ConvenioId" });

            migrationBuilder.CreateIndex(
                name: "IX_Pacientes_UsuariaId_ConvenioId",
                table: "Pacientes",
                columns: new[] { "UsuariaId", "ConvenioId" });

            migrationBuilder.CreateIndex(
                name: "IX_Cobrancas_UsuariaId_ConvenioId",
                table: "Cobrancas",
                columns: new[] { "UsuariaId", "ConvenioId" });

            migrationBuilder.AddForeignKey(
                name: "FK_Cobrancas_Convenios_UsuariaId_ConvenioId",
                table: "Cobrancas",
                columns: new[] { "UsuariaId", "ConvenioId" },
                principalTable: "Convenios",
                principalColumns: new[] { "UsuariaId", "Id" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Pacientes_Convenios_UsuariaId_ConvenioId",
                table: "Pacientes",
                columns: new[] { "UsuariaId", "ConvenioId" },
                principalTable: "Convenios",
                principalColumns: new[] { "UsuariaId", "Id" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Recebimentos_Convenios_UsuariaId_ConvenioId",
                table: "Recebimentos",
                columns: new[] { "UsuariaId", "ConvenioId" },
                principalTable: "Convenios",
                principalColumns: new[] { "UsuariaId", "Id" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Regras_TiposDeConvenio_UsuariaId_TipoId",
                table: "Regras",
                columns: new[] { "UsuariaId", "TipoId" },
                principalTable: "TiposDeConvenio",
                principalColumns: new[] { "UsuariaId", "Id" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Sessoes_Convenios_UsuariaId_ConvenioId",
                table: "Sessoes",
                columns: new[] { "UsuariaId", "ConvenioId" },
                principalTable: "Convenios",
                principalColumns: new[] { "UsuariaId", "Id" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Sessoes_TiposDeConvenio_UsuariaId_TipoId",
                table: "Sessoes",
                columns: new[] { "UsuariaId", "TipoId" },
                principalTable: "TiposDeConvenio",
                principalColumns: new[] { "UsuariaId", "Id" },
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // os convênios cadastrados pelas contas não cabem nos dois fixos de antes: para voltar, restaure o backup
            throw new NotSupportedException("Esta atualização não pode ser desfeita. Restaure o backup anterior a ela.");
        }
    }
}
