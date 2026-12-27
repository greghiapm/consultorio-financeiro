using ConsultorioFinanceiro.Contratos;

namespace ConsultorioFinanceiro.Api.Dominio;

/// <summary>
/// Um atendimento. Modalidade, valor e percentual são cópias do momento do registro: mudar o cadastro ou reajustar o
/// convênio não altera o que já foi registrado.
/// </summary>
public sealed class Sessao : IDaUsuaria
{
    public int Id { get; set; }
    public int UsuariaId { get; set; }
    public int PacienteId { get; set; }
    public Paciente? Paciente { get; set; }
    public DateOnly Data { get; set; }
    public Modalidade Modalidade { get; set; }

    /// <summary>Cópia do convênio do paciente no dia: mudar o cadastro não muda a sessão.</summary>
    public int? ConvenioId { get; set; }
    public Convenio? Convenio { get; set; }

    public int? TipoId { get; set; }
    public TipoDoConvenio? Tipo { get; set; }
    public SituacaoDaSessao Situacao { get; private set; }
    public SituacaoDaGuia? Guia { get; set; }

    /// <summary>Valor cheio, guardado mesmo quando a situação não gera cobrança, para uma correção posterior.</summary>
    public long ValorCentavos { get; private set; }
    public long Percentual { get; private set; }

    public long BrutoCentavos { get; private set; }
    public long DescontoCentavos { get; private set; }
    public long LiquidoCentavos { get; private set; }

    /// <summary>O que há a receber por esta sessão. Null quando ela não gera valor.</summary>
    public Cobranca? Cobranca { get; set; }

    /// <summary>Define a situação e o valor cheio, e recalcula o que depende deles.</summary>
    public void Definir(SituacaoDaSessao situacao, long valor, long percentual)
    {
        (Situacao, ValorCentavos, Percentual) = (situacao, valor, percentual);
        var calculado = RegrasDeSessao.Calcular(Modalidade, situacao, valor, percentual);
        (BrutoCentavos, DescontoCentavos, LiquidoCentavos) = (calculado.Bruto, calculado.Desconto, calculado.Liquido);
        Guia = RegrasDeSessao.AjustarGuia(Modalidade, situacao, Guia);
    }
}
