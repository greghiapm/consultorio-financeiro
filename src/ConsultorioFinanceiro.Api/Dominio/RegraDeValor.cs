namespace ConsultorioFinanceiro.Api.Dominio;

/// <summary>Valor de um tipo de atendimento a partir de uma data. O reajuste cria outra regra; esta não é editada.</summary>
public sealed class RegraDeValor : IDaUsuaria
{
    public int Id { get; set; }
    public int UsuariaId { get; set; }
    public int TipoId { get; set; }
    public TipoDoConvenio? Tipo { get; set; }
    public long BrutoCentavos { get; set; }

    /// <summary>Em centésimos: 8% = 800.</summary>
    public long Percentual { get; set; }

    public DateOnly VigenteDesde { get; set; }

    /// <summary>Vale para qualquer sessão anterior ao primeiro reajuste.</summary>
    public static readonly DateOnly Inicio = new(2000, 1, 1);
}
