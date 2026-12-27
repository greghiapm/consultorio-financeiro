using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using ClosedXML.Excel;
using ConsultorioFinanceiro.Api.Acesso;
using ConsultorioFinanceiro.Api.Backups;
using ConsultorioFinanceiro.Api.Dados;
using ConsultorioFinanceiro.Contratos;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ConsultorioFinanceiro.Tests;

/// <summary>Backup, restauração, registro de alterações e LGPD, só com dados fictícios. Hoje é 10/01/2040.</summary>
public sealed class ProtecaoTests : IAsyncLifetime
{
    private static readonly DateOnly Hoje = new(2040, 1, 10);

    private readonly ApiFactory _api = new();
    private HttpClient _http = null!;

    public async Task InitializeAsync() => _http = await _api.NovoAparelho().DentroAsync();

    public Task DisposeAsync()
    {
        _api.Dispose();
        return Task.CompletedTask;
    }

    private PastaDeDados Pasta => _api.Services.GetRequiredService<PastaDeDados>();
    private ServicoDeBackup Backup => _api.Services.GetRequiredService<ServicoDeBackup>();

    private static async Task<T> CorpoAsync<T>(HttpResponseMessage resposta)
    {
        Assert.True(resposta.IsSuccessStatusCode, await resposta.Content.ReadAsStringAsync());
        return (await resposta.Content.ReadFromJsonAsync<T>())!;
    }

    private async Task<PacienteResponse> PacienteAsync(string nome = "Marina Fictícia", Modalidade modalidade = Modalidade.Particular) =>
        await CorpoAsync<PacienteResponse>(await _http.GravarAsync("/api/pacientes", new PacienteRequest
        {
            Nome = nome,
            Modalidade = modalidade,
            ValorCentavos = 200_00,
            Contato = "(00) 90000-0001",
            Observacoes = "Prefere recibo mensal",
            ContratoAssinado = true,
            ContratoData = new(2039, 11, 3),
        }));

    private async Task<SessaoResponse> SessaoAsync(int paciente, DateOnly data, TipoDeAtendimento? tipo = null) =>
        await CorpoAsync<SessaoResponse>(await _http.GravarAsync("/api/sessoes",
            new SessaoRequest { PacienteId = paciente, Data = data, Situacao = SituacaoDaSessao.Presenca, Tipo = tipo }));

    private async Task<RecebimentoResponse> ReceberAsync(SessaoResponse sessao, long valor) =>
        await CorpoAsync<RecebimentoResponse>(await _http.GravarAsync("/api/recebimentos", new RecebimentoRequest
        {
            PacienteId = sessao.PacienteId,
            Data = Hoje,
            ValorCentavos = valor,
            Alocacoes = [new() { CobrancaId = sessao.CobrancaId!.Value, ValorCentavos = valor }],
        }));

    private async Task<List<AlteracaoResponse>> AlteracoesAsync() => [.. (await CorpoAsync<PaginaResponse<AlteracaoResponse>>(
        await _http.GravarAsync("/api/alteracoes/buscar", new BuscarAlteracoesRequest()))).Itens];

    private async Task<string> PainelAsync() => await _http.GetStringAsync("/api/painel?ano=2040");

    private async Task<(int Codigo, string Texto)> RestaurarAsync(string? chave, params string[] args)
    {
        var saida = new StringWriter();
        var codigo = await ComandoRestaurar.ExecutarAsync([ComandoRestaurar.Nome, .. args], Pasta, new() { Chave = chave }, _api.Relogio, saida);
        return (codigo, saida.ToString());
    }

    // ---- backup ----

    [Fact]
    public async Task Backup_restaurado_traz_de_volta_os_mesmos_totais()
    {
        var paciente = await PacienteAsync();
        await ReceberAsync(await SessaoAsync(paciente.Id, new(2040, 1, 5)), 150_00);
        await Backup.FazerODiaAsync(default);
        var painel = await PainelAsync();
        var arquivo = Path.Combine(Pasta.Backups, "financeiro-2040-01-10.db");
        var totais = ComandoRestaurar.Totais(arquivo);
        Assert.Contains("1 pacientes, 1 sessões", totais);
        Assert.Contains("recebido R$ 150,00", totais);

        // depois do backup, entram e somem dados
        await SessaoAsync(paciente.Id, new(2040, 1, 6));
        await PacienteAsync("Outro Fictício");
        Assert.NotEqual(painel, await PainelAsync());

        var (codigo, texto) = await RestaurarAsync(null, "financeiro-2040-01-10.db");
        Assert.Equal(0, codigo);
        Assert.Contains("Nada foi alterado", texto);
        Assert.NotEqual(painel, await PainelAsync());

        (codigo, texto) = await RestaurarAsync(null, "financeiro-2040-01-10.db", ComandoRestaurar.Confirmar);
        Assert.True(codigo == 0, texto);
        Assert.Contains("Restaurado e conferido", texto);
        Assert.Equal(painel, await PainelAsync()); // o sistema estava no ar e já responde com o banco restaurado
        Assert.Equal(totais, ComandoRestaurar.Totais(Pasta.Banco));
        Assert.Contains("2 sessões", ComandoRestaurar.Totais(Assert.Single(Directory.GetFiles(Pasta.Backups, "antes-da-restauracao-*.db"))));
        Assert.Empty(Directory.GetFiles(Pasta.Backups, "*.tmp*"));
    }

    [Fact]
    public async Task Restaura_mesmo_com_o_banco_atual_estragado()
    {
        await PacienteAsync();
        await Backup.FazerODiaAsync(default);
        _api.Dispose(); // libera os arquivos; a pasta é apagada, então o caso é montado em outra
        var raiz = Directory.CreateTempSubdirectory("consultorio-restaurar-").FullName;
        try
        {
            using var origem = new ApiFactory();
            await origem.NovoAparelho().DentroAsync();
            await origem.Services.GetRequiredService<ServicoDeBackup>().FazerODiaAsync(default);
            var pasta = new PastaDeDados(raiz);
            File.Copy(Path.Combine(origem.Pasta, "backups", "financeiro-2040-01-10.db"), Path.Combine(pasta.Backups, "bom.db"));
            await File.WriteAllTextAsync(pasta.Banco, "isto não é um banco de dados, e é maior que um cabeçalho para ser recusado");

            var codigo = await ComandoRestaurar.ExecutarAsync([ComandoRestaurar.Nome, "bom.db", ComandoRestaurar.Confirmar], pasta, new(), origem.Relogio, TextWriter.Null);
            Assert.Equal(0, codigo);
            Assert.True(CopiaDoBanco.Integro(pasta.Banco));
            Assert.Single(Directory.GetFiles(pasta.Backups, "*.estragado"));
        }
        finally
        {
            Directory.Delete(raiz, recursive: true);
        }
    }

    [Fact]
    public async Task Arquivo_que_nao_e_backup_e_recusado_sem_tocar_no_banco()
    {
        await PacienteAsync();
        var antes = ComandoRestaurar.Totais(Pasta.Banco);
        await File.WriteAllTextAsync(Path.Combine(Pasta.Backups, "falso.db"), "não é um banco");
        Assert.Equal(1, (await RestaurarAsync(null, "falso.db", ComandoRestaurar.Confirmar)).Codigo);
        Assert.Equal(1, (await RestaurarAsync(null, "inexistente.db", ComandoRestaurar.Confirmar)).Codigo);
        Assert.Equal(antes, ComandoRestaurar.Totais(Pasta.Banco));
    }

    [Fact]
    public async Task Guarda_um_por_dia_e_so_os_ultimos_30()
    {
        for (var i = 0; i < 32; i++)
        {
            await Backup.FazerODiaAsync(default);
            await Backup.FazerODiaAsync(default); // no mesmo dia, não repete
            _api.Relogio.Advance(TimeSpan.FromDays(1));
        }
        var arquivos = Directory.GetFiles(Pasta.Backups, "financeiro-*.db").Select(Path.GetFileName).Order().ToList();
        Assert.Equal(30, arquivos.Count);
        Assert.Equal("financeiro-2040-01-12.db", arquivos[0]);
        Assert.Equal("financeiro-2040-02-10.db", arquivos[^1]);
    }

    [Fact]
    public void O_sistema_faz_o_backup_sozinho_ao_iniciar_e_na_virada_do_dia()
    {
        using var api = new ApiFactory { BackupAutomatico = true };
        api.CreateClient().Dispose();
        var primeiro = Path.Combine(api.Pasta, "backups", "financeiro-2040-01-10.db");
        Assert.True(SpinWait.SpinUntil(() => File.Exists(primeiro), TimeSpan.FromSeconds(10)));
        // o relógio só avança depois que a agenda já está esperando
        var segundo = Path.Combine(api.Pasta, "backups", "financeiro-2040-01-11.db");
        Assert.True(SpinWait.SpinUntil(() =>
        {
            if (api.Relogio.GetUtcNow() < ApiFactory.Inicio.AddDays(1).AddHours(6))
                api.Relogio.Advance(AgendaDeBackup.Intervalo);
            Thread.Sleep(20);
            return File.Exists(segundo);
        }, TimeSpan.FromSeconds(10)));
    }

    [Fact]
    public async Task Copia_externa_vai_criptografada_uma_vez_por_dia_e_pode_ser_restaurada()
    {
        var chave = CifraDeBackup.NovaChave();
        using var destino = new ArmazenamentoDeTeste();
        using var api = new ApiFactory { Externo = destino, ChaveDeBackup = chave };
        var http = await api.NovoAparelho().DentroAsync();
        var backup = api.Services.GetRequiredService<ServicoDeBackup>();

        destino.Resposta = HttpStatusCode.ServiceUnavailable;
        await Assert.ThrowsAsync<HttpRequestException>(() => backup.FazerODiaAsync(default));
        Assert.True((await http.GetFromJsonAsync<BackupResponse>("/api/backup"))!.FalhaExterna);

        destino.Resposta = HttpStatusCode.OK;
        await backup.FazerODiaAsync(default);
        await backup.FazerODiaAsync(default);
        Assert.Equal(new BackupResponse(Hoje, 1, true, Hoje, false), await http.GetFromJsonAsync<BackupResponse>("/api/backup"));
        Assert.Equal(2, destino.Pedidos.Count); // o que falhou e o que deu certo
        var (endereco, conteudo) = destino.Pedidos[^1];
        Assert.Equal("https://exemplo.invalid/copias/financeiro-2040-01-10.db.cifrado", endereco);
        Assert.DoesNotContain("SQLite format", Encoding.Latin1.GetString(conteudo));

        await File.WriteAllBytesAsync(Path.Combine(Pasta.Backups, "externo.db.cifrado"), conteudo);
        Assert.Equal(1, (await RestaurarAsync(CifraDeBackup.NovaChave(), "externo.db.cifrado")).Codigo); // chave errada
        Assert.Equal(0, (await RestaurarAsync(chave, "externo.db.cifrado")).Codigo);
        conteudo[^1] ^= 1;
        Assert.ThrowsAny<CryptographicException>(() => CifraDeBackup.Decifrar(conteudo, CifraDeBackup.LerChave(chave)));
    }

    [Fact]
    public void Assinatura_do_envio_e_igual_a_calculada_pela_biblioteca_oficial()
    {
        // valor de referência gerado com o botocore, da AWS, para o mesmo pedido
        using var pedido = new HttpRequestMessage(HttpMethod.Put, "https://conta.exemplo.invalid/copias/financeiro-2040-01-10.db.cifrado");
        ArmazenamentoExterno.Assinar(pedido, Convert.ToHexStringLower(SHA256.HashData("conteudo de teste"u8)),
            new(2040, 1, 10, 12, 0, 0, TimeSpan.Zero), "auto", "id-de-teste", "segredo-de-teste");
        Assert.EndsWith("Signature=4a81ea30fc4b71d47a898f75e64527b98e74776f86667d452d3f3add3554047b", pedido.Headers.Authorization!.ToString());
    }

    [Theory]
    [InlineData(null, "id", "segredo", "https://conta.exemplo.invalid/copias")]
    [InlineData("chave-curta", "id", "segredo", "https://conta.exemplo.invalid/copias")]
    [InlineData("nova", null, "segredo", "https://conta.exemplo.invalid/copias")]
    [InlineData("nova", "id", "segredo", "http://conta.exemplo.invalid/copias")]
    public void Backup_externo_configurado_pela_metade_impede_a_partida(string? chave, string? id, string segredo, string endereco)
    {
        var opcoes = new OpcoesDeBackup
        {
            Chave = chave == "nova" ? CifraDeBackup.NovaChave() : chave,
            Externo = new() { Id = id, Segredo = segredo, Endereco = endereco },
        };
        Assert.Throws<InvalidOperationException>(opcoes.Conferir);
        new OpcoesDeBackup().Conferir(); // sem armazenamento externo, não há o que conferir
    }

    [Fact]
    public async Task Baixar_o_backup_pede_identidade_confirmada_e_traz_um_banco_integro()
    {
        await PacienteAsync();
        _api.Relogio.Advance(ConfiguracaoDeAcesso.JanelaDeReautenticacao + TimeSpan.FromMinutes(1));
        Assert.Equal(HttpStatusCode.Forbidden, (await _http.GravarAsync("/api/backup/baixar")).StatusCode);
        await _http.ReautenticarAsync(ApiFactory.SenhaDefinitiva);

        var resposta = await _http.GravarAsync("/api/backup/baixar");
        Assert.Equal("backup-2040-01-10.db", resposta.Content.Headers.ContentDisposition!.FileName);
        var arquivo = Path.Combine(Pasta.Raiz, "baixado.db");
        await File.WriteAllBytesAsync(arquivo, await resposta.Content.ReadAsByteArrayAsync());
        Assert.True(CopiaDoBanco.Integro(arquivo));
        Assert.Equal(ComandoRestaurar.Totais(Pasta.Banco), ComandoRestaurar.Totais(arquivo));
        Assert.Equal(HttpStatusCode.Unauthorized, (await _api.NovoAparelho().GetAsync("/api/backup")).StatusCode);
    }

    // ---- registro de alterações ----

    [Fact]
    public async Task Anota_de_quanto_para_quanto_e_o_que_foi_excluido()
    {
        var paciente = await PacienteAsync();
        var sessao = await SessaoAsync(paciente.Id, new(2040, 1, 5));
        Assert.Empty(await AlteracoesAsync()); // registrar não é alterar

        await _http.EnviarAsync(HttpMethod.Put, $"/api/sessoes/{sessao.Id}", new SessaoRequest
        {
            PacienteId = paciente.Id,
            Data = sessao.Data,
            Situacao = SituacaoDaSessao.Presenca,
            ValorCentavos = 180_00,
        });
        var recebimento = await ReceberAsync(sessao, 100_00);
        await _http.ApagarAsync($"/api/recebimentos/{recebimento.Id}");
        await _http.ApagarAsync($"/api/sessoes/{sessao.Id}");
        await _http.GravarAsync("/api/valores", new NovoValorRequest
        {
            Modalidade = Modalidade.Cabefi,
            Tipo = TipoDeAtendimento.Regular,
            BrutoCentavos = 60_00,
            Percentual = 8_00,
            VigenteDesde = Hoje,
        });

        var alteracoes = await AlteracoesAsync();
        alteracoes.Reverse();
        Assert.Equal(
        [
            "Alteracao|Valor bruto|R$ 200,00|R$ 180,00",
            "Alteracao|Valor líquido|R$ 200,00|R$ 180,00",
            "Exclusao|Recebimento|R$ 100,00 em 10/01/2040|",
            "Exclusao|Sessão|05/01/2040, presença, líquido de R$ 180,00|",
            "Criacao|Reajuste de CABEFI, atendimento regular||R$ 60,00, desconto de 8%, desde 10/01/2040",
        ], alteracoes.Select(a => $"{a.Acao}|{a.Campo}|{a.De}|{a.Para}"));
        Assert.All(alteracoes, a => Assert.Equal(ApiFactory.Inicio.UtcDateTime, a.OcorridaEmUtc));
        Assert.Equal("Marina Fictícia", alteracoes[0].Paciente);
    }

    [Fact]
    public async Task Desfazer_pagamento_e_mudar_vencimento_ficam_anotados()
    {
        var sessao = await SessaoAsync((await PacienteAsync()).Id, new(2040, 1, 5));
        var recebimento = await ReceberAsync(sessao, 100_00);
        var detalhe = await _http.GetFromJsonAsync<RecebimentoDetalheResponse>($"/api/recebimentos/{recebimento.Id}");
        await _http.ApagarAsync($"/api/recebimentos/{recebimento.Id}/alocacoes/{detalhe!.Alocacoes[0].Id}");
        await _http.EnviarAsync(HttpMethod.Put, $"/api/cobrancas/{sessao.CobrancaId}/vencimento", new VencimentoRequest { Vencimento = new(2040, 3, 1) });

        var alteracoes = await AlteracoesAsync();
        Assert.Equal(("Vencimento", "29/02/2040", "01/03/2040"), (alteracoes[0].Campo, alteracoes[0].De, alteracoes[0].Para));
        Assert.Equal(("Pagamento retirado de uma cobrança", "R$ 100,00, recebido em 10/01/2040"), (alteracoes[1].Campo, alteracoes[1].De));
    }

    [Fact]
    public async Task O_registro_de_alteracoes_nao_pode_ser_apagado()
    {
        var sessao = await SessaoAsync((await PacienteAsync()).Id, new(2040, 1, 5));
        await _http.ApagarAsync($"/api/sessoes/{sessao.Id}");
        await using var escopo = _api.Services.CreateAsyncScope();
        var db = escopo.ServiceProvider.GetRequiredService<FinanceiroDbContext>();
        await Assert.ThrowsAnyAsync<Exception>(() => db.Alteracoes.ExecuteDeleteAsync());
        Assert.Equal(1, await db.Alteracoes.CountAsync());
    }

    // ---- LGPD ----

    [Fact]
    public async Task Exporta_so_os_dados_do_paciente_pedido()
    {
        var marina = await PacienteAsync();
        var outro = await PacienteAsync("Otávio Inventado");
        await ReceberAsync(await SessaoAsync(marina.Id, new(2040, 1, 5)), 200_00);
        await ReceberAsync(await SessaoAsync(outro.Id, new(2040, 1, 5)), 200_00);

        var resposta = await _http.GravarAsync($"/api/pacientes/{marina.Id}/exportar");
        Assert.Equal($"paciente-{marina.Id}.xlsx", resposta.Content.Headers.ContentDisposition!.FileName);
        using var livro = new XLWorkbook(await resposta.Content.ReadAsStreamAsync());
        Assert.All(livro.Worksheets, a => Assert.Equal(2, a.LastRowUsed()!.RowNumber()));
        Assert.DoesNotContain(livro.Worksheets.SelectMany(a => a.CellsUsed()), c => c.GetString().Contains("Otávio"));
        Assert.Equal(HttpStatusCode.NotFound, (await _http.GravarAsync("/api/pacientes/9999/exportar")).StatusCode);
    }

    [Fact]
    public async Task Anonimizar_apaga_a_identificacao_e_mantem_os_totais()
    {
        var paciente = await PacienteAsync();
        await ReceberAsync(await SessaoAsync(paciente.Id, new(2040, 1, 5)), 150_00);
        var painel = await PainelAsync();
        Assert.Equal(HttpStatusCode.NoContent, (await _http.GravarAsync($"/api/pacientes/{paciente.Id}/anonimizar")).StatusCode);

        Assert.Equal(painel, await PainelAsync());
        var depois = await _http.GetFromJsonAsync<PacienteResponse>($"/api/pacientes/{paciente.Id}");
        Assert.Equal((true, false, null, null, null), (depois!.Anonimizado, depois.Ativo, depois.Contato, depois.Observacoes, depois.ContratoData));
        Assert.Equal($"Paciente anonimizado {paciente.Id}", depois.Nome);

        // nem nos espaços livres do arquivo sobra o que identificava
        foreach (var arquivo in Directory.GetFiles(Pasta.Raiz, "financeiro.db*"))
        {
            using var leitura = new FileStream(arquivo, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var memoria = new MemoryStream();
            await leitura.CopyToAsync(memoria);
            var texto = Encoding.UTF8.GetString(memoria.ToArray());
            Assert.DoesNotContain("Marina", texto);
            Assert.DoesNotContain("90000-0001", texto);
        }

        Assert.Equal(HttpStatusCode.Conflict, (await _http.GravarAsync($"/api/pacientes/{paciente.Id}/anonimizar")).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await _http.EnviarAsync(HttpMethod.Put, $"/api/pacientes/{paciente.Id}/situacao", new SituacaoRequest(true))).StatusCode);
    }

    [Fact]
    public async Task Exportar_e_anonimizar_paciente_pedem_identidade_confirmada()
    {
        var paciente = await PacienteAsync();
        _api.Relogio.Advance(ConfiguracaoDeAcesso.JanelaDeReautenticacao + TimeSpan.FromMinutes(1));
        foreach (var acao in new[] { "exportar", "anonimizar" })
            Assert.Equal(HttpStatusCode.Forbidden, (await _http.GravarAsync($"/api/pacientes/{paciente.Id}/{acao}")).StatusCode);
    }

    /// <summary>Guarda o que seria enviado, no lugar do serviço real.</summary>
    internal sealed class ArmazenamentoDeTeste : HttpMessageHandler
    {
        public HttpStatusCode Resposta { get; set; }
        public List<(string Endereco, byte[] Conteudo)> Pedidos { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage pedido, CancellationToken ct)
        {
            Assert.StartsWith("AWS4-HMAC-SHA256 Credential=id-de-teste/20400110/auto/s3/aws4_request", pedido.Headers.Authorization!.ToString());
            Pedidos.Add((pedido.RequestUri!.ToString(), await pedido.Content!.ReadAsByteArrayAsync(ct)));
            return new(Resposta);
        }
    }
}
