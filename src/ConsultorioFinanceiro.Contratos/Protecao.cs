using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace ConsultorioFinanceiro.Contratos;

/// <param name="ExternoLigado">Há um armazenamento fora do servidor configurado.</param>
/// <param name="FalhaExterna">O último envio falhou e o de hoje ainda não foi feito.</param>
public sealed record BackupResponse(DateOnly? Ultimo, int Guardados, bool ExternoLigado, DateOnly? UltimoEnvio, bool FalhaExterna);

[JsonConverter(typeof(JsonStringEnumConverter<AssuntoDaAlteracao>))]
public enum AssuntoDaAlteracao
{
    ValorDeConvenio,
    VencimentoDeConvenio,
    Paciente,
    Sessao,
    Cobranca,
    Avaliacao,
    Recebimento,
}

[JsonConverter(typeof(JsonStringEnumConverter<AcaoDaAlteracao>))]
public enum AcaoDaAlteracao
{
    Criacao,
    Alteracao,
    Exclusao,
}

/// <param name="Campo">O que mudou. Na exclusão, um resumo do registro inteiro.</param>
public sealed record AlteracaoResponse(
    int Id, DateTime OcorridaEmUtc, AssuntoDaAlteracao Assunto, AcaoDaAlteracao Acao, int? RegistroId,
    int? PacienteId, string? Paciente, string Campo, string? De, string? Para);

public sealed class BuscarAlteracoesRequest
{
    [EnumDataType(typeof(AssuntoDaAlteracao))]
    public AssuntoDaAlteracao? Assunto { get; set; }

    public int? PacienteId { get; set; }

    [Range(1, 100_000)]
    public int Pagina { get; set; } = 1;
}
