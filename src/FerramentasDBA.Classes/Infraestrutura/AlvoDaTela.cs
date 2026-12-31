namespace FerramentasDBA.Classes.Infraestrutura;

/// <summary>
/// De onde vieram os dados que estão na tela. Guardado no carregamento, é contra
/// ele que a seleção é comparada antes de gravar, e são os valores dele que vão
/// para o comando.
/// </summary>
/// <param name="Servidor">Servidor da conexão.</param>
/// <param name="Banco">Banco carregado. Nulo quer dizer "nível do servidor".</param>
/// <param name="Principal">Usuário (com banco) ou login (sem banco); nulo quando a tela não tem.</param>
public sealed record AlvoDaTela(string Servidor, string? Banco, string? Principal = null)
{
    /// <summary>
    /// Nulo quando pode gravar; senão, a mensagem para a tela. A comparação conta
    /// maiúsculas e minúsculas.
    /// </summary>
    public static string? MotivoParaRecusar(AlvoDaTela? carregado, AlvoDaTela selecionado)
    {
        if (carregado is null)
        {
            return "Carregue os dados antes de gravar. Nada foi alterado.";
        }

        if (carregado.Banco is not null && string.IsNullOrWhiteSpace(carregado.Banco)
            || selecionado.Banco is not null && string.IsNullOrWhiteSpace(selecionado.Banco))
        {
            return "Escolha o banco de dados. Nada foi alterado.";
        }

        return carregado == selecionado
            ? null
            : $"Os dados na tela são de {carregado.Descrever()}, e a seleção agora é {selecionado.Descrever()}. " +
              "Carregue de novo. Nada foi alterado.";
    }

    private string Descrever() =>
        $"servidor \"{Servidor}\"" +
        (Banco is null ? string.Empty : $", banco \"{Banco}\"") +
        (Principal is null ? string.Empty : $", {(Banco is null ? "login" : "usuário")} \"{Principal}\"");
}
