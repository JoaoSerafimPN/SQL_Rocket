namespace FerramentasDBA.Classes.Models;

/// <summary>
/// Definição de uma coluna de tabela, coletada de um dos dois bancos comparados em
/// "Comparador &gt; Banco de dados". Preenchida em
/// Modulo_Comparador.ObterDefinicoesColunasAsync; as regras de comparação, recusa
/// e montagem dos comandos estão em Infraestrutura.ScriptColuna.
/// </summary>
public sealed record ColunaTabelaDto
{
    public string Esquema { get; init; } = string.Empty;
    public string Tabela { get; init; } = string.Empty;
    public string NomeColuna { get; init; } = string.Empty;

    /// <summary>Posição da coluna na tabela (sys.columns.column_id) — usada só para preservar a ordem original ao montar um CREATE TABLE do zero.</summary>
    public int Posicao { get; init; }

    public string TipoDado { get; init; } = string.Empty;

    /// <summary>Tamanho em caracteres/bytes para tipos char/varchar/nchar/nvarchar/binary/varbinary (-1 = MAX); null para tipos sem tamanho.</summary>
    public int? MaxLength { get; init; }

    /// <summary>Precisão para tipos decimal/numeric; null para os demais.</summary>
    public byte? Precisao { get; init; }

    /// <summary>Escala para tipos decimal/numeric e casas dos segundos para time/datetime2/datetimeoffset; null para os demais.</summary>
    public byte? Escala { get; init; }

    /// <summary>Dimensões de uma coluna vector (sys.columns.vector_dimensions); null para os demais tipos.</summary>
    public int? Dimensoes { get; init; }

    /// <summary>Coluna vector com tipo base float16 (sys.columns.vector_base_type = 1); o padrão é float32.</summary>
    public bool VetorFloat16 { get; init; }

    public bool Nulavel { get; init; }
    public bool IsIdentity { get; init; }

    /// <summary>Collation da coluna de texto; null quando o tipo não tem collation.</summary>
    public string? Collation { get; init; }

    /// <summary>Tem máscara de dados (MASKED).</summary>
    public bool Mascara { get; init; }

    public bool Sparse { get; init; }

    /// <summary>Tipo sysname: não aceita COLLATE.</summary>
    public bool SemCollate { get; init; }

    /// <summary>O que os comandos do Comparador não sabem copiar (cada item é um motivo de recusa).</summary>
    public IReadOnlyList<string> Recursos { get; init; } = Array.Empty<string>();

    public string TabelaCompleta => $"{Esquema}.{Tabela}";

    /// <summary>Resumo legível da definição, usado nas colunas "Definição na Origem/no Destino" da grade de comparação.</summary>
    public string Resumo
    {
        get
        {
            var tamanho = MaxLength.HasValue
                ? $"({(MaxLength.Value == -1 ? "MAX" : MaxLength.Value.ToString())})"
                : Precisao.HasValue
                    ? $"({Precisao}, {Escala ?? 0})"
                    : Dimensoes.HasValue
                        ? $"({Dimensoes}{(VetorFloat16 ? ", float16" : string.Empty)})"
                        : Escala.HasValue ? $"({Escala})" : string.Empty;

            var texto = $"{TipoDado}{tamanho}";
            if (Collation is not null)
            {
                texto += $" COLLATE {Collation}";
            }

            texto += Nulavel ? " NULL" : " NOT NULL";
            if (IsIdentity)
            {
                texto += " IDENTITY";
            }

            if (Mascara)
            {
                texto += " MASKED";
            }

            if (Sparse)
            {
                texto += " SPARSE";
            }

            return texto;
        }
    }
}
