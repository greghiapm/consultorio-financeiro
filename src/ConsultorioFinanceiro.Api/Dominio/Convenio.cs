namespace ConsultorioFinanceiro.Api.Dominio;

/// <summary>Um convênio da conta, com os tipos de atendimento que ele paga. Não é apagado: tem histórico.</summary>
public sealed class Convenio : IDaUsuaria
{
    public int Id { get; set; }
    public int UsuariaId { get; set; }
    public required string Nome { get; set; }

    /// <summary>Dia em que costuma pagar. Sem valor, vale o último dia do mês seguinte ao atendimento.</summary>
    public int? DiaVencimento { get; set; }

    public bool Ativo { get; set; } = true;
    public List<TipoDoConvenio> Tipos { get; } = [];
}

/// <summary>Um tipo de atendimento de um convênio, como "atendimento inicial" ou "guia dupla". O valor fica nas regras.</summary>
public sealed class TipoDoConvenio : IDaUsuaria
{
    public int Id { get; set; }
    public int UsuariaId { get; set; }
    public int ConvenioId { get; set; }
    public Convenio? Convenio { get; set; }
    public required string Nome { get; set; }
}
