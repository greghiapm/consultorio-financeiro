using System.IO.Compression;
using System.Security.Cryptography;

namespace ConsultorioFinanceiro.Api.Backups;

/// <summary>
/// Compacta e criptografa a cópia que sai do servidor (AES-256-GCM). Quem guarda o arquivo não consegue lê-lo, e um
/// byte trocado faz a abertura falhar. Formato: marca, nonce, etiqueta e conteúdo.
/// </summary>
public static class CifraDeBackup
{
    public const string Extensao = ".cifrado";
    private static readonly byte[] Marca = "CFBK1"u8.ToArray();
    private static readonly Range DoNonce = Marca.Length..(Marca.Length + 12);
    private static readonly Range DaEtiqueta = DoNonce.End..(DoNonce.End.Value + 16);
    private static readonly int Inicio = DaEtiqueta.End.Value;

    public static string NovaChave() => Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));

    public static byte[] LerChave(string? texto)
    {
        var chave = new byte[32];
        return Convert.TryFromBase64String(texto?.Trim() ?? "", chave, out var lidos) && lidos == chave.Length
            ? chave
            : throw new InvalidOperationException("Backup__Chave precisa ser a chave gerada pelo comando gerar-chave-de-backup.");
    }

    public static byte[] Cifrar(byte[] conteudo, byte[] chave)
    {
        using var compactado = new MemoryStream();
        using (var gzip = new GZipStream(compactado, CompressionLevel.Optimal))
            gzip.Write(conteudo);
        var claro = compactado.ToArray();

        var arquivo = new byte[Inicio + claro.Length];
        Marca.CopyTo(arquivo, 0);
        var nonce = arquivo.AsSpan(DoNonce);
        var etiqueta = arquivo.AsSpan(DaEtiqueta);
        var cifrado = arquivo.AsSpan(Inicio);
        RandomNumberGenerator.Fill(nonce);
        using var aes = new AesGcm(chave, etiqueta.Length);
        aes.Encrypt(nonce, claro, cifrado, etiqueta, Marca);
        return arquivo;
    }

    /// <exception cref="CryptographicException">Chave errada ou arquivo alterado.</exception>
    public static byte[] Decifrar(byte[] arquivo, byte[] chave)
    {
        if (arquivo.Length <= Inicio || !arquivo.AsSpan().StartsWith(Marca))
            throw new CryptographicException("O arquivo não é um backup criptografado deste sistema.");
        var nonce = arquivo.AsSpan(DoNonce);
        var etiqueta = arquivo.AsSpan(DaEtiqueta);
        var cifrado = arquivo.AsSpan(Inicio);
        var claro = new byte[cifrado.Length];
        using (var aes = new AesGcm(chave, etiqueta.Length))
            aes.Decrypt(nonce, cifrado, etiqueta, claro, Marca);
        using var gzip = new GZipStream(new MemoryStream(claro), CompressionMode.Decompress);
        using var conteudo = new MemoryStream();
        gzip.CopyTo(conteudo);
        return conteudo.ToArray();
    }
}
