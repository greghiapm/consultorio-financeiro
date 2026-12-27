using System.Net;
using System.Net.Http.Json;
using ConsultorioFinanceiro.Api.Acesso;
using ConsultorioFinanceiro.Api.Dados;
using ConsultorioFinanceiro.Contratos;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace ConsultorioFinanceiro.Tests;

/// <summary>Cada conta cadastra os próprios convênios, com os tipos de atendimento e o valor de cada um.</summary>
public sealed class ConveniosTests : IAsyncLifetime
{
    private const string Rota = "/api/convenios";
    private static readonly DateOnly Hoje = new(2040, 1, 10); // no relógio dos testes

    private readonly ApiFactory _api = new();
    private HttpClient _http = null!;

    public async Task InitializeAsync() => _http = await _api.NovoAparelho().DentroAsync();

    public Task DisposeAsync()
    {
        _api.Dispose();
        return Task.CompletedTask;
    }

    private static async Task<T> LerAsync<T>(HttpResponseMessage resposta, HttpStatusCode esperado = HttpStatusCode.OK)
    {
        Assert.Equal(esperado, resposta.StatusCode);
        return (await resposta.Content.ReadFromJsonAsync<T>())!;
    }

    private static NovoConvenioRequest Novo(string nome, params string[] tipos) => new()
    {
        Nome = nome,
        Tipos = [.. tipos.Select(t => new NovoTipoRequest { Nome = t, BrutoCentavos = 100_00, Percentual = 10_00 })],
    };

    private Task<HttpResponseMessage> CriarAsync(NovoConvenioRequest pedido) => _http.GravarAsync(Rota, pedido);

    private async Task<List<ConvenioResponse>> ListarAsync() => (await _http.GetFromJsonAsync<List<ConvenioResponse>>(Rota))!;

    private async Task<int> PacienteAsync(int convenio) => (await LerAsync<PacienteResponse>(await _http.GravarAsync("/api/pacientes",
        new PacienteRequest { Nome = "Paciente Fictício", Modalidade = Modalidade.Convenio, ConvenioId = convenio }), HttpStatusCode.Created)).Id;

    [Fact]
    public async Task Conta_nova_nao_tem_convenio_e_cadastra_os_seus_com_tipos_e_valores()
    {
        Assert.Empty(await ListarAsync());
        Assert.Empty((await _http.GetFromJsonAsync<List<TabelaDeValorResponse>>("/api/valores"))!);

        var unimed = await LerAsync<ConvenioResponse>(await CriarAsync(Novo(" Unimed ", "Sessão", "Avaliação inicial")), HttpStatusCode.Created);
        Assert.Equal(("Unimed", true, "Sessão; Avaliação inicial"), (unimed.Nome, unimed.Ativo, string.Join("; ", unimed.Tipos.Select(t => t.Nome))));

        var tabelas = (await _http.GetFromJsonAsync<List<TabelaDeValorResponse>>("/api/valores"))!;
        Assert.Equal(2, tabelas.Count);
        Assert.All(tabelas, t => Assert.Equal((unimed.Id, "Unimed", 100_00L, 90_00L, ValoresIniciais),
            (t.ConvenioId, t.Convenio, t.Historico[0].BrutoCentavos, t.Historico[0].LiquidoCentavos, t.Historico[0].VigenteDesde)));

        // a sessão usa o valor do tipo escolhido e mostra os nomes cadastrados
        var sessao = await LerAsync<SessaoResponse>(await _http.GravarAsync("/api/sessoes", new SessaoRequest
        {
            PacienteId = await PacienteAsync(unimed.Id), Data = Hoje, Situacao = SituacaoDaSessao.Presenca, TipoId = unimed.Tipos[0].Id,
        }), HttpStatusCode.Created);
        Assert.Equal((Modalidade.Convenio, unimed.Id, "Unimed", "Sessão", 90_00L),
            (sessao.Modalidade, sessao.ConvenioId, sessao.Convenio, sessao.Tipo, sessao.LiquidoCentavos));
    }

    private static readonly DateOnly ValoresIniciais = new(2000, 1, 1);

    [Fact]
    public async Task Recusa_nome_repetido_convenio_sem_tipo_e_tipo_repetido()
    {
        await CriarAsync(Novo("Unimed", "Sessão"));
        foreach (var pedido in new[]
        {
            Novo("UNIMED", "Sessão"), Novo("", "Sessão"), Novo("Amil"), Novo("Amil", "Sessão", "sessão"),
            new NovoConvenioRequest { Nome = "Amil", Tipos = [new() { Nome = "Sessão", BrutoCentavos = 0, Percentual = 0 }] },
        })
            Assert.Equal(HttpStatusCode.BadRequest, (await CriarAsync(pedido)).StatusCode);
        Assert.Single(await ListarAsync());
    }

    [Fact]
    public async Task Acrescenta_e_renomeia_tipo_sem_mudar_o_que_ja_foi_registrado()
    {
        var convenio = await LerAsync<ConvenioResponse>(await CriarAsync(Novo("Unimed", "Sessão")), HttpStatusCode.Created);
        var comDois = await LerAsync<ConvenioResponse>(await _http.GravarAsync($"{Rota}/{convenio.Id}/tipos",
            new NovoTipoRequest { Nome = "Sessão em grupo", BrutoCentavos = 40_00, Percentual = 0 }), HttpStatusCode.Created);
        Assert.Equal(["Sessão", "Sessão em grupo"], comDois.Tipos.Select(t => t.Nome));
        Assert.Equal(HttpStatusCode.BadRequest, (await _http.GravarAsync($"{Rota}/{convenio.Id}/tipos",
            new NovoTipoRequest { Nome = "SESSÃO", BrutoCentavos = 40_00, Percentual = 0 })).StatusCode);

        var grupo = comDois.Tipos[1].Id;
        var sessao = await LerAsync<SessaoResponse>(await _http.GravarAsync("/api/sessoes", new SessaoRequest
        {
            PacienteId = await PacienteAsync(convenio.Id), Data = Hoje, Situacao = SituacaoDaSessao.Presenca, TipoId = grupo,
        }), HttpStatusCode.Created);
        Assert.Equal(40_00, sessao.BrutoCentavos);

        await LerAsync<ConvenioResponse>(await _http.EnviarAsync(HttpMethod.Put, $"{Rota}/tipos/{grupo}", new TipoRequest { Nome = "Grupo" }));
        Assert.Equal("Grupo", (await _http.GetFromJsonAsync<SessaoResponse>($"/api/sessoes/{sessao.Id}"))!.Tipo);
        Assert.Equal(HttpStatusCode.BadRequest,
            (await _http.EnviarAsync(HttpMethod.Put, $"{Rota}/tipos/{grupo}", new TipoRequest { Nome = "sessão" })).StatusCode);
    }

    [Fact]
    public async Task Convenio_fora_de_uso_nao_recebe_paciente_novo_mas_mantem_os_que_tem()
    {
        var convenio = await LerAsync<ConvenioResponse>(await CriarAsync(Novo("Unimed", "Sessão")), HttpStatusCode.Created);
        var paciente = await PacienteAsync(convenio.Id);
        await LerAsync<ConvenioResponse>(await _http.EnviarAsync(HttpMethod.Put, $"{Rota}/{convenio.Id}",
            new ConvenioRequest { Nome = "Unimed", DiaVencimento = 20, Ativo = false }));

        Assert.Equal(HttpStatusCode.BadRequest, (await _http.GravarAsync("/api/pacientes",
            new PacienteRequest { Nome = "Outro", Modalidade = Modalidade.Convenio, ConvenioId = convenio.Id })).StatusCode);
        var alterado = await LerAsync<PacienteResponse>(await _http.EnviarAsync(HttpMethod.Put, $"/api/pacientes/{paciente}",
            new PacienteRequest { Nome = "Paciente Renomeado", Modalidade = Modalidade.Convenio, ConvenioId = convenio.Id }));
        Assert.Equal(("Paciente Renomeado", "Unimed"), (alterado.Nome, alterado.Convenio));
        Assert.Equal(HttpStatusCode.BadRequest, (await _http.GravarAsync("/api/pacientes",
            new PacienteRequest { Nome = "Sem convênio", Modalidade = Modalidade.Convenio })).StatusCode);
    }

    [Fact]
    public async Task Banco_da_fase_anterior_ganha_os_convenios_que_usava()
    {
        // um banco de antes das contas, com os convênios fixos, atualizado para a versão atual
        await using var conexao = new SqliteConnection("Data Source=:memory:");
        await conexao.OpenAsync();
        var conta = new ContaAtual();
        await using var db = new FinanceiroDbContext(new DbContextOptionsBuilder<FinanceiroDbContext>().UseSqlite(conexao).Options, conta);
        await db.GetService<IMigrator>().MigrateAsync("SegurancaPasskeysERegistro");
        await db.Database.ExecuteSqlRawAsync("""
            INSERT INTO Usuarias (Id, Usuario, SenhaHash, DeveTrocarSenha, Selo, CriadaEmUtc, SenhaAlteradaEmUtc)
            VALUES (1, 'ficticia', 'x', 0, 'x', '2040-01-01', '2040-01-01');
            INSERT INTO Regras (Modalidade, Tipo, BrutoCentavos, Percentual, VigenteDesde) VALUES ('Cabefi', 'Regular', 60000, 800, '2039-06-01');
            INSERT INTO VencimentosDeConvenio (Convenio, Dia) VALUES ('Cabefi', 15);
            INSERT INTO Pacientes (Id, Nome, NomeBusca, Modalidade, ContratoAssinado, Ativo) VALUES (1, 'Fictícia', 'ficticia', 'Cabefi', 0, 1);
            INSERT INTO Pacientes (Id, Nome, NomeBusca, Modalidade, ValorCentavos, ContratoAssinado, Ativo) VALUES (2, 'Outra', 'outra', 'Particular', 10000, 0, 1);
            INSERT INTO Sessoes (Id, PacienteId, Data, Modalidade, Tipo, Situacao, Guia, ValorCentavos, Percentual, BrutoCentavos, DescontoCentavos, LiquidoCentavos)
            VALUES (1, 1, '2040-01-05', 'Cabefi', 'Regular', 'Presenca', 'AEntregar', 5350, 800, 5350, 428, 4922);
            INSERT INTO Cobrancas (Id, PacienteId, Modalidade, SessaoId, Competencia, Vencimento, ValorCentavos)
            VALUES (1, 1, 'Cabefi', 1, '2040-01-01', '2040-02-15', 4922);
            INSERT INTO Recebimentos (Id, Data, ValorCentavos, Convenio) VALUES (1, '2040-01-08', 4922, 'Cabefi');
            INSERT INTO Alocacoes (RecebimentoId, CobrancaId, ValorCentavos) VALUES (1, 1, 4922);
            """);
        await db.Database.MigrateAsync();
        conta.Usar(1);

        var convenios = await db.Convenios.Include(c => c.Tipos).OrderBy(c => c.Nome).ToListAsync();
        Assert.Equal([("CABEFI", (int?)15), ("Hospitalar", null)], convenios.Select(c => (c.Nome, c.DiaVencimento)));
        Assert.Equal(["Atendimento inicial", "Atendimento regular"], convenios[0].Tipos.Select(t => t.Nome).Order());
        Assert.Equal(["Guia dupla", "Guia simples"], convenios[1].Tipos.Select(t => t.Nome).Order());
        var regular = convenios[0].Tipos.Single(t => t.Nome == "Atendimento regular");
        // o valor inicial e o reajuste ficam no tipo
        Assert.Equal([53_50L, 600_00L], await db.Regras.Where(r => r.TipoId == regular.Id).OrderBy(r => r.VigenteDesde).Select(r => r.BrutoCentavos).ToListAsync());

        var paciente = await db.Pacientes.SingleAsync(p => p.Id == 1);
        Assert.Equal((Modalidade.Convenio, (int?)convenios[0].Id), (paciente.Modalidade, paciente.ConvenioId));
        Assert.Null((await db.Pacientes.SingleAsync(p => p.Id == 2)).ConvenioId);
        var sessao = await db.Sessoes.SingleAsync();
        Assert.Equal((Modalidade.Convenio, (int?)convenios[0].Id, (int?)regular.Id, 49_22L), (sessao.Modalidade, sessao.ConvenioId, sessao.TipoId, sessao.LiquidoCentavos));
        Assert.Equal((Modalidade.Convenio, (int?)convenios[0].Id), await db.Cobrancas.Select(c => new ValueTuple<Modalidade, int?>(c.Modalidade, c.ConvenioId)).SingleAsync());
        Assert.Equal((int?)convenios[0].Id, await db.Recebimentos.Select(r => r.ConvenioId).SingleAsync());
        Assert.Equal(49_22, await db.Alocacoes.SumAsync(a => a.ValorCentavos));
    }
}
