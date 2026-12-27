namespace ConsultorioFinanceiro.Api.Acesso;

/// <summary>
/// Saída para senha esquecida: <c>dotnet ConsultorioFinanceiro.Api.dll redefinir-senha [usuario]</c>, executado por
/// quem administra a hospedagem. O usuário é obrigatório quando há mais de uma conta. Não existe rota nem tela para isso.
/// </summary>
public static class ComandoRedefinirSenha
{
    public const string Nome = "redefinir-senha";

    /// <returns>Código de saída do processo.</returns>
    public static async Task<int> ExecutarAsync(IServiceProvider servicos, string[] args, TextWriter saida)
    {
        await using var escopo = servicos.CreateAsyncScope();
        var usuario = ArgumentosDeComando.Depois(args, Nome);
        var resultado = await escopo.ServiceProvider.GetRequiredService<ServicoDeAcesso>().RedefinirAsync(usuario);
        switch (resultado.Situacao)
        {
            case ResultadoDaRedefinicao.Situacoes.InformeOUsuario:
                await saida.WriteLineAsync($"Há mais de uma conta. Informe o usuário: {Nome} nome.do.usuario");
                return 1;
            case ResultadoDaRedefinicao.Situacoes.NaoEncontrada:
                await saida.WriteLineAsync(usuario is null
                    ? "Ainda não há usuária cadastrada. Configure Acesso__UsuarioInicial e Acesso__SenhaInicial e inicie o sistema."
                    : "Usuário não encontrado.");
                return 1;
        }
        await saida.WriteLineAsync($"Usuário: {resultado.Usuario}");
        await saida.WriteLineAsync($"Senha provisória: {resultado.Senha}");
        await saida.WriteLineAsync("Os acessos abertos foram encerrados. A troca da senha é obrigatória na próxima entrada.");
        return 0;
    }
}

/// <summary>
/// Conta de outra psicóloga: <c>dotnet ConsultorioFinanceiro.Api.dll criar-conta nome.do.usuario</c>, executado por
/// quem administra a hospedagem. Mostra a senha provisória, que a pessoa troca na primeira entrada.
/// </summary>
public static class ComandoCriarConta
{
    public const string Nome = "criar-conta";

    /// <returns>Código de saída do processo.</returns>
    public static async Task<int> ExecutarAsync(IServiceProvider servicos, string[] args, TextWriter saida)
    {
        if (ArgumentosDeComando.Depois(args, Nome) is not { } usuario)
        {
            await saida.WriteLineAsync($"Informe o usuário da conta nova: {Nome} nome.do.usuario");
            return 1;
        }
        await using var escopo = servicos.CreateAsyncScope();
        if (await escopo.ServiceProvider.GetRequiredService<ServicoDeAcesso>().CriarContaAsync(usuario) is not { } senha)
        {
            await saida.WriteLineAsync($"Não foi possível criar: o usuário já existe, tem espaço ou passa de {ServicoDeAcesso.TamanhoDoUsuario} caracteres.");
            return 1;
        }
        await saida.WriteLineAsync($"Usuário: {usuario.Trim()}");
        await saida.WriteLineAsync($"Senha provisória: {senha}");
        await saida.WriteLineAsync("A troca da senha é obrigatória na primeira entrada.");
        return 0;
    }
}

internal static class ArgumentosDeComando
{
    /// <summary>O argumento logo depois do comando, se houver e não for uma opção.</summary>
    public static string? Depois(string[] args, string comando)
    {
        var posicao = Array.IndexOf(args, comando);
        return posicao >= 0 && posicao + 1 < args.Length && !args[posicao + 1].StartsWith('-') ? args[posicao + 1] : null;
    }
}
