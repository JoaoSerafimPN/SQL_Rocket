namespace FerramentasDBA.Classes.Infraestrutura;

/// <summary>Regras da escolha de banco nas telas que alteram dados.</summary>
public static class SelecaoDeBanco
{
    /// <summary>
    /// O banco que continua escolhido depois de atualizar a lista: o mesmo de
    /// antes, se ainda existir, ou nenhum. Nunca outro no lugar dele.
    /// </summary>
    public static string? AposAtualizar(string? escolhido, IEnumerable<string> bancos) =>
        escolhido is not null && bancos.Contains(escolhido, StringComparer.Ordinal) ? escolhido : null;
}
