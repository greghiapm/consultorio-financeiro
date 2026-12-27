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

    public async Task InitializeAsync()
    {
        _ana = await _api.NovoAparelho().DentroAsync();
        var senha = await CriarContaAsync(OutraUsuaria);
        Assert.NotNull(senha);
        _bia = _api.NovoAparelho();
        (await _bia.EntrarAsync(senha, OutraUsuaria)).EnsureSuccessStatusCode();
        (await _bia.TrocarSenhaAsync(senha, OutraSenha)).EnsureSuccessStatusCode();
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

    private static async Task<int> PacienteAsync(HttpClient http, string nome, Modalidade modalidade = Modalidade.Particular) =>
        (await LerAsync<PacienteResponse>(await http.GravarAsync("/api/pacientes", new PacienteRequest
        {
            Nome = nome,
            Modalidade = modalidade,
            ValorCentavos = modalidade == Modalidade.Particular ? 150_00 : null,
        }), HttpStatusCode.Created)).Id;

    private static async Task<SessaoResponse> SessaoAsync(HttpClient http, int paciente, TipoDeAtendimento? tipo = null) =>
        await LerAsync<SessaoResponse>(await http.GravarAsync("/api/sessoes", new SessaoRequest
        {
            PacienteId = paciente, Data = Dia, Situacao = SituacaoDaSessao.Presenca, Tipo = tipo,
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
    public async Task Outra_conta_nao_usa_paciente_nem_cobranca_alheios()
    {
        var pacienteDaAna = await PacienteAsync(_ana, "Paciente da Ana", Modalidade.Cabefi);
        var sessaoDaAna = await SessaoAsync(_ana, pacienteDaAna, TipoDeAtendimento.Regular);

        // sessão para o paciente da outra conta
        var sessao = await _bia.GravarAsync("/api/sessoes", new SessaoRequest
        {
            PacienteId = pacienteDaAna, Data = Dia, Situacao = SituacaoDaSessao.Presenca, Tipo = TipoDeAtendimento.Regular,
        });
        Assert.Equal(HttpStatusCode.BadRequest, sessao.StatusCode);

        // pagamento do convênio da própria conta aplicado na cobrança da outra
        var pagamento = await _bia.GravarAsync("/api/recebimentos", new RecebimentoRequest
        {
            Convenio = Modalidade.Cabefi, Data = Dia, ValorCentavos = 49_22,
            Alocacoes = [new() { CobrancaId = sessaoDaAna.CobrancaId!.Value, ValorCentavos = 49_22 }],
        });
        Assert.Equal(HttpStatusCode.BadRequest, pagamento.StatusCode);

        var cobranca = await LerAsync<CobrancaResponse>(await _ana.GetAsync($"/api/cobrancas/{sessaoDaAna.CobrancaId}"));
        Assert.Equal(0, cobranca.RecebidoCentavos);
    }

    [Fact]
    public async Task Tabela_de_valores_e_vencimento_do_convenio_sao_de_cada_conta()
    {
        var valores = await LerAsync<List<TabelaDeValorResponse>>(await _bia.GetAsync("/api/valores"));
        Assert.Equal(4, valores.Count); // a conta nova começa com a tabela inicial

        (await _bia.GravarAsync("/api/valores", new NovoValorRequest
        {
            Modalidade = Modalidade.Cabefi, Tipo = TipoDeAtendimento.Regular, BrutoCentavos = 60_00, Percentual = 8_00,
            VigenteDesde = new DateOnly(2030, 1, 1),
        })).EnsureSuccessStatusCode();
        (await _bia.EnviarAsync(HttpMethod.Put, "/api/valores/vencimentos/Cabefi", new DiaDeVencimentoRequest { Dia = 20 })).EnsureSuccessStatusCode();

        var daAna = await LerAsync<List<TabelaDeValorResponse>>(await _ana.GetAsync("/api/valores"));
        Assert.Single(daAna.Single(v => v.Tipo == TipoDeAtendimento.Regular).Historico);
        var vencimentos = await LerAsync<List<VencimentoDoConvenioResponse>>(await _ana.GetAsync("/api/valores/vencimentos"));
        Assert.All(vencimentos, v => Assert.Null(v.Dia));

        // a sessão da Ana usa a tabela dela, não o reajuste da outra conta
        var sessao = await SessaoAsync(_ana, await PacienteAsync(_ana, "Paciente da Ana", Modalidade.Cabefi), TipoDeAtendimento.Regular);
        Assert.Equal(53_50, sessao.BrutoCentavos);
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
