using System.Text.Json.Serialization;

namespace ConsultorioFinanceiro.Contratos;

/// <summary>Como o paciente é atendido. No convênio, qual convênio é um cadastro de cada conta.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<Modalidade>))]
public enum Modalidade
{
    Particular,
    AvaliacaoNeuropsicologica,
    Convenio,
    Social,
}

public static class RegrasDeModalidade
{
    /// <summary>No convênio o valor vem da tabela de valores; nas outras modalidades, do cadastro do paciente.</summary>
    public static bool EhConvenio(this Modalidade modalidade) => modalidade == Modalidade.Convenio;
}
