using System.Security.Claims;
using ConsultorioFinanceiro.Api.Acesso;
using ConsultorioFinanceiro.Api.Backups;
using ConsultorioFinanceiro.Api.Dados;
using ConsultorioFinanceiro.Api.Dominio;
using ConsultorioFinanceiro.Api.Planilhas;
using ConsultorioFinanceiro.Contratos;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace ConsultorioFinanceiro.Api.Endpoints;

/// <summary>Backup, registro de alterações e os direitos do paciente sobre os próprios dados.</summary>
public static class ProtecaoEndpoints
{
    public const int PorPagina = 30;

    public static void MapProtecao(this IEndpointRouteBuilder app)
    {
        var protecao = app.MapGroup("/api").WithTags("Proteção dos dados");
        protecao.MapGet("/backup", (ServicoDeBackup backup) => TypedResults.Ok(backup.Situacao())).WithSummary("Quando foi o último backup");
        protecao.MapPost("/backup/baixar", Baixar).ExigirAutenticacaoRecente().WithSummary("Baixa uma cópia do banco, feita na hora");
        protecao.MapPost("/alteracoes/buscar", Alteracoes).WithSummary("O que mudou em valores, recebimentos e exclusões");
        protecao.MapPost("/pacientes/{id:int}/exportar", Exportar).ExigirAutenticacaoRecente().WithSummary("Planilha só com os dados de um paciente");
        protecao.MapPost("/pacientes/{id:int}/anonimizar", Anonimizar).ExigirAutenticacaoRecente()
            .WithSummary("Apaga a identificação do paciente e mantém os valores. Não pode ser desfeito");
    }

    private static async Task<FileContentHttpResult> Baixar(
        ServicoDeBackup backup, Calendario calendario, RegistroDeSeguranca registro, ClaimsPrincipal usuaria, CancellationToken ct)
    {
        var copia = await backup.CopiarAgoraAsync(ct);
        await registro.RegistrarAsync(TiposDeEvento.Exportacao, usuaria.Id(), "backup", ct);
        return TypedResults.File(copia, "application/octet-stream", $"backup-{calendario.Hoje:yyyy-MM-dd}.db");
    }

    private static async Task<Ok<PaginaResponse<AlteracaoResponse>>> Alteracoes(
        BuscarAlteracoesRequest pedido, FinanceiroDbContext db, CancellationToken ct)
    {
        var consulta = db.Alteracoes.AsNoTracking();
        if (pedido.Assunto is { } assunto)
            consulta = consulta.Where(a => a.Assunto == assunto);
        if (pedido.PacienteId is { } paciente)
            consulta = consulta.Where(a => a.PacienteId == paciente);
        var total = await consulta.CountAsync(ct);
        var itens = await consulta.OrderByDescending(a => a.Id).Skip((pedido.Pagina - 1) * PorPagina).Take(PorPagina)
            .Select(a => new AlteracaoResponse(a.Id, a.OcorridaEmUtc, a.Assunto, a.Acao, a.RegistroId, a.PacienteId,
                db.Pacientes.Where(p => p.Id == a.PacienteId).Select(p => p.Nome).FirstOrDefault(), a.Campo, a.De, a.Para))
            .ToListAsync(ct);
        return TypedResults.Ok(new PaginaResponse<AlteracaoResponse>(itens, total, pedido.Pagina, Math.Max(1, (total + PorPagina - 1) / PorPagina)));
    }

    private static async Task<Results<FileContentHttpResult, ProblemHttpResult>> Exportar(
        int id, FinanceiroDbContext db, Calendario calendario, RegistroDeSeguranca registro, ClaimsPrincipal usuaria, CancellationToken ct)
    {
        if (!await db.Pacientes.AnyAsync(p => p.Id == id, ct))
            return Respostas.NaoEncontrado("Paciente não encontrado.");
        var arquivo = await Exportador.ExportarAsync(db, calendario.Hoje, ano: null, pacienteId: id, ct);
        await registro.RegistrarAsync(TiposDeEvento.Exportacao, usuaria.Id(), $"paciente id={id}", ct);
        return TypedResults.File(arquivo, Exportador.TipoXlsx, $"paciente-{id}.xlsx"); // o número, e não o nome, no nome do arquivo
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> Anonimizar(
        int id, FinanceiroDbContext db, TimeProvider relogio, RegistroDeSeguranca registro, ClaimsPrincipal usuaria, CancellationToken ct)
    {
        if (await db.Pacientes.FindAsync([id], ct) is not { } paciente)
            return Respostas.NaoEncontrado("Paciente não encontrado.");
        if (paciente.AnonimizadoEmUtc is not null)
            return PacientesEndpoints.JaAnonimizado();
        paciente.Anonimizar(relogio.GetUtcNow().UtcDateTime);
        await db.SaveChangesAsync(ct);
        // o SQLite deixa o texto antigo em espaços livres do arquivo até alguém reescrevê-los
        await db.Database.ExecuteSqlRawAsync("VACUUM", ct);
        await db.Database.ExecuteSqlRawAsync("PRAGMA wal_checkpoint(TRUNCATE)", ct);
        await registro.RegistrarAsync(TiposDeEvento.Anonimizacao, usuaria.Id(), $"paciente id={id}", ct);
        return TypedResults.NoContent();
    }

    internal static int? Id(this ClaimsPrincipal usuaria) =>
        int.TryParse(usuaria.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : null;
}
