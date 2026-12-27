using ConsultorioFinanceiro.Contratos;

namespace ConsultorioFinanceiro.Api.Dominio;

/// <summary>Valor de um tipo de atendimento a partir de uma data. O reajuste cria outra regra; esta não é editada.</summary>
public sealed class RegraDeValor : IDaUsuaria
{
    public int Id { get; set; }
    public int UsuariaId { get; set; }
    public Modalidade Modalidade { get; set; }
    public TipoDeAtendimento Tipo { get; set; }
    public long BrutoCentavos { get; set; }

    /// <summary>Em centésimos: 8% = 800.</summary>
    public long Percentual { get; set; }

    public DateOnly VigenteDesde { get; set; }
}

/// <summary>Tabela de valores com que uma conta nova começa. Cada conta reajusta a sua depois.</summary>
public static class ValoresIniciais
{
    /// <summary>Vale para qualquer sessão anterior ao primeiro reajuste.</summary>
    public static readonly DateOnly Inicio = new(2000, 1, 1);

    public static IEnumerable<RegraDeValor> Para(int usuariaId) =>
    [
        Regra(usuariaId, Modalidade.Cabefi, TipoDeAtendimento.Inicial, 107_00, 8_00),
        Regra(usuariaId, Modalidade.Cabefi, TipoDeAtendimento.Regular, 53_50, 8_00),
        Regra(usuariaId, Modalidade.Hospitalar, TipoDeAtendimento.GuiaSimples, 33_00, 10_00),
        Regra(usuariaId, Modalidade.Hospitalar, TipoDeAtendimento.GuiaDupla, 66_00, 10_00),
    ];

    private static RegraDeValor Regra(int usuariaId, Modalidade modalidade, TipoDeAtendimento tipo, long bruto, long percentual) => new()
    {
        UsuariaId = usuariaId, Modalidade = modalidade, Tipo = tipo, BrutoCentavos = bruto, Percentual = percentual, VigenteDesde = Inicio,
    };
}
