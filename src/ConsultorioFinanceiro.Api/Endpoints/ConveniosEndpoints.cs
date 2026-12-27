using ConsultorioFinanceiro.Api.Dados;
using ConsultorioFinanceiro.Api.Dominio;
using ConsultorioFinanceiro.Contratos;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace ConsultorioFinanceiro.Api.Endpoints;

/// <summary>Convênios da conta e os tipos de atendimento de cada um. Nada é apagado: o convênio sai de uso inativado.</summary>
public static class ConveniosEndpoints
{
    public static void MapConvenios(this IEndpointRouteBuilder app)
    {
        var convenios = app.MapGroup("/api/convenios").WithTags("Convênios");
        convenios.MapGet("/", Listar).WithSummary("Convênios da conta, com os tipos de atendimento");
        convenios.MapPost("/", Criar).WithSummary("Cadastra um convênio com os tipos de atendimento e o valor de cada um");
        convenios.MapPut("/{id:int}", Alterar).WithSummary("Muda nome, dia de pagamento ou situação. As sessões já registradas não mudam");
        convenios.MapPost("/{id:int}/tipos", NovoTipo).WithSummary("Acrescenta um tipo de atendimento, com o valor dele");
        convenios.MapPut("/tipos/{tipoId:int}", RenomearTipo).WithSummary("Muda o nome de um tipo de atendimento");
    }

    internal static Task<List<ConvenioResponse>> LerAsync(IQueryable<Convenio> consulta, CancellationToken ct) =>
        consulta.AsNoTracking().OrderBy(c => c.Nome).ThenBy(c => c.Id)
            .Select(c => new ConvenioResponse(c.Id, c.Nome, c.DiaVencimento, c.Ativo,
                c.Tipos.OrderBy(t => t.Id).Select(t => new TipoResponse(t.Id, t.Nome)).ToList()))
            .ToListAsync(ct);

    private static async Task<Ok<List<ConvenioResponse>>> Listar(FinanceiroDbContext db, CancellationToken ct) =>
        TypedResults.Ok(await LerAsync(db.Convenios, ct));

    private static async Task<Results<Created<ConvenioResponse>, ValidationProblem>> Criar(
        NovoConvenioRequest pedido, FinanceiroDbContext db, CancellationToken ct)
    {
        var nome = pedido.Nome!.Trim();
        if (await db.Convenios.AnyAsync(c => c.Nome == nome, ct))
            return Respostas.Invalido(nameof(pedido.Nome), "Já existe um convênio com este nome.");

        var convenio = new Convenio { Nome = nome, DiaVencimento = pedido.DiaVencimento, Ativo = pedido.Ativo };
        foreach (var novo in pedido.Tipos)
        {
            var tipo = new TipoDoConvenio { Nome = novo.Nome!.Trim(), Convenio = convenio };
            convenio.Tipos.Add(tipo);
            db.Regras.Add(PrimeiroValor(tipo, novo));
        }
        db.Convenios.Add(convenio);
        await db.SaveChangesAsync(ct);
        return TypedResults.Created($"/api/convenios/{convenio.Id}", (await LerAsync(db.Convenios.Where(c => c.Id == convenio.Id), ct)).Single());
    }

    private static async Task<Results<Ok<ConvenioResponse>, ValidationProblem, ProblemHttpResult>> Alterar(
        int id, ConvenioRequest pedido, FinanceiroDbContext db, CancellationToken ct)
    {
        if (await db.Convenios.FindAsync([id], ct) is not { } convenio)
            return NaoEncontrado();
        var nome = pedido.Nome!.Trim();
        if (await db.Convenios.AnyAsync(c => c.Nome == nome && c.Id != id, ct))
            return Respostas.Invalido(nameof(pedido.Nome), "Já existe um convênio com este nome.");
        (convenio.Nome, convenio.DiaVencimento, convenio.Ativo) = (nome, pedido.DiaVencimento, pedido.Ativo);
        await db.SaveChangesAsync(ct);
        return TypedResults.Ok((await LerAsync(db.Convenios.Where(c => c.Id == id), ct)).Single());
    }

    private static async Task<Results<Created<ConvenioResponse>, ValidationProblem, ProblemHttpResult>> NovoTipo(
        int id, NovoTipoRequest pedido, FinanceiroDbContext db, CancellationToken ct)
    {
        if (await db.Convenios.Include(c => c.Tipos).SingleOrDefaultAsync(c => c.Id == id, ct) is not { } convenio)
            return NaoEncontrado();
        var nome = pedido.Nome!.Trim();
        if (convenio.Tipos.Exists(t => string.Equals(t.Nome, nome, StringComparison.OrdinalIgnoreCase)))
            return Respostas.Invalido(nameof(pedido.Nome), "Este convênio já tem um tipo de atendimento com este nome.");
        if (convenio.Tipos.Count >= NovoConvenioRequest.MaximoDeTipos)
            return Respostas.Invalido(nameof(pedido.Nome), "O convênio já tem 20 tipos de atendimento.");
        var tipo = new TipoDoConvenio { Nome = nome, Convenio = convenio };
        convenio.Tipos.Add(tipo);
        db.Regras.Add(PrimeiroValor(tipo, pedido));
        await db.SaveChangesAsync(ct);
        return TypedResults.Created($"/api/convenios/{id}", (await LerAsync(db.Convenios.Where(c => c.Id == id), ct)).Single());
    }

    private static async Task<Results<Ok<ConvenioResponse>, ValidationProblem, ProblemHttpResult>> RenomearTipo(
        int tipoId, TipoRequest pedido, FinanceiroDbContext db, CancellationToken ct)
    {
        if (await db.TiposDeConvenio.FindAsync([tipoId], ct) is not { } tipo)
            return Respostas.NaoEncontrado("Tipo de atendimento não encontrado.");
        var nome = pedido.Nome!.Trim();
        if (await db.TiposDeConvenio.AnyAsync(t => t.ConvenioId == tipo.ConvenioId && t.Nome == nome && t.Id != tipoId, ct))
            return Respostas.Invalido(nameof(pedido.Nome), "Este convênio já tem um tipo de atendimento com este nome.");
        tipo.Nome = nome;
        await db.SaveChangesAsync(ct);
        return TypedResults.Ok((await LerAsync(db.Convenios.Where(c => c.Id == tipo.ConvenioId), ct)).Single());
    }

    /// <summary>O valor com que o tipo começa vale para qualquer data; os reajustes vêm depois, na tabela de valores.</summary>
    private static RegraDeValor PrimeiroValor(TipoDoConvenio tipo, NovoTipoRequest pedido) => new()
    {
        Tipo = tipo,
        BrutoCentavos = pedido.BrutoCentavos!.Value,
        Percentual = pedido.Percentual!.Value,
        VigenteDesde = RegraDeValor.Inicio,
    };

    private static ProblemHttpResult NaoEncontrado() => Respostas.NaoEncontrado("Convênio não encontrado.");
}
