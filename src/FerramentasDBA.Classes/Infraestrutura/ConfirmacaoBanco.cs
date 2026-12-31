namespace FerramentasDBA.Classes.Infraestrutura;

/// <summary>Regra da confirmação por nome do banco, usada em Produção.</summary>
public static class ConfirmacaoBanco
{
    /// <summary>
    /// Primeiras linhas de toda confirmação que altera algo. Sem banco (ação no
    /// nível do servidor), só o servidor.
    /// </summary>
    public static string Cabecalho(string? servidor, string? banco) =>
        $"Servidor: {servidor}" + (banco is null ? string.Empty : $"\nBanco: {banco}");

    /// <summary>
    /// O nome digitado tem de ser igual ao do banco, inclusive em maiúsculas e
    /// minúsculas (há servidores em que "Vendas" e "vendas" são bancos
    /// diferentes); só os espaços nas pontas são ignorados.
    /// </summary>
    public static bool NomeConfere(string? banco, string? digitado) =>
        !string.IsNullOrWhiteSpace(banco) &&
        string.Equals(banco.Trim(), digitado?.Trim(), StringComparison.Ordinal);
}
