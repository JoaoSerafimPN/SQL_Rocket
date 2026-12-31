namespace FerramentasDBA.Classes.Infraestrutura;

/// <summary>Frase em destaque no resumo das telas de Comparador.</summary>
public static class ResumoComparacao
{
    public const string TudoIgual = "Tudo igual!";

    public static string Titulo(int total, int diferentes, int ausentes, string nomeItemPlural, int observacoes)
    {
        if (total == 0)
        {
            return $"Nenhum(a) {nomeItemPlural} encontrado(a).";
        }

        if (diferentes > 0 || ausentes > 0)
        {
            return $"{diferentes + ausentes} diferença(s) em {total} {nomeItemPlural}";
        }

        // Coluna "Igual" com observação (collation, MASKED, recurso) não é "tudo igual".
        return observacoes > 0 ? $"Estrutura igual, {observacoes} observação(ões)" : TudoIgual;
    }
}
