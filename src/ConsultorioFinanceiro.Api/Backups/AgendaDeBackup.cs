namespace ConsultorioFinanceiro.Api.Backups;

/// <summary>
/// De hora em hora, confere se falta a cópia ou o envio de hoje. Assim o backup acontece mesmo que o servidor reinicie, e
/// um envio que falhou é tentado de novo.
/// </summary>
public sealed class AgendaDeBackup(ServicoDeBackup backup, TimeProvider relogio, ILogger<AgendaDeBackup> registro) : BackgroundService
{
    public static readonly TimeSpan Intervalo = TimeSpan.FromHours(1);

    protected override async Task ExecuteAsync(CancellationToken parar)
    {
        await Task.Yield(); // não segura a partida do sistema
        while (!parar.IsCancellationRequested)
        {
            try
            {
                await backup.FazerODiaAsync(parar);
            }
            catch (Exception e) when (e is not OperationCanceledException || !parar.IsCancellationRequested)
            {
                registro.LogError(e, "O backup do dia falhou. Nova tentativa em uma hora.");
            }
            try
            {
                await Task.Delay(Intervalo, relogio, parar);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }
}
