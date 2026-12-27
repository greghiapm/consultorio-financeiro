using System.Security.Cryptography;
using ConsultorioFinanceiro.Api.Dados;
using ConsultorioFinanceiro.Contratos;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace ConsultorioFinanceiro.Api.Backups;

/// <summary>
/// <c>dotnet ConsultorioFinanceiro.Api.dll restaurar</c> lista os backups; com um arquivo, mostra os totais dele; com
/// <c>--confirmar</c>, troca o banco. Roda antes das migrações, para funcionar mesmo com o banco atual estragado.
/// </summary>
public static class ComandoRestaurar
{
    public const string Nome = "restaurar";
    public const string Confirmar = "--confirmar";

    /// <returns>Código de saída do processo.</returns>
    public static async Task<int> ExecutarAsync(string[] args, PastaDeDados pasta, OpcoesDeBackup opcoes, TimeProvider relogio, TextWriter saida)
    {
        var confirmado = args.Contains(Confirmar);
        var arquivo = args.SkipWhile(a => a != Nome).Skip(1).FirstOrDefault(a => !a.StartsWith("--", StringComparison.Ordinal));
        if (arquivo is null)
        {
            await saida.WriteLineAsync($"Backups em {pasta.Backups}:");
            foreach (var backup in Directory.EnumerateFiles(pasta.Backups, "*.db").Order())
                await saida.WriteLineAsync("  " + Path.GetFileName(backup));
            await saida.WriteLineAsync($"Para conferir um deles: {Nome} ARQUIVO. Para restaurar: {Nome} ARQUIVO {Confirmar}");
            return 0;
        }

        var origem = File.Exists(arquivo) ? arquivo : Path.Combine(pasta.Backups, Path.GetFileName(arquivo));
        if (!File.Exists(origem))
            return await FalharAsync("Arquivo não encontrado.");
        var temporario = Path.Combine(pasta.Backups, $"restaurar-{Guid.NewGuid():N}.tmp");
        try
        {
            if (origem.EndsWith(CifraDeBackup.Extensao, StringComparison.OrdinalIgnoreCase))
                await File.WriteAllBytesAsync(temporario, CifraDeBackup.Decifrar(await File.ReadAllBytesAsync(origem), CifraDeBackup.LerChave(opcoes.Chave)));
            else
                File.Copy(origem, temporario);

            // a cópia pode ser de uma versão mais antiga do sistema: atualiza antes de contar
            if (!CopiaDoBanco.Integro(temporario) || !await AtualizarAsync(temporario))
                return await FalharAsync("O arquivo está estragado, não é um backup deste sistema ou é de uma versão mais nova.");
            var totais = Totais(temporario);
            await saida.WriteLineAsync("No backup: " + totais);
            if (!confirmado)
            {
                await saida.WriteLineAsync($"Nada foi alterado. Para trocar o banco atual por este, repita com {Confirmar}.");
                return 0;
            }

            var guardado = Path.Combine(pasta.Backups, $"antes-da-restauracao-{relogio.GetUtcNow():yyyyMMdd-HHmmss}.db");
            if (File.Exists(pasta.Banco))
            {
                if (CopiaDoBanco.Integro(pasta.Banco))
                    CopiaDoBanco.Copiar(pasta.Banco, guardado);
                else // estragado: sai do caminho, com os arquivos auxiliares, em vez de ser apagado
                    foreach (var fim in new[] { "", "-wal", "-shm" })
                        if (File.Exists(pasta.Banco + fim))
                            File.Move(pasta.Banco + fim, guardado + ".estragado" + fim);
            }

            // a API de backup do SQLite troca o conteúdo com as travas corretas, mesmo com o sistema no ar
            using (var de = CopiaDoBanco.Abrir(temporario, SqliteOpenMode.ReadOnly))
            using (var para = CopiaDoBanco.Abrir(pasta.Banco, SqliteOpenMode.ReadWriteCreate))
                de.BackupDatabase(para);
            if (!CopiaDoBanco.Integro(pasta.Banco) || Totais(pasta.Banco) != totais)
                return await FalharAsync($"A conferência depois da troca falhou. O banco anterior está em {guardado}.");
            await saida.WriteLineAsync("Restaurado e conferido: " + Totais(pasta.Banco));
            await saida.WriteLineAsync($"O banco anterior ficou em {Path.GetFileName(guardado)}. Reinicie o sistema.");
            return 0;
        }
        catch (Exception e) when (e is CryptographicException or InvalidOperationException or InvalidDataException)
        {
            return await FalharAsync($"Não foi possível abrir o backup: {e.Message}");
        }
        finally
        {
            foreach (var fim in new[] { "", "-wal", "-shm" })
                File.Delete(temporario + fim);
        }

        async Task<int> FalharAsync(string motivo)
        {
            await saida.WriteLineAsync(motivo);
            return 1;
        }
    }

    /// <summary>Conta e soma o que não pode se perder. Dois bancos iguais têm o mesmo texto.</summary>
    public static string Totais(string banco)
    {
        using var conexao = CopiaDoBanco.Abrir(banco, SqliteOpenMode.ReadOnly);
        return $"{Ler("SELECT COUNT(*) FROM Pacientes")} pacientes, {Ler("SELECT COUNT(*) FROM Sessoes")} sessões, "
            + $"produção líquida em sessões de {Moeda("SELECT SUM(LiquidoCentavos) FROM Sessoes")}, "
            + $"cobranças de {Moeda("SELECT SUM(ValorCentavos) FROM Cobrancas")}, "
            + $"recebido {Moeda("SELECT SUM(ValorCentavos) FROM Recebimentos")}, "
            + $"aplicado {Moeda("SELECT SUM(ValorCentavos) FROM Alocacoes")}.";

        long Ler(string consulta)
        {
            using var comando = conexao.CreateCommand();
            comando.CommandText = consulta;
            return comando.ExecuteScalar() is long valor ? valor : 0;
        }

        string Moeda(string consulta) => Formatos.Moeda(Ler(consulta));
    }

    private static async Task<bool> AtualizarAsync(string banco)
    {
        await using var db = new FinanceiroDbContext(new DbContextOptionsBuilder<FinanceiroDbContext>()
            .UseSqlite(new SqliteConnectionStringBuilder { DataSource = banco, Pooling = false }.ToString()).Options);
        try
        {
            var aplicadas = (await db.Database.GetAppliedMigrationsAsync()).ToList();
            if (aplicadas.Count == 0 || aplicadas.Except(db.Database.GetMigrations()).Any())
                return false;
            await db.Database.MigrateAsync();
            return true;
        }
        catch (SqliteException)
        {
            return false;
        }
    }
}
