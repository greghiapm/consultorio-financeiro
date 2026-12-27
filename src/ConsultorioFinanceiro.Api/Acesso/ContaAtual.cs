using System.Globalization;
using System.Security.Claims;

namespace ConsultorioFinanceiro.Api.Acesso;

/// <summary>
/// De quem são os dados deste pedido: a conta que entrou. Fora de um pedido (comandos de linha, criação de conta),
/// quem chama define a conta com <see cref="Usar"/>. Sem conta, as consultas não devolvem nenhum registro.
/// </summary>
public sealed class ContaAtual(IHttpContextAccessor? http = null)
{
    private int? _definida;

    public int? UsuariaId => _definida
        ?? (int.TryParse(http?.HttpContext?.User.FindFirstValue(ClaimTypes.NameIdentifier), NumberStyles.None,
            CultureInfo.InvariantCulture, out var id) && http!.HttpContext!.User.Identity?.IsAuthenticated == true ? id : null);

    public void Usar(int usuariaId) => _definida = usuariaId;
}
