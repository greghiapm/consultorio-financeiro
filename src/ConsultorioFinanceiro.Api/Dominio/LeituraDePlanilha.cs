using System.Globalization;
using System.Text.RegularExpressions;
using ConsultorioFinanceiro.Contratos;

namespace ConsultorioFinanceiro.Api.Dominio;

/// <summary>Entende o que está escrito nas células, com as variações comuns de quem preenche à mão.</summary>
public static partial class LeituraDePlanilha
{
    /// <summary>Sem acentos, em minúsculas e com espaços simples: "  Ana  LÍVIA " é "ana livia".</summary>
    public static string Normalizar(string texto) => Espacos().Replace(Paciente.ParaBusca(texto), " ");

    public static string Texto(object? celula) => celula switch
    {
        null => "",
        DateOnly data => Formatos.Data(data),
        decimal numero => numero.ToString("0.##########", CultureInfo.InvariantCulture).Replace('.', ','),
        _ => celula.ToString()!,
    };

    /// <summary>Um traço sozinho é o jeito comum de dizer "nada".</summary>
    public static bool Vazia(object? celula) => celula is null or "" or "-" or "–" or "—";

    public static DateOnly? Data(object? celula)
    {
        if (celula is DateOnly data)
            return data;
        return celula is string texto && DateOnly.TryParseExact(texto,
            ["d/M/yyyy", "d/M/yy", "d-M-yyyy", "d.M.yyyy", "yyyy-M-d"], CultureInfo.InvariantCulture, DateTimeStyles.None, out var lida)
            ? lida : null;
    }

    public static long? Centavos(object? celula) => celula switch
    {
        decimal numero and >= 0 and <= PacienteRequest.ValorMaximo => (long)Math.Round(numero * 100, MidpointRounding.AwayFromZero),
        string texto => Formatos.LerCentesimos(texto),
        _ => null,
    };

    public static int? Dia(object? celula) => celula switch
    {
        decimal numero when numero == Math.Truncate(numero) && numero is >= 1 and <= 31 => (int)numero,
        string texto when int.TryParse(Normalizar(texto).Replace("dia", "").Trim(), CultureInfo.InvariantCulture, out var dia) && dia is >= 1 and <= 31 => dia,
        _ => null,
    };

    public static bool? SimOuNao(object? celula) => Normalizar(Texto(celula)) switch
    {
        "sim" or "s" or "x" or "ok" or "assinado" or "1" => true,
        "nao" or "n" or "pendente" or "nao assinado" or "0" => false,
        _ => null,
    };

    public static bool? Ativo(object? celula) => Normalizar(Texto(celula)) switch
    {
        "ativo" or "ativa" or "sim" => true,
        "inativo" or "inativa" or "nao" => false,
        _ => null,
    };

    /// <summary>
    /// A modalidade escrita na célula. Um convênio é reconhecido pelo nome cadastrado na conta (como "CABEFI" em
    /// "CABEFI inicial"); as outras modalidades, pelas palavras de sempre.
    /// </summary>
    public static (Modalidade Modalidade, Convenio? Convenio)? LerModalidade(object? celula, IReadOnlyCollection<Convenio> convenios)
    {
        var texto = Normalizar(Texto(celula));
        if (texto.Split(' ').Contains("nao"))
            return null;
        // o nome mais longo primeiro: "Unimed Saúde" antes de "Unimed"
        if (convenios.Where(c => ContemPalavras(texto, Normalizar(c.Nome))).MaxBy(c => c.Nome.Length) is { } convenio)
            return (Modalidade.Convenio, convenio);
        return Achar<Modalidade>(celula, ("particular", Modalidade.Particular), ("avaliacao", Modalidade.AvaliacaoNeuropsicologica),
            ("neuro", Modalidade.AvaliacaoNeuropsicologica), ("social", Modalidade.Social)) is { } modalidade ? (modalidade, null) : null;
    }

    /// <summary>
    /// O tipo de atendimento do convênio escrito na célula: o nome inteiro ("Guia dupla") ou só as palavras que o
    /// distinguem ("dupla", "inicial"). Mais de um tipo possível é dúvida, e dúvida não vira palpite.
    /// </summary>
    public static TipoDoConvenio? LerTipo(object? celula, IReadOnlyCollection<TipoDoConvenio> tipos)
    {
        var texto = Normalizar(Texto(celula));
        if (texto.Length == 0 || texto.Split(' ').Contains("nao"))
            return null;
        var inteiros = tipos.Where(t => ContemPalavras(texto, Normalizar(t.Nome))).ToList();
        if (inteiros.Count > 0)
            return inteiros.MaxBy(t => t.Nome.Length);
        var palavras = texto.Split(' ').ToHashSet();
        var pelasPalavras = tipos
            .Select(t => (Tipo: t, Proprias: Normalizar(t.Nome).Split(' ').Where(p => !PalavrasComuns.Contains(p)).ToList()))
            .Where(t => t.Proprias.Count > 0 && t.Proprias.All(palavras.Contains))
            .ToList();
        return pelasPalavras.Count == 1 ? pelasPalavras[0].Tipo : null;
    }

    /// <summary>Palavras que aparecem no nome de vários tipos e não distinguem um do outro.</summary>
    private static readonly HashSet<string> PalavrasComuns = ["atendimento", "sessao", "consulta", "guia", "de", "da", "do", "e"];

    private static bool ContemPalavras(string texto, string nome) =>
        nome.Length > 0 && $" {texto} ".Contains($" {nome} ", StringComparison.Ordinal);

    /// <summary>Só "falta" não basta: a cobrada e a abonada têm valores diferentes.</summary>
    public static SituacaoDaSessao? LerSituacao(object? celula) => Achar<SituacaoDaSessao>(celula,
        ("falta cobrada", SituacaoDaSessao.FaltaCobrada), ("faltou cobrada", SituacaoDaSessao.FaltaCobrada),
        ("abonada", SituacaoDaSessao.FaltaAbonada), ("justificada", SituacaoDaSessao.FaltaAbonada),
        ("cancel", SituacaoDaSessao.Cancelamento), ("desmarc", SituacaoDaSessao.Cancelamento),
        ("presen", SituacaoDaSessao.Presenca), ("compareceu", SituacaoDaSessao.Presenca), ("realizad", SituacaoDaSessao.Presenca));

    public static SituacaoDaGuia? LerGuia(object? celula) => Achar<SituacaoDaGuia>(celula,
        ("retida", SituacaoDaGuia.RetidaPorFalta), ("a entregar", SituacaoDaGuia.AEntregar), ("pendente", SituacaoDaGuia.AEntregar),
        ("entregue", SituacaoDaGuia.Entregue), ("faturada", SituacaoDaGuia.Faturada));

    public static FormaDePagamento? LerForma(object? celula) => Achar<FormaDePagamento>(celula,
        ("pix", FormaDePagamento.Pix), ("dinheiro", FormaDePagamento.Dinheiro), ("especie", FormaDePagamento.Dinheiro),
        ("cartao", FormaDePagamento.Cartao), ("credito", FormaDePagamento.Cartao), ("debito", FormaDePagamento.Cartao),
        ("transfer", FormaDePagamento.Transferencia), ("ted", FormaDePagamento.Transferencia), ("deposito", FormaDePagamento.Transferencia));

    public static Periodicidade? LerPeriodicidade(object? celula) => Achar<Periodicidade>(celula,
        ("sessao", Periodicidade.PorSessao), ("quinzen", Periodicidade.Quinzenal), ("seman", Periodicidade.Semanal), ("mensa", Periodicidade.Mensal));

    /// <summary>A linha de títulos é a que mais se parece com os nomes esperados, entre as primeiras.</summary>
    public static int AcharTitulos(TipoDeImportacao tipo, IEnumerable<(int Numero, IReadOnlyDictionary<int, object> Celulas)> linhas) =>
        linhas.Take(20).MaxBy(l => Sugerir(tipo, l.Celulas).Count).Numero; // no empate, a primeira

    /// <summary>
    /// Associa cada campo à coluna de título igual a um dos nomes conhecidos e, depois, à que contém um deles.
    /// Nenhuma coluna serve a dois campos.
    /// </summary>
    public static Dictionary<CampoDaPlanilha, int> Sugerir(TipoDeImportacao tipo, IReadOnlyDictionary<int, object> titulos)
    {
        var livres = titulos.Where(t => t.Value is string).OrderBy(t => t.Key).ToDictionary(t => t.Key, t => Normalizar((string)t.Value));
        var campos = CamposDaImportacao.De(tipo);
        var sugestoes = new Dictionary<CampoDaPlanilha, int>();
        Associar((titulo, nome) => titulo == nome);
        Associar((titulo, nome) => nome.Length > 4 && titulo.Contains(nome, StringComparison.Ordinal));
        return sugestoes;

        void Associar(Func<string, string, bool> parece)
        {
            foreach (var campo in campos.Where(c => !sugestoes.ContainsKey(c.Campo)))
                foreach (var nome in campo.Nomes.Select(Normalizar))
                    if (livres.FirstOrDefault(l => parece(l.Value, nome)) is { Key: > 0 } achada)
                    {
                        sugestoes[campo.Campo] = achada.Key;
                        livres.Remove(achada.Key);
                        break;
                    }
        }
    }

    private static T? Achar<T>(object? celula, params (string Trecho, T Valor)[] opcoes) where T : struct
    {
        var texto = Normalizar(Texto(celula));
        if (texto.Split(' ').Contains("nao")) // "não compareceu" não pode virar "compareceu"
            return null;
        foreach (var (trecho, valor) in opcoes)
            if (texto.Contains(trecho, StringComparison.Ordinal))
                return valor;
        return null;
    }

    [GeneratedRegex(@"\s+")]
    private static partial Regex Espacos();
}
