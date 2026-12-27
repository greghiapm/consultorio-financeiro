using System.Net.Http.Json;
using ConsultorioFinanceiro.Api.Acesso;
using ConsultorioFinanceiro.Contratos;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Time.Testing;

namespace ConsultorioFinanceiro.Tests;

/// <summary>Sobe a API em memória com pasta de dados própria e relógio controlado. Só dados fictícios.</summary>
public sealed class ApiFactory : WebApplicationFactory<Program>
{
    public const string Usuario = "psicologa.teste";
    public const string SenhaInicial = "senha-inicial-de-teste";
    public const string SenhaDefinitiva = "senha-definitiva-de-teste";
    public const string RpId = "localhost";
    public const string Origem = "https://localhost";

    // no futuro, para que o cliente HTTP (que usa o relógio real) não descarte o cookie como vencido
    public static readonly DateTimeOffset Inicio = new(2040, 1, 10, 12, 0, 0, TimeSpan.Zero);

    private readonly bool _apagarAoFim;

    public ApiFactory() : this(null) { }

    /// <param name="pasta">Pasta de outra instância, para simular um reinício. Quem a criou é quem a apaga.</param>
    public ApiFactory(string? pasta)
    {
        _apagarAoFim = pasta is null;
        Pasta = pasta ?? Path.Combine(Path.GetTempPath(), $"consultorio-teste-{Guid.NewGuid():N}");
    }

    public string Pasta { get; }
    public FakeTimeProvider Relogio { get; } = new(Inicio);

    /// <summary>Substitui a consulta ao Have I Been Pwned: os testes não saem para a internet.</summary>
    public VazadasDeTeste Vazadas { get; } = new();

    /// <summary>Um aparelho: guarda os próprios cookies e acessa por HTTPS.</summary>
    public HttpClient NovoAparelho() => CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        // fora de Development os arquivos do site só existem depois do publish; aqui vêm direto do projeto Web
        builder.UseStaticWebAssets();
        builder.UseSetting("Dados:Pasta", Pasta);
        builder.UseSetting("Acesso:UsuarioInicial", Usuario);
        builder.UseSetting("Acesso:SenhaInicial", SenhaInicial);
        builder.UseSetting("Acesso:TentativasPorMinuto", "1000");
        builder.UseSetting("Passkeys:RpId", RpId);
        builder.UseSetting("Passkeys:Origens:0", Origem);
        builder.ConfigureServices(services =>
        {
            services.RemoveAll<TimeProvider>();
            services.AddSingleton<TimeProvider>(Relogio);
            services.RemoveAll<IVerificadorDeSenhaVazada>();
            services.AddSingleton<IVerificadorDeSenhaVazada>(Vazadas);
        });
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (!disposing || !_apagarAoFim)
            return;
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(Pasta))
            Directory.Delete(Pasta, recursive: true);
    }
}

/// <summary>Senhas "vazadas" para os testes; nenhuma consulta sai para a internet.</summary>
public sealed class VazadasDeTeste : IVerificadorDeSenhaVazada
{
    public const string SenhaVazada = "senha-que-ja-vazou-123";

    public List<string> Consultadas { get; } = [];

    public Task<bool> EstaVazadaAsync(string senha, CancellationToken ct)
    {
        lock (Consultadas)
            Consultadas.Add(senha);
        return Task.FromResult(senha == SenhaVazada);
    }
}

internal static class Aparelho
{
    /// <summary>Grava como o site faz: busca o token antifalsificação e o envia no cabeçalho.</summary>
    public static async Task<HttpResponseMessage> EnviarAsync(this HttpClient http, HttpMethod metodo, string rota, object? corpo = null)
    {
        var token = await http.GetFromJsonAsync<TokenResponse>("/api/acesso/token");
        using var pedido = new HttpRequestMessage(metodo, rota) { Content = corpo is null ? null : JsonContent.Create(corpo) };
        pedido.Headers.Add(TokenResponse.Cabecalho, token!.Token);
        return await http.SendAsync(pedido);
    }

    public static Task<HttpResponseMessage> GravarAsync(this HttpClient http, string rota, object? corpo = null) =>
        http.EnviarAsync(HttpMethod.Post, rota, corpo);

    public static Task<HttpResponseMessage> ApagarAsync(this HttpClient http, string rota) =>
        http.EnviarAsync(HttpMethod.Delete, rota);

    public static Task<HttpResponseMessage> ReautenticarAsync(this HttpClient http, string senha) =>
        http.GravarAsync("/api/acesso/reautenticar", new ReautenticarRequest { Senha = senha });

    /// <summary>Entra e troca a senha provisória, para testar o resto do sistema.</summary>
    public static async Task<HttpClient> DentroAsync(this HttpClient http)
    {
        (await http.EntrarAsync(ApiFactory.SenhaInicial)).EnsureSuccessStatusCode();
        (await http.TrocarSenhaAsync(ApiFactory.SenhaInicial, ApiFactory.SenhaDefinitiva)).EnsureSuccessStatusCode();
        return http;
    }

    public static Task<HttpResponseMessage> EntrarAsync(this HttpClient http, string senha, string usuario = ApiFactory.Usuario) =>
        http.GravarAsync("/api/acesso/entrar", new EntrarRequest { Usuario = usuario, Senha = senha });

    public static Task<HttpResponseMessage> TrocarSenhaAsync(this HttpClient http, string atual, string nova) =>
        http.GravarAsync("/api/acesso/senha", new TrocarSenhaRequest { SenhaAtual = atual, NovaSenha = nova });
}

internal static class BancoDeTeste
{
    /// <summary>O banco visto pela primeira conta (a de <see cref="ApiFactory.Usuario"/>), como nas telas dela.</summary>
    public static ConsultorioFinanceiro.Api.Dados.FinanceiroDbContext BancoDaPrimeiraConta(this IServiceProvider servicos)
    {
        servicos.GetRequiredService<ContaAtual>().Usar(1);
        return servicos.GetRequiredService<ConsultorioFinanceiro.Api.Dados.FinanceiroDbContext>();
    }
}

/// <summary>Os tipos de atendimento dos dois convênios usados nos testes, com os valores da primeira cliente.</summary>
public enum TipoDeTeste { Inicial, Regular, GuiaSimples, GuiaDupla }

/// <summary>A modalidade, com os dois convênios dos testes no lugar de "Convênio".</summary>
public enum ModalidadeDeTeste { Particular, AvaliacaoNeuropsicologica, Social, Cabefi, Hospitalar }

public static class Modalidades
{
    public static Modalidade Real(this ModalidadeDeTeste modalidade) => modalidade switch
    {
        ModalidadeDeTeste.Particular => Modalidade.Particular,
        ModalidadeDeTeste.AvaliacaoNeuropsicologica => Modalidade.AvaliacaoNeuropsicologica,
        ModalidadeDeTeste.Social => Modalidade.Social,
        _ => Modalidade.Convenio,
    };
}

/// <summary>Os convênios CABEFI e Hospitalar cadastrados pelas rotas, como uma conta faria.</summary>
public sealed record ConveniosDeTeste(int Cabefi, int Hospitalar, IReadOnlyDictionary<TipoDeTeste, int> Tipos)
{
    public int Tipo(TipoDeTeste tipo) => Tipos[tipo];

    public int ConvenioDo(TipoDeTeste tipo) => tipo is TipoDeTeste.Inicial or TipoDeTeste.Regular ? Cabefi : Hospitalar;

    public int? ConvenioDe(ModalidadeDeTeste modalidade) => modalidade switch
    {
        ModalidadeDeTeste.Cabefi => Cabefi,
        ModalidadeDeTeste.Hospitalar => Hospitalar,
        _ => null,
    };

    public int? TipoId(TipoDeTeste? tipo) => tipo is { } t ? Tipos[t] : null;

    public PacienteRequest Cadastro(ModalidadeDeTeste modalidade, long? valor = null, string nome = "Paciente Fictício") =>
        new() { Nome = nome, Modalidade = modalidade.Real(), ConvenioId = ConvenioDe(modalidade), ValorCentavos = valor };

    /// <summary>Paciente de convênio, para a modalidade e o convênio irem juntos.</summary>
    public PacienteRequest Paciente(int convenio, string nome = "Paciente Fictício") =>
        new() { Nome = nome, Modalidade = Modalidade.Convenio, ConvenioId = convenio };
}

internal static class Convenios
{
    public static async Task<ConveniosDeTeste> CadastrarConveniosAsync(this HttpClient http, int? diaCabefi = null)
    {
        var cabefi = await CadastrarAsync(http, "CABEFI", diaCabefi, ("Atendimento inicial", 107_00, 8_00), ("Atendimento regular", 53_50, 8_00));
        var hospitalar = await CadastrarAsync(http, "Hospitalar", null, ("Guia simples", 33_00, 10_00), ("Guia dupla", 66_00, 10_00));
        return new(cabefi.Id, hospitalar.Id, new Dictionary<TipoDeTeste, int>
        {
            [TipoDeTeste.Inicial] = cabefi.Tipos[0].Id,
            [TipoDeTeste.Regular] = cabefi.Tipos[1].Id,
            [TipoDeTeste.GuiaSimples] = hospitalar.Tipos[0].Id,
            [TipoDeTeste.GuiaDupla] = hospitalar.Tipos[1].Id,
        });
    }

    private static async Task<ConvenioResponse> CadastrarAsync(HttpClient http, string nome, int? dia, params (string Nome, long Bruto, long Percentual)[] tipos)
    {
        var resposta = await http.GravarAsync("/api/convenios", new NovoConvenioRequest
        {
            Nome = nome, DiaVencimento = dia,
            Tipos = [.. tipos.Select(t => new NovoTipoRequest { Nome = t.Nome, BrutoCentavos = t.Bruto, Percentual = t.Percentual })],
        });
        Assert.Equal(System.Net.HttpStatusCode.Created, resposta.StatusCode);
        return (await resposta.Content.ReadFromJsonAsync<ConvenioResponse>())!;
    }
}
