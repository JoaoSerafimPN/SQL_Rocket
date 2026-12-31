namespace FerramentasDBA.Classes.Infraestrutura;

/// <summary>Regras de alteração de coluna, sem conexão.</summary>
public static class ScriptColuna
{
    /// <summary>
    /// Proteções que um ALTER COLUMN poderia tirar sem aviso. Vazia quando a
    /// coluna não tem nenhuma.
    /// </summary>
    public static List<string> MotivosDeProtecao(bool mascara, bool sparse)
    {
        var motivos = new List<string>();
        if (mascara)
        {
            motivos.Add("tem máscara de dados (MASKED), que poderia ser perdida");
        }

        if (sparse)
        {
            motivos.Add("é SPARSE, e isso poderia ser perdido");
        }

        return motivos;
    }
}
