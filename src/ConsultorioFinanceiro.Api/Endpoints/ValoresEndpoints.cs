using ConsultorioFinanceiro.Api.Acesso;
using ConsultorioFinanceiro.Api.Dados;
using ConsultorioFinanceiro.Api.Dominio;
using ConsultorioFinanceiro.Contratos;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace ConsultorioFinanceiro.Api.Endpoints;

public static class ValoresEndpoints
{
    public static void MapValores(this IEndpointRouteBuilder app)
    {
        var valores = app.MapGroup("/api/valores").WithTags("Valores dos convênios");
        valores.MapGet("/", Listar).WithSummary("Valor atual e histórico de cada tipo de atendimento dos convênios");
        valores.MapPost("/", Reajustar).WithSummary("Registra um valor novo a partir de uma data. O anterior continua no histórico");
        valores.MapDelete("/{id:int}", Desfazer).Exclusao("valor").WithSummary("Desfaz o reajuste mais recente de um tipo de atendimento");
    }

    private static async Task<Ok<List<TabelaDeValorResponse>>> Listar(
        FinanceiroDbContext db, Calendario calendario, CancellationToken ct)
    {
        var tipos = await db.TiposDeConvenio.AsNoTracking()
            .OrderBy(t => t.Convenio!.Nome).ThenBy(t => t.ConvenioId).ThenBy(t => t.Id)
            .Select(t => new { t.Id, t.Nome, t.ConvenioId, Convenio = t.Convenio!.Nome }).ToListAsync(ct);
        var regras = (await db.Regras.AsNoTracking().ToListAsync(ct)).ToLookup(r => r.TipoId);
        return TypedResults.Ok(tipos.ConvertAll(t =>
        {
            var doTipo = regras[t.Id].OrderByDescending(r => r.VigenteDesde).ToList();
            var vigente = Vigencia.Em(calendario.Hoje, doTipo, r => r.VigenteDesde) ?? doTipo[^1];
            return new TabelaDeValorResponse(t.ConvenioId, t.Convenio, t.Id, t.Nome, vigente.Id, [.. doTipo.Select(Resposta)]);
        }));
    }

    private static async Task<Results<Created<ValorResponse>, ValidationProblem>> Reajustar(
        NovoValorRequest pedido, FinanceiroDbContext db, CancellationToken ct)
    {
        if (await DoTipo(db, pedido.TipoId!.Value).FirstOrDefaultAsync(ct) is not { } ultima)
            return Respostas.Invalido(nameof(pedido.TipoId), "Tipo de atendimento não encontrado.");
        if (pedido.VigenteDesde <= ultima.VigenteDesde)
            return Respostas.Invalido(nameof(pedido.VigenteDesde),
                $"O início precisa ser depois de {ultima.VigenteDesde:dd'/'MM'/'yyyy}, data do valor mais recente.");

        var regra = new RegraDeValor
        {
            TipoId = ultima.TipoId,
            BrutoCentavos = pedido.BrutoCentavos!.Value,
            Percentual = pedido.Percentual!.Value,
            VigenteDesde = pedido.VigenteDesde!.Value,
        };
        db.Regras.Add(regra);
        await db.SaveChangesAsync(ct);
        return TypedResults.Created($"/api/valores/{regra.Id}", Resposta(regra));
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> Desfazer(int id, FinanceiroDbContext db, CancellationToken ct)
    {
        if (await db.Regras.FindAsync([id], ct) is not { } regra)
            return Respostas.NaoEncontrado("Valor não encontrado.");
        var doTipo = await DoTipo(db, regra.TipoId).Take(2).ToListAsync(ct);
        if (doTipo.Count < 2 || doTipo[0].Id != id)
            return Respostas.Conflito("Só o reajuste mais recente pode ser desfeito.");
        db.Regras.Remove(regra);
        await db.SaveChangesAsync(ct);
        return TypedResults.NoContent();
    }

    private static IQueryable<RegraDeValor> DoTipo(FinanceiroDbContext db, int tipoId) =>
        db.Regras.Where(r => r.TipoId == tipoId).OrderByDescending(r => r.VigenteDesde);

    private static ValorResponse Resposta(RegraDeValor r)
    {
        var valor = CalculoDeValor.Calcular(r.BrutoCentavos, r.Percentual);
        return new(r.Id, valor.Bruto, valor.Percentual, valor.Desconto, valor.Liquido, r.VigenteDesde);
    }
}
