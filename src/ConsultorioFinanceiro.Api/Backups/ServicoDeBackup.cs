using System.Globalization;
using ConsultorioFinanceiro.Api.Dados;
using ConsultorioFinanceiro.Contratos;
using Microsoft.Data.Sqlite;

namespace ConsultorioFinanceiro.Api.Backups;

/// <summary>Cópias do banco feitas com o sistema em uso, uma por dia, e o envio delas para fora do servidor.</summary>
public sealed class ServicoDeBackup(
    PastaDeDados pasta, Calendario calendario, OpcoesDeBackup opcoes, IHttpClientFactory clientes, TimeProvider relogio, ILogger<ServicoDeBackup> registro)
{
    public const int Guardados = 30;
    private const string Prefixo = "financeiro-";
    private const string Formato = "yyyy-MM-dd";

    // o diário e o botão de baixar não podem limpar ou criar arquivos ao mesmo tempo
    private readonly SemaphoreSlim _vez = new(1, 1);
    private bool _falhou;

    private string MarcaDeEnvio => Path.Combine(pasta.Backups, "ultimo-envio.txt");

    public BackupResponse Situacao()
    {
        var dias = Dias();
        var enviado = UltimoEnvio();
        return new(dias.Count > 0 ? dias[^1] : null, dias.Count, Externo().Ligado, enviado, _falhou && enviado != calendario.Hoje);
    }

    /// <summary>Faz o que ainda falta hoje: a cópia, a limpeza das antigas e o envio.</summary>
    public async Task FazerODiaAsync(CancellationToken ct)
    {
        await _vez.WaitAsync(ct);
        try
        {
            var hoje = calendario.Hoje;
            var arquivo = Path.Combine(pasta.Backups, $"{Prefixo}{hoje.ToString(Formato, CultureInfo.InvariantCulture)}.db");
            if (!File.Exists(arquivo))
            {
                CopiaDoBanco.Copiar(pasta.Banco, arquivo);
                foreach (var antigo in Dias().SkipLast(Guardados))
                    File.Delete(Path.Combine(pasta.Backups, $"{Prefixo}{antigo.ToString(Formato, CultureInfo.InvariantCulture)}.db"));
                registro.LogInformation("Backup do dia pronto.");
            }

            var externo = Externo();
            if (!externo.Ligado || UltimoEnvio() == hoje)
                return;
            _falhou = true; // até prova em contrário
            var cifrado = CifraDeBackup.Cifrar(await File.ReadAllBytesAsync(arquivo, ct), CifraDeBackup.LerChave(opcoes.Chave));
            await externo.EnviarAsync(Path.GetFileName(arquivo) + CifraDeBackup.Extensao, cifrado, ct);
            await File.WriteAllTextAsync(MarcaDeEnvio, hoje.ToString(Formato, CultureInfo.InvariantCulture), ct);
            _falhou = false;
            registro.LogInformation("Backup do dia enviado ao armazenamento externo.");
        }
        finally
        {
            _vez.Release();
        }
    }

    /// <summary>Uma cópia deste instante, para baixar. Não fica no servidor.</summary>
    public async Task<byte[]> CopiarAgoraAsync(CancellationToken ct)
    {
        var temporario = Path.Combine(pasta.Backups, $"baixar-{Guid.NewGuid():N}.tmp");
        try
        {
            CopiaDoBanco.Copiar(pasta.Banco, temporario);
            return await File.ReadAllBytesAsync(temporario, ct);
        }
        finally
        {
            File.Delete(temporario);
        }
    }

    private ArmazenamentoExterno Externo() => new(clientes.CreateClient(nameof(ArmazenamentoExterno)), opcoes, relogio);

    private DateOnly? UltimoEnvio() => File.Exists(MarcaDeEnvio) ? Dia(File.ReadAllText(MarcaDeEnvio)) : null;

    private List<DateOnly> Dias() => [.. Directory.EnumerateFiles(pasta.Backups, Prefixo + "*.db")
        .Select(a => Dia(Path.GetFileNameWithoutExtension(a)[Prefixo.Length..])).OfType<DateOnly>().Order()];

    private static DateOnly? Dia(string texto) =>
        DateOnly.TryParseExact(texto.Trim(), Formato, CultureInfo.InvariantCulture, DateTimeStyles.None, out var dia) ? dia : null;
}

public static class CopiaDoBanco
{
    /// <summary>
    /// <c>VACUUM INTO</c> é seguro com o banco em uso. A cópia é conferida e só então recebe o nome definitivo, para um
    /// arquivo pela metade nunca passar por backup.
    /// </summary>
    public static void Copiar(string banco, string destino)
    {
        var provisorio = destino + ".parcial";
        File.Delete(provisorio);
        using (var conexao = Abrir(banco, SqliteOpenMode.ReadWrite))
        {
            using var comando = conexao.CreateCommand();
            comando.CommandText = "VACUUM INTO $destino";
            comando.Parameters.AddWithValue("$destino", provisorio);
            comando.ExecuteNonQuery();
        }
        if (!Integro(provisorio))
            throw new InvalidOperationException("A cópia do banco não passou na conferência.");
        File.Move(provisorio, destino, overwrite: true);
    }

    public static bool Integro(string banco)
    {
        try
        {
            using var conexao = Abrir(banco, SqliteOpenMode.ReadOnly);
            using var comando = conexao.CreateCommand();
            comando.CommandText = "PRAGMA integrity_check";
            return comando.ExecuteScalar() as string == "ok";
        }
        catch (SqliteException)
        {
            return false;
        }
    }

    public static SqliteConnection Abrir(string banco, SqliteOpenMode modo)
    {
        // sem pool: o arquivo precisa estar livre assim que a conexão fecha
        var conexao = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = banco, Mode = modo, Pooling = false }.ToString());
        conexao.Open();
        return conexao;
    }
}
