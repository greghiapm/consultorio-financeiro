namespace ConsultorioFinanceiro.Contratos;

/// <summary>"Hoje" no consultório, qualquer que seja o fuso do servidor ou do aparelho.</summary>
public sealed class Calendario(TimeProvider relogio)
{
    private static readonly TimeZoneInfo Fuso = TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo");

    public DateOnly Hoje => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(relogio.GetUtcNow(), Fuso).DateTime);

    /// <summary>Um instante gravado em UTC, no horário do consultório.</summary>
    public static DateTime Local(DateTime utc) => TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), Fuso);
}
