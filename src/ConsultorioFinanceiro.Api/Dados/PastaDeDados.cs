namespace ConsultorioFinanceiro.Api.Dados;

/// <summary>
/// Tudo o que precisa sobreviver a um reinício fica em uma só pasta: o banco e as chaves que protegem o login.
/// Em produção ela é o disco persistente.
/// </summary>
public sealed class PastaDeDados
{
    public PastaDeDados(string raiz)
    {
        Raiz = Path.GetFullPath(raiz);
        Directory.CreateDirectory(Chaves);
        Directory.CreateDirectory(Backups);
    }

    public string Raiz { get; }
    public string Chaves => Path.Combine(Raiz, "chaves");
    public string Backups => Path.Combine(Raiz, "backups");
    public string Banco => Path.Combine(Raiz, "financeiro.db");
    public string ConexaoDoBanco => $"Data Source={Banco}";
}
