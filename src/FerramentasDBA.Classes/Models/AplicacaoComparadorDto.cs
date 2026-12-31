namespace FerramentasDBA.Classes.Models;

/// <summary>Item que o Comparador não aplica, com o motivo.</summary>
public sealed record ItemRecusadoDto(string Item, IReadOnlyList<string> Motivos);

/// <summary>
/// O que um "Aplicar" do Comparador faria, montado antes da confirmação. A tela
/// mostra e pergunta a partir dele, e só é executado o mesmo <see cref="Lote"/>.
/// </summary>
public sealed class AplicacaoComparadorDto
{
    /// <summary>T-SQL dos aplicáveis, para rodar numa transação só. Vazio quando não há o que aplicar.</summary>
    public string Lote { get; init; } = string.Empty;

    public IReadOnlyList<string> Aplicaveis { get; init; } = Array.Empty<string>();

    public IReadOnlyList<ItemRecusadoDto> Recusados { get; init; } = Array.Empty<ItemRecusadoDto>();

    /// <summary>Quantos só existem no lado alterado e ficam como estão.</summary>
    public int SoNoAlvo { get; init; }

    public IReadOnlyList<string> Avisos { get; init; } = Array.Empty<string>();
}
