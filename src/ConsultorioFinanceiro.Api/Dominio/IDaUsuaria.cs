namespace ConsultorioFinanceiro.Api.Dominio;

/// <summary>
/// Registro que pertence a uma conta. Cada psicóloga só vê, altera e referencia os próprios registros: o filtro está
/// no <see cref="Dados.FinanceiroDbContext"/>, e o banco recusa ligar um registro ao de outra conta.
/// </summary>
public interface IDaUsuaria
{
    int UsuariaId { get; set; }
}
