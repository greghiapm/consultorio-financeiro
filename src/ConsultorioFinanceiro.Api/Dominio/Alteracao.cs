using ConsultorioFinanceiro.Contratos;

namespace ConsultorioFinanceiro.Api.Dominio;

/// <summary>
/// O que mudou em valores, recebimentos e exclusões, de quanto para quanto e quando. O banco recusa alterar ou apagar
/// estes registros. Guarda só o número do paciente, nunca o nome: anonimizar o cadastro também anonimiza o histórico.
/// </summary>
public sealed class Alteracao
{
    public int Id { get; set; }
    public DateTime OcorridaEmUtc { get; set; }
    public AssuntoDaAlteracao Assunto { get; set; }
    public AcaoDaAlteracao Acao { get; set; }
    public int? RegistroId { get; set; }
    public int? PacienteId { get; set; }
    public required string Campo { get; set; }
    public string? De { get; set; }
    public string? Para { get; set; }
}
