namespace FerramentasDBA.Classes.Models;

/// <summary>
/// Resultado da execução de um ALTER COLUMN de mudança de collation
/// (Modulo_Admin.AlterarCollationColunasAsync) — uma linha do .txt de log
/// que a tela "Collation &gt; Collation Manager" gera ao final das ações
/// "Mudar a collation das colunas"/"das tabelas": quando
/// <see cref="Sucesso"/> é falso, <see cref="MensagemErro"/> traz o motivo
/// (ex.: coluna usada em chave estrangeira, computed column ou publicada
/// por replicação, ou um índice de tipo não suportado pela recriação
/// automática — casos em que o SQL Server recusa o ALTER COLUMN).
/// </summary>
public sealed class ResultadoAlteracaoColunaDto
{
    public string Esquema { get; set; } = string.Empty;
    public string Tabela { get; set; } = string.Empty;
    public string Coluna { get; set; } = string.Empty;
    public string Script { get; set; } = string.Empty;
    public bool Sucesso { get; set; }
    public string? MensagemErro { get; set; }

    /// <summary>
    /// Nomes dos índices removidos e recriados na mesma transação deste ALTER
    /// COLUMN (separados por vírgula) — nulo quando a coluna não participava de
    /// nenhum índice ou quando <see cref="Sucesso"/> é falso (nada mudou).
    /// </summary>
    public string? IndicesRecriados { get; set; }
}
