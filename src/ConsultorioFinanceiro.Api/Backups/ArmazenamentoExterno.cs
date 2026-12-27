using System.Globalization;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;

namespace ConsultorioFinanceiro.Api.Backups;

/// <summary>
/// Envia arquivos a um armazenamento compatível com S3. Só grava, nunca lê nem apaga: a limpeza das cópias antigas e a
/// proteção contra exclusão são regras do próprio armazenamento, fora do alcance de quem invadir o servidor.
/// </summary>
public sealed class ArmazenamentoExterno(HttpClient http, OpcoesDeBackup opcoes, TimeProvider relogio)
{
    private readonly OpcoesDoExterno _externo = opcoes.Externo;

    public bool Ligado => !string.IsNullOrWhiteSpace(_externo.Endereco);

    public async Task EnviarAsync(string nome, byte[] conteudo, CancellationToken ct)
    {
        var endereco = new Uri($"{_externo.Endereco!.TrimEnd('/')}/{nome}");
        using var pedido = new HttpRequestMessage(HttpMethod.Put, endereco) { Content = new ByteArrayContent(conteudo) };
        Assinar(pedido, Convert.ToHexStringLower(SHA256.HashData(conteudo)), relogio.GetUtcNow(), _externo.Regiao, _externo.Id!, _externo.Segredo!);
        using var resposta = await http.SendAsync(pedido, ct);
        if (!resposta.IsSuccessStatusCode)
            throw new HttpRequestException($"O armazenamento externo respondeu {(int)resposta.StatusCode}.", null, resposta.StatusCode);
    }

    /// <summary>
    /// AWS Signature Version 4, o padrão que os serviços compatíveis com S3 aceitam. Espera um endereço só com letras,
    /// números, ponto, hífen e barra, sem parâmetros.
    /// </summary>
    public static void Assinar(HttpRequestMessage pedido, string hashDoConteudo, DateTimeOffset agora, string regiao, string id, string segredo)
    {
        var instante = agora.UtcDateTime.ToString("yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture);
        var dia = instante[..8];
        var endereco = pedido.RequestUri!;
        const string assinados = "host;x-amz-content-sha256;x-amz-date";
        var canonico = $"{pedido.Method}\n{endereco.AbsolutePath}\n\nhost:{endereco.Authority}\nx-amz-content-sha256:{hashDoConteudo}\nx-amz-date:{instante}\n\n{assinados}\n{hashDoConteudo}";
        var escopo = $"{dia}/{regiao}/s3/aws4_request";
        var aAssinar = $"AWS4-HMAC-SHA256\n{instante}\n{escopo}\n{Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(canonico)))}";

        var chave = Encoding.UTF8.GetBytes("AWS4" + segredo);
        foreach (var parte in new[] { dia, regiao, "s3", "aws4_request" })
            chave = HMACSHA256.HashData(chave, Encoding.UTF8.GetBytes(parte));
        var assinatura = Convert.ToHexStringLower(HMACSHA256.HashData(chave, Encoding.UTF8.GetBytes(aAssinar)));

        pedido.Headers.Add("x-amz-date", instante);
        pedido.Headers.Add("x-amz-content-sha256", hashDoConteudo);
        pedido.Headers.Authorization = new AuthenticationHeaderValue("AWS4-HMAC-SHA256",
            $"Credential={id}/{escopo}, SignedHeaders={assinados}, Signature={assinatura}");
    }
}
