using ConsultorioFinanceiro.Api.Dados;
using ConsultorioFinanceiro.Api.Dominio;
using ConsultorioFinanceiro.Contratos;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace ConsultorioFinanceiro.Api.Endpoints;

public static class PacientesEndpoints
{
    public const int PorPagina = 30;

    public static void MapPacientes(this IEndpointRouteBuilder app)
    {
        var pacientes = app.MapGroup("/api/pacientes").WithTags("Pacientes");
        pacientes.MapPost("/buscar", Buscar).WithSummary("Busca por nome, com filtros e paginação");
        pacientes.MapGet("/recentes", Recentes).WithSummary("Ativos com sessão registrada há menos tempo, para o lançamento rápido");
        pacientes.MapGet("/{id:int}", Ver).WithSummary("Cadastro completo");
        pacientes.MapPost("/", Criar).WithSummary("Cadastra um paciente");
        pacientes.MapPut("/{id:int}", Alterar).WithSummary("Altera o cadastro");
        pacientes.MapPut("/{id:int}/situacao", MudarSituacao).WithSummary("Inativa ou reativa. Paciente não é apagado");
    }

    private static async Task<Ok<PaginaResponse<PacienteResumo>>> Buscar(
        BuscarPacientesRequest pedido, FinanceiroDbContext db, CancellationToken ct)
    {
        var consulta = db.Pacientes.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(pedido.Nome))
        {
            var nome = Paciente.ParaBusca(pedido.Nome);
            consulta = consulta.Where(p => p.NomeBusca.Contains(nome));
        }
        if (pedido.Modalidade is { } modalidade)
            consulta = consulta.Where(p => p.Modalidade == modalidade);
        if (pedido.Ativo is { } ativo)
            consulta = consulta.Where(p => p.Ativo == ativo);

        var total = await consulta.CountAsync(ct);
        var itens = await consulta.OrderBy(p => p.NomeBusca).ThenBy(p => p.Id)
            .Skip((pedido.Pagina - 1) * PorPagina).Take(PorPagina)
            .Select(Resumo).ToListAsync(ct);
        return TypedResults.Ok(new PaginaResponse<PacienteResumo>(
            itens, total, pedido.Pagina, Math.Max(1, (total + PorPagina - 1) / PorPagina)));
    }

    private static async Task<Ok<List<PacienteResumo>>> Recentes(FinanceiroDbContext db, CancellationToken ct) =>
        TypedResults.Ok(await db.Pacientes.AsNoTracking().Where(p => p.Ativo)
            .OrderByDescending(p => db.Sessoes.Where(s => s.PacienteId == p.Id).Max(s => (int?)s.Id))
            .ThenBy(p => p.NomeBusca).ThenBy(p => p.Id)
            .Take(8)
            .Select(Resumo).ToListAsync(ct));

    private static readonly System.Linq.Expressions.Expression<Func<Paciente, PacienteResumo>> Resumo = p => new PacienteResumo(
        p.Id, p.Nome, p.Modalidade, p.ConvenioId, p.Convenio == null ? null : p.Convenio.Nome, p.ValorCentavos, p.ContratoAssinado, p.Ativo);

    private static async Task<Results<Ok<PacienteResponse>, ProblemHttpResult>> Ver(
        int id, FinanceiroDbContext db, CancellationToken ct) =>
        await db.Pacientes.Include(p => p.Convenio).SingleOrDefaultAsync(p => p.Id == id, ct) is { } paciente
            ? TypedResults.Ok(Resposta(paciente)) : NaoEncontrado();

    private static async Task<Results<Created<PacienteResponse>, ValidationProblem>> Criar(
        PacienteRequest pedido, FinanceiroDbContext db, Calendario calendario, CancellationToken ct)
    {
        if (ContratoNoFuturo(pedido, calendario) is { } erro)
            return erro;
        var paciente = new Paciente { Nome = "", NomeBusca = "" };
        if (await ConferirConvenioAsync(paciente, pedido, db, ct) is { } semConvenio)
            return semConvenio;
        Preencher(paciente, pedido);
        db.Pacientes.Add(paciente);
        await db.SaveChangesAsync(ct);
        return TypedResults.Created($"/api/pacientes/{paciente.Id}", Resposta(paciente));
    }

    private static async Task<Results<Ok<PacienteResponse>, ValidationProblem, ProblemHttpResult>> Alterar(
        int id, PacienteRequest pedido, FinanceiroDbContext db, Calendario calendario, CancellationToken ct)
    {
        if (ContratoNoFuturo(pedido, calendario) is { } erro)
            return erro;
        if (await db.Pacientes.Include(p => p.Convenio).SingleOrDefaultAsync(p => p.Id == id, ct) is not { } paciente)
            return NaoEncontrado();
        if (await ConferirConvenioAsync(paciente, pedido, db, ct) is { } semConvenio)
            return semConvenio;
        Preencher(paciente, pedido);
        await db.SaveChangesAsync(ct);
        return TypedResults.Ok(Resposta(paciente));
    }

    private static async Task<Results<Ok<PacienteResponse>, ProblemHttpResult>> MudarSituacao(
        int id, SituacaoRequest pedido, FinanceiroDbContext db, CancellationToken ct)
    {
        if (await db.Pacientes.Include(p => p.Convenio).SingleOrDefaultAsync(p => p.Id == id, ct) is not { } paciente)
            return NaoEncontrado();
        paciente.Ativo = pedido.Ativo;
        await db.SaveChangesAsync(ct);
        return TypedResults.Ok(Resposta(paciente));
    }

    private static ProblemHttpResult NaoEncontrado() => Respostas.NaoEncontrado("Paciente não encontrado.");

    internal static ValidationProblem? ContratoNoFuturo(PacienteRequest pedido, Calendario calendario) =>
        pedido.ContratoAssinado && pedido.ContratoData > calendario.Hoje
            ? Respostas.Invalido(nameof(pedido.ContratoData), "A data do contrato não pode ser no futuro.")
            : null;

    /// <summary>
    /// O convênio precisa ser desta conta e estar ativo; um convênio inativo só continua no paciente que já o tinha.
    /// </summary>
    private static async Task<ValidationProblem?> ConferirConvenioAsync(
        Paciente paciente, PacienteRequest pedido, FinanceiroDbContext db, CancellationToken ct)
    {
        if (pedido.Modalidade != Modalidade.Convenio)
            return null;
        // FindAsync deixa o convênio no contexto: ao gravar, o EF liga o paciente a ele
        if (await db.Convenios.FindAsync([pedido.ConvenioId!.Value], ct) is not { } convenio
            || (!convenio.Ativo && paciente.ConvenioId != convenio.Id))
            return Respostas.Invalido(nameof(pedido.ConvenioId), "Convênio não encontrado ou inativo.");
        return null;
    }

    internal static void Preencher(Paciente paciente, PacienteRequest pedido)
    {
        paciente.Nome = pedido.Nome!.Trim();
        paciente.NomeBusca = Paciente.ParaBusca(paciente.Nome);
        paciente.Contato = Limpar(pedido.Contato);
        paciente.Modalidade = pedido.Modalidade!.Value;
        paciente.ConvenioId = paciente.Modalidade == Modalidade.Convenio ? pedido.ConvenioId : null;
        paciente.ValorCentavos = paciente.Modalidade is Modalidade.Particular or Modalidade.Social ? pedido.ValorCentavos : null;
        paciente.Forma = pedido.Forma;
        paciente.Periodicidade = pedido.Periodicidade;
        paciente.DiaVencimento = pedido.DiaVencimento;
        paciente.ContratoAssinado = pedido.ContratoAssinado;
        paciente.ContratoData = pedido.ContratoAssinado ? pedido.ContratoData : null;
        paciente.Observacoes = Limpar(pedido.Observacoes);
    }

    private static string? Limpar(string? texto) => string.IsNullOrWhiteSpace(texto) ? null : texto.Trim();

    private static PacienteResponse Resposta(Paciente p) => new(
        p.Id, p.Nome, p.Contato, p.Modalidade, p.ConvenioId, p.Convenio?.Nome, p.ValorCentavos, p.Forma, p.Periodicidade, p.DiaVencimento,
        p.ContratoAssinado, p.ContratoData, p.Observacoes, p.Ativo);
}
