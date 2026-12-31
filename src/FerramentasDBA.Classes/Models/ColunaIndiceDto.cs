namespace FerramentasDBA.Classes.Models;

/// <summary>
/// Uma coluna-chave de um índice. A ordem é a da lista
/// <c>DefinicaoIndice.Colunas</c> (sys.index_columns.key_ordinal).
/// </summary>
public sealed class ColunaIndiceDto
{
    public string Nome { get; set; } = string.Empty;
    public bool Descendente { get; set; }
}
