using Microsoft.JSInterop;

namespace ConsultorioFinanceiro.Web.Services;

/// <summary>Salva um arquivo no aparelho pelo módulo <c>js/arquivos.js</c>.</summary>
public sealed class Arquivos(IJSRuntime js)
{
    public async Task SalvarAsync(ArquivoBaixado arquivo)
    {
        await using var modulo = await js.InvokeAsync<IJSObjectReference>("import", "./js/arquivos.js");
        await modulo.InvokeVoidAsync("salvar", arquivo.Nome, arquivo.Tipo, arquivo.Conteudo);
    }
}
