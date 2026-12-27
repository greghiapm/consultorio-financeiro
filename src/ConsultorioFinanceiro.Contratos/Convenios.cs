using System.ComponentModel.DataAnnotations;

namespace ConsultorioFinanceiro.Contratos;

/// <summary>Um tipo de atendimento do convênio e o valor com que ele começa.</summary>
public sealed class NovoTipoRequest
{
    public const int TamanhoDoNome = 60;

    [Required(ErrorMessage = "Informe o nome do tipo de atendimento.")]
    [StringLength(TamanhoDoNome, ErrorMessage = "O nome tem no máximo 60 caracteres.")]
    public string? Nome { get; set; }

    /// <summary>Em centavos.</summary>
    [Required(ErrorMessage = "Informe o valor bruto.")]
    [Range(1, PacienteRequest.ValorMaximo, ErrorMessage = "Informe um valor maior que zero, até R$ 1.000.000,00.")]
    public long? BrutoCentavos { get; set; }

    /// <summary>Em centésimos: 8% = 800.</summary>
    [Required(ErrorMessage = "Informe o desconto. Use 0 se não houver.")]
    [Range(0, CalculoDeValor.PercentualMaximo, ErrorMessage = "O desconto vai de 0% a 100%.")]
    public long? Percentual { get; set; }
}

public class ConvenioRequest
{
    public const int TamanhoDoNome = 60;

    [Required(ErrorMessage = "Informe o nome do convênio.")]
    [StringLength(TamanhoDoNome, ErrorMessage = "O nome tem no máximo 60 caracteres.")]
    public string? Nome { get; set; }

    /// <summary>Dia em que o convênio costuma pagar. Sem valor, vale o último dia do mês seguinte ao atendimento.</summary>
    [Range(1, 31, ErrorMessage = "O dia de vencimento vai de 1 a 31.")]
    public int? DiaVencimento { get; set; }

    /// <summary>Inativo não aparece para pacientes novos; o histórico continua.</summary>
    public bool Ativo { get; set; } = true;
}

/// <summary>Cadastra o convênio já com os tipos de atendimento e o valor de cada um.</summary>
public sealed class NovoConvenioRequest : ConvenioRequest, IValidatableObject
{
    public const int MaximoDeTipos = 20;

    [MinLength(1, ErrorMessage = "Informe ao menos um tipo de atendimento, com o valor.")]
    [MaxLength(MaximoDeTipos, ErrorMessage = "Informe no máximo 20 tipos de atendimento.")]
    public List<NovoTipoRequest> Tipos { get; set; } = [];

    public IEnumerable<ValidationResult> Validate(ValidationContext contexto)
    {
        foreach (var tipo in Tipos)
        {
            var resultados = new List<ValidationResult>();
            Validator.TryValidateObject(tipo, new(tipo), resultados, validateAllProperties: true);
            foreach (var r in resultados)
                yield return new(r.ErrorMessage, [nameof(Tipos)]);
        }
        if (Tipos.Select(t => t.Nome?.Trim().ToLowerInvariant()).Distinct().Count() != Tipos.Count)
            yield return new("Há dois tipos de atendimento com o mesmo nome.", [nameof(Tipos)]);
    }
}

public sealed class TipoRequest
{
    [Required(ErrorMessage = "Informe o nome do tipo de atendimento.")]
    [StringLength(NovoTipoRequest.TamanhoDoNome, ErrorMessage = "O nome tem no máximo 60 caracteres.")]
    public string? Nome { get; set; }
}

public sealed record TipoResponse(int Id, string Nome);

public sealed record ConvenioResponse(int Id, string Nome, int? DiaVencimento, bool Ativo, IReadOnlyList<TipoResponse> Tipos);
