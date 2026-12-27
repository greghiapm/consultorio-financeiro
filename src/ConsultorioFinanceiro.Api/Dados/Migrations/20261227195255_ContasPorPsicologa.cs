using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace ConsultorioFinanceiro.Api.Dados.Migrations
{
    /// <inheritdoc />
    public partial class ContasPorPsicologa : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Alocacoes_Cobrancas_CobrancaId",
                table: "Alocacoes");

            migrationBuilder.DropForeignKey(
                name: "FK_Alocacoes_Recebimentos_RecebimentoId",
                table: "Alocacoes");

            migrationBuilder.DropForeignKey(
                name: "FK_Avaliacoes_Pacientes_PacienteId",
                table: "Avaliacoes");

            migrationBuilder.DropForeignKey(
                name: "FK_Cobrancas_Avaliacoes_AvaliacaoId",
                table: "Cobrancas");

            migrationBuilder.DropForeignKey(
                name: "FK_Cobrancas_Pacientes_PacienteId",
                table: "Cobrancas");

            migrationBuilder.DropForeignKey(
                name: "FK_Cobrancas_Sessoes_SessaoId",
                table: "Cobrancas");

            migrationBuilder.DropForeignKey(
                name: "FK_Recebimentos_Pacientes_PacienteId",
                table: "Recebimentos");

            migrationBuilder.DropForeignKey(
                name: "FK_Sessoes_Pacientes_PacienteId",
                table: "Sessoes");

            migrationBuilder.DropPrimaryKey(
                name: "PK_VencimentosDeConvenio",
                table: "VencimentosDeConvenio");

            migrationBuilder.DropIndex(
                name: "IX_Sessoes_Data",
                table: "Sessoes");

            migrationBuilder.DropIndex(
                name: "IX_Regras_Modalidade_Tipo_VigenteDesde",
                table: "Regras");

            migrationBuilder.DropIndex(
                name: "IX_Recebimentos_Data",
                table: "Recebimentos");

            migrationBuilder.DropIndex(
                name: "IX_Recebimentos_PacienteId",
                table: "Recebimentos");

            migrationBuilder.DropIndex(
                name: "IX_Pacientes_NomeBusca",
                table: "Pacientes");

            migrationBuilder.DropIndex(
                name: "IX_Cobrancas_AvaliacaoId",
                table: "Cobrancas");

            migrationBuilder.DropIndex(
                name: "IX_Cobrancas_Competencia",
                table: "Cobrancas");

            migrationBuilder.DropIndex(
                name: "IX_Cobrancas_SessaoId",
                table: "Cobrancas");

            migrationBuilder.DropIndex(
                name: "IX_Cobrancas_Vencimento",
                table: "Cobrancas");

            migrationBuilder.DropIndex(
                name: "IX_Avaliacoes_PacienteId",
                table: "Avaliacoes");

            migrationBuilder.DropIndex(
                name: "IX_Alocacoes_CobrancaId",
                table: "Alocacoes");

            migrationBuilder.AddColumn<int>(
                name: "UsuariaId",
                table: "VencimentosDeConvenio",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "UsuariaId",
                table: "Sessoes",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "UsuariaId",
                table: "Regras",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "UsuariaId",
                table: "Recebimentos",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "UsuariaId",
                table: "Pacientes",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "UsuariaId",
                table: "Cobrancas",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "UsuariaId",
                table: "Avaliacoes",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "UsuariaId",
                table: "Alocacoes",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);

            // os registros que já existem são da primeira conta (até aqui o sistema era de uma usuária só). Banco
            // sem conta, recém-criado: a tabela de valores semeada pelas migrações anteriores sai, e cada conta nova
            // recebe a sua ao ser criada. Os valores reajustados de quem já usa o sistema continuam
            migrationBuilder.Sql("DELETE FROM Regras WHERE NOT EXISTS (SELECT 1 FROM Usuarias);");
            foreach (var tabela in new[] { "Pacientes", "Sessoes", "Avaliacoes", "Cobrancas", "Recebimentos", "Alocacoes", "VencimentosDeConvenio", "Regras" })
                migrationBuilder.Sql($"UPDATE {tabela} SET UsuariaId = (SELECT MIN(Id) FROM Usuarias);");

            // as tabelas são recriadas com chaves estrangeiras compostas (conta, id); ao copiar os registros, o SQLite
            // exige que a tabela antiga já tenha esse par único. Os índices somem junto com a tabela antiga
            foreach (var tabela in new[] { "Pacientes", "Sessoes", "Avaliacoes", "Cobrancas", "Recebimentos" })
                migrationBuilder.Sql($"CREATE UNIQUE INDEX IX_Migracao_{tabela}_UsuariaId_Id ON {tabela} (UsuariaId, Id);");

            migrationBuilder.AddPrimaryKey(
                name: "PK_VencimentosDeConvenio",
                table: "VencimentosDeConvenio",
                columns: new[] { "UsuariaId", "Convenio" });

            migrationBuilder.AddUniqueConstraint(
                name: "AK_Sessoes_UsuariaId_Id",
                table: "Sessoes",
                columns: new[] { "UsuariaId", "Id" });

            migrationBuilder.AddUniqueConstraint(
                name: "AK_Recebimentos_UsuariaId_Id",
                table: "Recebimentos",
                columns: new[] { "UsuariaId", "Id" });

            migrationBuilder.AddUniqueConstraint(
                name: "AK_Pacientes_UsuariaId_Id",
                table: "Pacientes",
                columns: new[] { "UsuariaId", "Id" });

            migrationBuilder.AddUniqueConstraint(
                name: "AK_Cobrancas_UsuariaId_Id",
                table: "Cobrancas",
                columns: new[] { "UsuariaId", "Id" });

            migrationBuilder.AddUniqueConstraint(
                name: "AK_Avaliacoes_UsuariaId_Id",
                table: "Avaliacoes",
                columns: new[] { "UsuariaId", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_Sessoes_UsuariaId_Data",
                table: "Sessoes",
                columns: new[] { "UsuariaId", "Data" });

            migrationBuilder.CreateIndex(
                name: "IX_Sessoes_UsuariaId_PacienteId",
                table: "Sessoes",
                columns: new[] { "UsuariaId", "PacienteId" });

            migrationBuilder.CreateIndex(
                name: "IX_Regras_UsuariaId_Modalidade_Tipo_VigenteDesde",
                table: "Regras",
                columns: new[] { "UsuariaId", "Modalidade", "Tipo", "VigenteDesde" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Recebimentos_UsuariaId_Data",
                table: "Recebimentos",
                columns: new[] { "UsuariaId", "Data" });

            migrationBuilder.CreateIndex(
                name: "IX_Recebimentos_UsuariaId_PacienteId",
                table: "Recebimentos",
                columns: new[] { "UsuariaId", "PacienteId" });

            migrationBuilder.CreateIndex(
                name: "IX_Pacientes_UsuariaId_NomeBusca",
                table: "Pacientes",
                columns: new[] { "UsuariaId", "NomeBusca" });

            migrationBuilder.CreateIndex(
                name: "IX_Cobrancas_UsuariaId_AvaliacaoId",
                table: "Cobrancas",
                columns: new[] { "UsuariaId", "AvaliacaoId" });

            migrationBuilder.CreateIndex(
                name: "IX_Cobrancas_UsuariaId_Competencia",
                table: "Cobrancas",
                columns: new[] { "UsuariaId", "Competencia" });

            migrationBuilder.CreateIndex(
                name: "IX_Cobrancas_UsuariaId_PacienteId",
                table: "Cobrancas",
                columns: new[] { "UsuariaId", "PacienteId" });

            migrationBuilder.CreateIndex(
                name: "IX_Cobrancas_UsuariaId_SessaoId",
                table: "Cobrancas",
                columns: new[] { "UsuariaId", "SessaoId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Cobrancas_UsuariaId_Vencimento",
                table: "Cobrancas",
                columns: new[] { "UsuariaId", "Vencimento" });

            migrationBuilder.CreateIndex(
                name: "IX_Avaliacoes_UsuariaId_PacienteId",
                table: "Avaliacoes",
                columns: new[] { "UsuariaId", "PacienteId" });

            migrationBuilder.CreateIndex(
                name: "IX_Alocacoes_UsuariaId_CobrancaId",
                table: "Alocacoes",
                columns: new[] { "UsuariaId", "CobrancaId" });

            migrationBuilder.CreateIndex(
                name: "IX_Alocacoes_UsuariaId_RecebimentoId",
                table: "Alocacoes",
                columns: new[] { "UsuariaId", "RecebimentoId" });

            migrationBuilder.AddForeignKey(
                name: "FK_Alocacoes_Cobrancas_UsuariaId_CobrancaId",
                table: "Alocacoes",
                columns: new[] { "UsuariaId", "CobrancaId" },
                principalTable: "Cobrancas",
                principalColumns: new[] { "UsuariaId", "Id" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Alocacoes_Recebimentos_UsuariaId_RecebimentoId",
                table: "Alocacoes",
                columns: new[] { "UsuariaId", "RecebimentoId" },
                principalTable: "Recebimentos",
                principalColumns: new[] { "UsuariaId", "Id" },
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_Alocacoes_Usuarias_UsuariaId",
                table: "Alocacoes",
                column: "UsuariaId",
                principalTable: "Usuarias",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Avaliacoes_Pacientes_UsuariaId_PacienteId",
                table: "Avaliacoes",
                columns: new[] { "UsuariaId", "PacienteId" },
                principalTable: "Pacientes",
                principalColumns: new[] { "UsuariaId", "Id" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Avaliacoes_Usuarias_UsuariaId",
                table: "Avaliacoes",
                column: "UsuariaId",
                principalTable: "Usuarias",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Cobrancas_Avaliacoes_UsuariaId_AvaliacaoId",
                table: "Cobrancas",
                columns: new[] { "UsuariaId", "AvaliacaoId" },
                principalTable: "Avaliacoes",
                principalColumns: new[] { "UsuariaId", "Id" },
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_Cobrancas_Pacientes_UsuariaId_PacienteId",
                table: "Cobrancas",
                columns: new[] { "UsuariaId", "PacienteId" },
                principalTable: "Pacientes",
                principalColumns: new[] { "UsuariaId", "Id" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Cobrancas_Sessoes_UsuariaId_SessaoId",
                table: "Cobrancas",
                columns: new[] { "UsuariaId", "SessaoId" },
                principalTable: "Sessoes",
                principalColumns: new[] { "UsuariaId", "Id" },
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_Cobrancas_Usuarias_UsuariaId",
                table: "Cobrancas",
                column: "UsuariaId",
                principalTable: "Usuarias",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Pacientes_Usuarias_UsuariaId",
                table: "Pacientes",
                column: "UsuariaId",
                principalTable: "Usuarias",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Recebimentos_Pacientes_UsuariaId_PacienteId",
                table: "Recebimentos",
                columns: new[] { "UsuariaId", "PacienteId" },
                principalTable: "Pacientes",
                principalColumns: new[] { "UsuariaId", "Id" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Recebimentos_Usuarias_UsuariaId",
                table: "Recebimentos",
                column: "UsuariaId",
                principalTable: "Usuarias",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Regras_Usuarias_UsuariaId",
                table: "Regras",
                column: "UsuariaId",
                principalTable: "Usuarias",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Sessoes_Pacientes_UsuariaId_PacienteId",
                table: "Sessoes",
                columns: new[] { "UsuariaId", "PacienteId" },
                principalTable: "Pacientes",
                principalColumns: new[] { "UsuariaId", "Id" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Sessoes_Usuarias_UsuariaId",
                table: "Sessoes",
                column: "UsuariaId",
                principalTable: "Usuarias",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_VencimentosDeConvenio_Usuarias_UsuariaId",
                table: "VencimentosDeConvenio",
                column: "UsuariaId",
                principalTable: "Usuarias",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // volta a ser de uma usuária só: ficam apenas os registros da primeira conta
            foreach (var tabela in new[] { "Alocacoes", "Cobrancas", "Recebimentos", "Avaliacoes", "Sessoes", "Pacientes", "Regras", "VencimentosDeConvenio" })
                migrationBuilder.Sql($"DELETE FROM {tabela} WHERE UsuariaId <> (SELECT MIN(Id) FROM Usuarias);");

            migrationBuilder.DropForeignKey(
                name: "FK_Alocacoes_Cobrancas_UsuariaId_CobrancaId",
                table: "Alocacoes");

            migrationBuilder.DropForeignKey(
                name: "FK_Alocacoes_Recebimentos_UsuariaId_RecebimentoId",
                table: "Alocacoes");

            migrationBuilder.DropForeignKey(
                name: "FK_Alocacoes_Usuarias_UsuariaId",
                table: "Alocacoes");

            migrationBuilder.DropForeignKey(
                name: "FK_Avaliacoes_Pacientes_UsuariaId_PacienteId",
                table: "Avaliacoes");

            migrationBuilder.DropForeignKey(
                name: "FK_Avaliacoes_Usuarias_UsuariaId",
                table: "Avaliacoes");

            migrationBuilder.DropForeignKey(
                name: "FK_Cobrancas_Avaliacoes_UsuariaId_AvaliacaoId",
                table: "Cobrancas");

            migrationBuilder.DropForeignKey(
                name: "FK_Cobrancas_Pacientes_UsuariaId_PacienteId",
                table: "Cobrancas");

            migrationBuilder.DropForeignKey(
                name: "FK_Cobrancas_Sessoes_UsuariaId_SessaoId",
                table: "Cobrancas");

            migrationBuilder.DropForeignKey(
                name: "FK_Cobrancas_Usuarias_UsuariaId",
                table: "Cobrancas");

            migrationBuilder.DropForeignKey(
                name: "FK_Pacientes_Usuarias_UsuariaId",
                table: "Pacientes");

            migrationBuilder.DropForeignKey(
                name: "FK_Recebimentos_Pacientes_UsuariaId_PacienteId",
                table: "Recebimentos");

            migrationBuilder.DropForeignKey(
                name: "FK_Recebimentos_Usuarias_UsuariaId",
                table: "Recebimentos");

            migrationBuilder.DropForeignKey(
                name: "FK_Regras_Usuarias_UsuariaId",
                table: "Regras");

            migrationBuilder.DropForeignKey(
                name: "FK_Sessoes_Pacientes_UsuariaId_PacienteId",
                table: "Sessoes");

            migrationBuilder.DropForeignKey(
                name: "FK_Sessoes_Usuarias_UsuariaId",
                table: "Sessoes");

            migrationBuilder.DropForeignKey(
                name: "FK_VencimentosDeConvenio_Usuarias_UsuariaId",
                table: "VencimentosDeConvenio");

            migrationBuilder.DropPrimaryKey(
                name: "PK_VencimentosDeConvenio",
                table: "VencimentosDeConvenio");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_Sessoes_UsuariaId_Id",
                table: "Sessoes");

            migrationBuilder.DropIndex(
                name: "IX_Sessoes_UsuariaId_Data",
                table: "Sessoes");

            migrationBuilder.DropIndex(
                name: "IX_Sessoes_UsuariaId_PacienteId",
                table: "Sessoes");

            migrationBuilder.DropIndex(
                name: "IX_Regras_UsuariaId_Modalidade_Tipo_VigenteDesde",
                table: "Regras");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_Recebimentos_UsuariaId_Id",
                table: "Recebimentos");

            migrationBuilder.DropIndex(
                name: "IX_Recebimentos_UsuariaId_Data",
                table: "Recebimentos");

            migrationBuilder.DropIndex(
                name: "IX_Recebimentos_UsuariaId_PacienteId",
                table: "Recebimentos");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_Pacientes_UsuariaId_Id",
                table: "Pacientes");

            migrationBuilder.DropIndex(
                name: "IX_Pacientes_UsuariaId_NomeBusca",
                table: "Pacientes");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_Cobrancas_UsuariaId_Id",
                table: "Cobrancas");

            migrationBuilder.DropIndex(
                name: "IX_Cobrancas_UsuariaId_AvaliacaoId",
                table: "Cobrancas");

            migrationBuilder.DropIndex(
                name: "IX_Cobrancas_UsuariaId_Competencia",
                table: "Cobrancas");

            migrationBuilder.DropIndex(
                name: "IX_Cobrancas_UsuariaId_PacienteId",
                table: "Cobrancas");

            migrationBuilder.DropIndex(
                name: "IX_Cobrancas_UsuariaId_SessaoId",
                table: "Cobrancas");

            migrationBuilder.DropIndex(
                name: "IX_Cobrancas_UsuariaId_Vencimento",
                table: "Cobrancas");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_Avaliacoes_UsuariaId_Id",
                table: "Avaliacoes");

            migrationBuilder.DropIndex(
                name: "IX_Avaliacoes_UsuariaId_PacienteId",
                table: "Avaliacoes");

            migrationBuilder.DropIndex(
                name: "IX_Alocacoes_UsuariaId_CobrancaId",
                table: "Alocacoes");

            migrationBuilder.DropIndex(
                name: "IX_Alocacoes_UsuariaId_RecebimentoId",
                table: "Alocacoes");

            migrationBuilder.DropColumn(
                name: "UsuariaId",
                table: "VencimentosDeConvenio");

            migrationBuilder.DropColumn(
                name: "UsuariaId",
                table: "Sessoes");

            migrationBuilder.DropColumn(
                name: "UsuariaId",
                table: "Regras");

            migrationBuilder.DropColumn(
                name: "UsuariaId",
                table: "Recebimentos");

            migrationBuilder.DropColumn(
                name: "UsuariaId",
                table: "Pacientes");

            migrationBuilder.DropColumn(
                name: "UsuariaId",
                table: "Cobrancas");

            migrationBuilder.DropColumn(
                name: "UsuariaId",
                table: "Avaliacoes");

            migrationBuilder.DropColumn(
                name: "UsuariaId",
                table: "Alocacoes");

            migrationBuilder.AddPrimaryKey(
                name: "PK_VencimentosDeConvenio",
                table: "VencimentosDeConvenio",
                column: "Convenio");

            migrationBuilder.CreateIndex(
                name: "IX_Sessoes_Data",
                table: "Sessoes",
                column: "Data");

            migrationBuilder.CreateIndex(
                name: "IX_Regras_Modalidade_Tipo_VigenteDesde",
                table: "Regras",
                columns: new[] { "Modalidade", "Tipo", "VigenteDesde" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Recebimentos_Data",
                table: "Recebimentos",
                column: "Data");

            migrationBuilder.CreateIndex(
                name: "IX_Recebimentos_PacienteId",
                table: "Recebimentos",
                column: "PacienteId");

            migrationBuilder.CreateIndex(
                name: "IX_Pacientes_NomeBusca",
                table: "Pacientes",
                column: "NomeBusca");

            migrationBuilder.CreateIndex(
                name: "IX_Cobrancas_AvaliacaoId",
                table: "Cobrancas",
                column: "AvaliacaoId");

            migrationBuilder.CreateIndex(
                name: "IX_Cobrancas_Competencia",
                table: "Cobrancas",
                column: "Competencia");

            migrationBuilder.CreateIndex(
                name: "IX_Cobrancas_SessaoId",
                table: "Cobrancas",
                column: "SessaoId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Cobrancas_Vencimento",
                table: "Cobrancas",
                column: "Vencimento");

            migrationBuilder.CreateIndex(
                name: "IX_Avaliacoes_PacienteId",
                table: "Avaliacoes",
                column: "PacienteId");

            migrationBuilder.CreateIndex(
                name: "IX_Alocacoes_CobrancaId",
                table: "Alocacoes",
                column: "CobrancaId");

            migrationBuilder.AddForeignKey(
                name: "FK_Alocacoes_Cobrancas_CobrancaId",
                table: "Alocacoes",
                column: "CobrancaId",
                principalTable: "Cobrancas",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Alocacoes_Recebimentos_RecebimentoId",
                table: "Alocacoes",
                column: "RecebimentoId",
                principalTable: "Recebimentos",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_Avaliacoes_Pacientes_PacienteId",
                table: "Avaliacoes",
                column: "PacienteId",
                principalTable: "Pacientes",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Cobrancas_Avaliacoes_AvaliacaoId",
                table: "Cobrancas",
                column: "AvaliacaoId",
                principalTable: "Avaliacoes",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_Cobrancas_Pacientes_PacienteId",
                table: "Cobrancas",
                column: "PacienteId",
                principalTable: "Pacientes",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Cobrancas_Sessoes_SessaoId",
                table: "Cobrancas",
                column: "SessaoId",
                principalTable: "Sessoes",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_Recebimentos_Pacientes_PacienteId",
                table: "Recebimentos",
                column: "PacienteId",
                principalTable: "Pacientes",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Sessoes_Pacientes_PacienteId",
                table: "Sessoes",
                column: "PacienteId",
                principalTable: "Pacientes",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }
    }
}
