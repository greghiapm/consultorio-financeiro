using System.Globalization;
using System.Text;
using ConsultorioFinanceiro.Contratos;

namespace ConsultorioFinanceiro.Api.Dominio;

public sealed class Paciente : IDaUsuaria
{
    public int Id { get; set; }
    public int UsuariaId { get; set; }
    public required string Nome { get; set; }

    /// <summary>Nome sem acentos e em minúsculas: o SQLite não ignora acentos na busca nem na ordenação.</summary>
    public required string NomeBusca { get; set; }

    public string? Contato { get; set; }
    public Modalidade Modalidade { get; set; }

    /// <summary>Só na modalidade convênio.</summary>
    public int? ConvenioId { get; set; }
    public Convenio? Convenio { get; set; }
    public long? ValorCentavos { get; set; }
    public FormaDePagamento? Forma { get; set; }
    public Periodicidade? Periodicidade { get; set; }
    public int? DiaVencimento { get; set; }
    public bool ContratoAssinado { get; set; }
    public DateOnly? ContratoData { get; set; }
    public string? Observacoes { get; set; }
    public bool Ativo { get; set; } = true;

    public static string ParaBusca(string texto) => string.Concat(texto.Trim().Normalize(NormalizationForm.FormD)
        .Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)).ToLowerInvariant();
}
