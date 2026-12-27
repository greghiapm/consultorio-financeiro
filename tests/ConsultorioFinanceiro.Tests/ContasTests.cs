using System.Net;
using System.Net.Http.Json;
using ConsultorioFinanceiro.Api.Acesso;
using ConsultorioFinanceiro.Api.Dados;
using ConsultorioFinanceiro.Api.Dominio;
using ConsultorioFinanceiro.Contratos;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ConsultorioFinanceiro.Tests;

/// <summary>Duas psicólogas no mesmo sistema: uma nunca vê, altera nem referencia os registros da outra.</summary>
public sealed class ContasTests : IAsyncLifetime
{
    private const string OutraUsuaria = "outra.psicologa";
    private const string OutraSenha = "senha-definitiva-da-outra-conta";
    private static readonly DateOnly Dia = new(2040, 1, 8); // antes de hoje no relógio dos testes

    private readonly ApiFactory _api = new();
    private HttpClient _ana = null!;
    private HttpClient _bia = null!;
    private ConveniosDeTeste _conveniosDaAna = null!;

    public async Task InitializeAsync()
    {
        _ana = await _api.NovoAparelho().DentroAsync();
        var senha = await CriarContaAsync(OutraUsuaria);
        Assert.NotNull(senha);
        _bia = _api.NovoAparelho();
        (await _bia.EntrarAsync(senha, OutraUsuaria)).EnsureSuccessStatusCode();
        (await _bia.TrocarSenhaAsync(senha, OutraSenha)).EnsureSuccessStatusCode();
        _conveniosDaAna = await _ana.CadastrarConveniosAsync();
    }

    public Task DisposeAsync()
    {
        _api.Dispose();
        return Task.CompletedTask;
    }

    private async Task<string?> CriarContaAsync(string usuario)
    {
        await using var escopo = _api.Services.CreateAsyncScope();
        return await escopo.ServiceProvider.GetRequiredService<ServicoDeAcesso>().CriarContaAsync(usuario);
    }

    private static async Task<T> LerAsync<T>(HttpResponseMessage resposta, HttpStatusCode esperado = HttpStatusCode.OK)
    {
        Assert.Equal(esperado, resposta.StatusCode);
        return (await resposta.Content.ReadFromJsonAsync<T>())!;
    }

    private static async Task<int> PacienteAsync(HttpClient http, string nome, int? convenio = null) =>
        (await LerAsync<PacienteResponse>(await http.GravarAsync("/api/pacientes", new PacienteRequest
        {
            Nome = nome,
            Modalidade = convenio is null ? Modalidade.Particular : Modalidade.Convenio,
            ConvenioId = convenio,
            ValorCentavos = convenio is null ? 150_00 : null,
        }), HttpStatusCode.Created)).Id;

    private static async Task<SessaoResponse> SessaoAsync(HttpClient http, int paciente, int? tipo = null) =>
        await LerAsync<SessaoResponse>(await http.GravarAsync("/api/sessoes", new SessaoRequest
        {
            PacienteId = paciente, Data = Dia, Situacao = SituacaoDaSessao.Presenca, TipoId = tipo,
        }), HttpStatusCode.Created);

    [Fact]
    public async Task Cada_conta_so_ve_os_proprios_pacientes_sessoes_e_valores()
    {
        var paciente = await PacienteAsync(_ana, "Paciente da Ana");
        var sessao = await SessaoAsync(_ana, paciente);
        await LerAsync<RecebimentoResponse>(await _ana.GravarAsync("/api/recebimentos", new RecebimentoRequest
        {
            PacienteId = paciente, Data = Dia, ValorCentavos = 150_00,
            Alocacoes = [new() { CobrancaId = sessao.CobrancaId!.Value, ValorCentavos = 150_00 }],
        }), HttpStatusCode.Created);

        var pacientes = await LerAsync<PaginaResponse<PacienteResumo>>(await _bia.GravarAsync("/api/pacientes/buscar", new BuscarPacientesRequest()));
        Assert.Empty(pacientes.Itens);
        var sessoes = await LerAsync<BuscaDeSessoesResponse>(await _bia.GravarAsync("/api/sessoes/buscar", new BuscarSessoesRequest()));
        Assert.Equal(0, sessoes.Pagina.Total);
        var painel = await LerAsync<PainelResponse>(await _bia.GetAsync("/api/painel?ano=2040"));
        Assert.Equal(new TotaisDoPeriodo(0, 0, 0, 0), painel.Periodo);

        // nem pelo número: para a outra conta, o registro não existe
        Assert.Equal(HttpStatusCode.NotFound, (await _bia.GetAsync($"/api/pacientes/{paciente}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _bia.GetAsync($"/api/sessoes/{sessao.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _bia.GetAsync($"/api/cobrancas/{sessao.CobrancaId}")).StatusCode);

        // a dona continua vendo tudo
        Assert.Equal(1, (await LerAsync<BuscaDeSessoesResponse>(await _ana.GravarAsync("/api/sessoes/buscar", new BuscarSessoesRequest()))).Pagina.Total);
    }

    [Fact]
    public async Task Outra_conta_nao_altera_nem_exclui_pelo_numero()
    {
        var paciente = await PacienteAsync(_ana, "Paciente da Ana");
        var sessao = await SessaoAsync(_ana, paciente);
        (await _bia.ReautenticarAsync(OutraSenha)).EnsureSuccessStatusCode();

        Assert.Equal(HttpStatusCode.NotFound, (await _bia.EnviarAsync(HttpMethod.Put, $"/api/pacientes/{paciente}",
            new PacienteRequest { Nome = "Trocado", Modalidade = Modalidade.Particular, ValorCentavos = 1_00 })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _bia.EnviarAsync(HttpMethod.Put, $"/api/cobrancas/{sessao.CobrancaId}/vencimento",
            new VencimentoRequest { Vencimento = Dia })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _bia.ApagarAsync($"/api/sessoes/{sessao.Id}")).StatusCode);

        var depois = await LerAsync<SessaoResponse>(await _ana.GetAsync($"/api/sessoes/{sessao.Id}"));
        Assert.Equal(sessao, depois);
        Assert.Equal("Paciente da Ana", (await LerAsync<PacienteResponse>(await _ana.GetAsync($"/api/pacientes/{paciente}"))).Nome);
    }

    [Fact]
    public async Task Outra_conta_nao_usa_paciente_convenio_nem_cobranca_alheios()
    {
        var regular = _conveniosDaAna.Tipo(TipoDeTeste.Regular);
        var pacienteDaAna = await PacienteAsync(_ana, "Paciente da Ana", _conveniosDaAna.Cabefi);
        var sessaoDaAna = await SessaoAsync(_ana, pacienteDaAna, regular);
        var conveniosDaBia = await _bia.CadastrarConveniosAsync();

        // sessão para o paciente da outra conta
        var sessao = await _bia.GravarAsync("/api/sessoes", new SessaoRequest
        {
            PacienteId = pacienteDaAna, Data = Dia, Situacao = SituacaoDaSessao.Presenca, TipoId = regular,
        });
        Assert.Equal(HttpStatusCode.BadRequest, sessao.StatusCode);

        // paciente no convênio da outra conta, e sessão com o tipo de atendimento dela
        var noConvenioAlheio = await _bia.GravarAsync("/api/pacientes", new PacienteRequest
        {
            Nome = "Paciente da Bia", Modalidade = Modalidade.Convenio, ConvenioId = _conveniosDaAna.Cabefi,
        });
        Assert.Equal(HttpStatusCode.BadRequest, noConvenioAlheio.StatusCode);
        var pacienteDaBia = await PacienteAsync(_bia, "Paciente da Bia", conveniosDaBia.Cabefi);
        Assert.Equal(HttpStatusCode.BadRequest, (await _bia.GravarAsync("/api/sessoes", new SessaoRequest
        {
            PacienteId = pacienteDaBia, Data = Dia, Situacao = SituacaoDaSessao.Presenca, TipoId = regular,
        })).StatusCode);

        // pagamento do convênio da própria conta aplicado na cobrança da outra, e depósito em nome do convênio dela
        foreach (var convenio in new[] { conveniosDaBia.Cabefi, _conveniosDaAna.Cabefi })
        {
            var pagamento = await _bia.GravarAsync("/api/recebimentos", new RecebimentoRequest
            {
                ConvenioId = convenio, Data = Dia, ValorCentavos = 49_22,
                Alocacoes = [new() { CobrancaId = sessaoDaAna.CobrancaId!.Value, ValorCentavos = 49_22 }],
            });
            Assert.Equal(HttpStatusCode.BadRequest, pagamento.StatusCode);
        }

        var cobranca = await LerAsync<CobrancaResponse>(await _ana.GetAsync($"/api/cobrancas/{sessaoDaAna.CobrancaId}"));
        Assert.Equal(0, cobranca.RecebidoCentavos);
    }

    [Fact]
    public async Task Convenios_e_valores_sao_de_cada_conta()
    {
        // a conta nova começa sem convênio nenhum
        Assert.Empty((await _bia.GetFromJsonAsync<List<ConvenioResponse>>("/api/convenios"))!);
        Assert.Empty((await _bia.GetFromJsonAsync<List<TabelaDeValorResponse>>("/api/valores"))!);

        // o mesmo nome, com outro valor, na outra conta
        var daBia = await LerAsync<ConvenioResponse>(await _bia.GravarAsync("/api/convenios", new NovoConvenioRequest
        {
            Nome = "CABEFI", DiaVencimento = 20,
            Tipos = [new() { Nome = "Atendimento regular", BrutoCentavos = 60_00, Percentual = 8_00 }],
        }), HttpStatusCode.Created);
        Assert.Single((await _bia.GetFromJsonAsync<List<ConvenioResponse>>("/api/convenios"))!);

        var regularDaAna = _conveniosDaAna.Tipo(TipoDeTeste.Regular);
        Assert.Equal(HttpStatusCode.BadRequest, (await _bia.GravarAsync("/api/valores", new NovoValorRequest
        {
            TipoId = regularDaAna, BrutoCentavos = 1_00, Percentual = 0, VigenteDesde = new DateOnly(2030, 1, 1),
        })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _bia.EnviarAsync(HttpMethod.Put, $"/api/convenios/{_conveniosDaAna.Cabefi}",
            new ConvenioRequest { Nome = "Trocado" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _bia.EnviarAsync(HttpMethod.Put, $"/api/convenios/tipos/{regularDaAna}",
            new TipoRequest { Nome = "Trocado" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _bia.GravarAsync($"/api/convenios/{_conveniosDaAna.Cabefi}/tipos",
            new NovoTipoRequest { Nome = "Novo", BrutoCentavos = 1_00, Percentual = 0 })).StatusCode);

        var daAna = (await _ana.GetFromJsonAsync<List<ConvenioResponse>>("/api/convenios"))!;
        Assert.Equal(["CABEFI", "Hospitalar"], daAna.Select(c => c.Nome));
        Assert.All(daAna, c => Assert.Null(c.DiaVencimento));
        Assert.DoesNotContain(daAna, c => c.Id == daBia.Id);

        // a sessão de cada uma usa a própria tabela
        var sessaoDaAna = await SessaoAsync(_ana, await PacienteAsync(_ana, "Paciente da Ana", _conveniosDaAna.Cabefi), regularDaAna);
        Assert.Equal(53_50, sessaoDaAna.BrutoCentavos);
        var sessaoDaBia = await SessaoAsync(_bia, await PacienteAsync(_bia, "Paciente da Bia", daBia.Id), daBia.Tipos[0].Id);
        Assert.Equal(60_00, sessaoDaBia.BrutoCentavos);
    }

    [Fact]
    public async Task Banco_recusa_ligar_registro_a_outra_conta_mesmo_sem_passar_pelas_rotas()
    {
        var pacienteDaAna = await PacienteAsync(_ana, "Paciente da Ana");

        await using var escopo = _api.Services.CreateAsyncScope();
        var bia = await escopo.ServiceProvider.GetRequiredService<FinanceiroDbContext>().Usuarias.SingleAsync(u => u.Usuario == OutraUsuaria);
        escopo.ServiceProvider.GetRequiredService<ContaAtual>().Usar(bia.Id);
        var db = escopo.ServiceProvider.GetRequiredService<FinanceiroDbContext>();

        Assert.Null(await db.Pacientes.FindAsync(pacienteDaAna));
        var sessao = new Sessao { PacienteId = pacienteDaAna, Data = Dia, Modalidade = Modalidade.Particular };
        sessao.Definir(SituacaoDaSessao.Presenca, 100_00, 0);
        db.Sessoes.Add(sessao);
        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
    }

    [Fact]
    public async Task Registro_novo_nao_e_gravado_sem_conta_nem_em_outra_conta()
    {
        await using var escopo = _api.Services.CreateAsyncScope();
        var db = escopo.ServiceProvider.GetRequiredService<FinanceiroDbContext>();
        Assert.Empty(await db.Pacientes.ToListAsync()); // sem conta, nenhuma consulta traz registro

        db.Pacientes.Add(new Paciente { Nome = "Sem dona", NomeBusca = "sem dona" });
        await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
        db.ChangeTracker.Clear();

        escopo.ServiceProvider.GetRequiredService<ContaAtual>().Usar(1);
        db.Pacientes.Add(new Paciente { UsuariaId = 2, Nome = "De outra", NomeBusca = "de outra" });
        await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
    }

    [Fact]
    public async Task Criar_conta_recusa_usuario_repetido_ou_com_espaco()
    {
        Assert.Null(await CriarContaAsync(OutraUsuaria));
        Assert.Null(await CriarContaAsync(ApiFactory.Usuario.ToUpperInvariant())); // maiúsculas não fazem outro usuário
        Assert.Null(await CriarContaAsync("nome com espaco"));
        Assert.Null(await CriarContaAsync(new string('a', 51)));
    }

    [Fact]
    public async Task Comandos_de_linha_criam_conta_e_pedem_o_usuario_quando_ha_mais_de_uma()
    {
        var saida = new StringWriter();
        Assert.Equal(0, await ComandoCriarConta.ExecutarAsync(_api.Services, ["criar-conta", "terceira.conta"], saida));
        Assert.Contains("Senha provisória:", saida.ToString());

        saida = new StringWriter();
        Assert.Equal(1, await ComandoRedefinirSenha.ExecutarAsync(_api.Services, ["redefinir-senha"], saida));
        Assert.Contains("Informe o usuário", saida.ToString());

        saida = new StringWriter();
        Assert.Equal(0, await ComandoRedefinirSenha.ExecutarAsync(_api.Services, ["redefinir-senha", OutraUsuaria], saida));
        Assert.Contains($"Usuário: {OutraUsuaria}", saida.ToString());
        // só a conta redefinida perde o acesso
        Assert.Equal(HttpStatusCode.Unauthorized, (await _bia.GetAsync("/api/painel?ano=2040")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await _ana.GetAsync("/api/painel?ano=2040")).StatusCode);
    }
}
