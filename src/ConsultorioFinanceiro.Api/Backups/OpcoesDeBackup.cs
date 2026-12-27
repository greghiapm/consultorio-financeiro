namespace ConsultorioFinanceiro.Api.Backups;

/// <summary>Seção <c>Backup</c> da configuração. Chaves só por variável de ambiente ou cofre da hospedagem.</summary>
public sealed class OpcoesDeBackup
{
    /// <summary>Faz a cópia diária sozinho.</summary>
    public bool Automatico { get; set; } = true;

    /// <summary>Criptografa a cópia externa. Sem ela não se abre o arquivo: guarde-a fora do servidor.</summary>
    public string? Chave { get; set; }

    public OpcoesDoExterno Externo { get; set; } = new();

    /// <summary>Configuração pela metade impede a partida: melhor do que descobrir no dia da restauração.</summary>
    public void Conferir()
    {
        if (string.IsNullOrWhiteSpace(Externo.Endereco))
            return;
        CifraDeBackup.LerChave(Chave);
        if (string.IsNullOrWhiteSpace(Externo.Id) || string.IsNullOrWhiteSpace(Externo.Segredo))
            throw new InvalidOperationException("Defina também Backup__Externo__Id e Backup__Externo__Segredo.");
        if (!Uri.TryCreate(Externo.Endereco, UriKind.Absolute, out var endereco) || (endereco.Scheme != Uri.UriSchemeHttps && !endereco.IsLoopback))
            throw new InvalidOperationException("Backup__Externo__Endereco precisa ser um endereço https.");
    }
}

/// <summary>Armazenamento compatível com S3, como Cloudflare R2 e Backblaze B2. Sem endereço, o envio fica desligado.</summary>
public sealed class OpcoesDoExterno
{
    /// <summary>Endereço do serviço com o nome do bucket: <c>https://conta.r2.cloudflarestorage.com/bucket</c>.</summary>
    public string? Endereco { get; set; }
    public string Regiao { get; set; } = "auto";
    public string? Id { get; set; }
    public string? Segredo { get; set; }
}
