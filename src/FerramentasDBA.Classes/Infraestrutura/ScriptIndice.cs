using FerramentasDBA.Classes.Models;

namespace FerramentasDBA.Classes.Infraestrutura;

/// <summary>Chave estrangeira apoiada no índice (a tabela é a que tem a chave estrangeira).</summary>
public sealed record ChaveEstrangeiraDependente(string Nome, string Tabela);

/// <summary>
/// Tudo o que o programa precisa saber de um índice para excluí-lo e recriá-lo
/// igual, ou para recusar. Preenchida em Modulo_Indices.PrepararRecriacaoAsync.
/// Os valores iniciais são os padrões do SQL Server.
/// </summary>
public sealed record DefinicaoIndice
{
    public required string Esquema { get; init; }
    public required string Tabela { get; init; }
    public required string Nome { get; init; }

    /// <summary>sys.indexes.type_desc.</summary>
    public required string Tipo { get; init; }

    public bool Unico { get; init; }
    public bool ChavePrimaria { get; init; }
    public bool RestricaoUnica { get; init; }
    public IReadOnlyList<ColunaIndiceDto> Colunas { get; init; } = Array.Empty<ColunaIndiceDto>();
    public IReadOnlyList<string> Incluidas { get; init; } = Array.Empty<string>();
    public string? Filtro { get; init; }

    public int FillFactor { get; init; }
    public bool PadIndex { get; init; }
    public bool IgnorarChaveDuplicada { get; init; }
    public bool SemRecalculoEstatistica { get; init; }
    public bool BloqueioDeLinha { get; init; } = true;
    public bool BloqueioDePagina { get; init; } = true;
    public bool OtimizarChaveSequencial { get; init; }

    /// <summary>NONE, ROW ou PAGE. Nulo: não foi possível ler, e o índice é recusado.</summary>
    public string? Compressao { get; init; }

    /// <summary>Nulo: não foi possível ler, e o índice é recusado.</summary>
    public string? Filegroup { get; init; }

    public IReadOnlyList<ChaveEstrangeiraDependente> ChavesEstrangeiras { get; init; } = Array.Empty<ChaveEstrangeiraDependente>();

    // Situações que o script não sabe repetir.
    public bool Particionado { get; init; }
    public bool Desabilitado { get; init; }
    public bool OutroIndiceDesabilitado { get; init; }
    public bool Hipotetico { get; init; }
    public bool CriadoPeloAjusteAutomatico { get; init; }
    public bool CompressaoXml { get; init; }
    public bool SuprimeAvisoDeDuplicada { get; init; }
    public bool AmostraFixaNaEstatistica { get; init; }
    public bool TemDescricao { get; init; }
    public bool EmViewIndexada { get; init; }
    public bool TabelaComFilestream { get; init; }
    public bool TabelaEmMemoria { get; init; }

    public bool EhRestricao => ChavePrimaria || RestricaoUnica;
    public bool EhClustered => Tipo == "CLUSTERED";
}

/// <summary>Monta o T-SQL que exclui e recria um índice a partir da definição dele.</summary>
public static class ScriptIndice
{
    /// <summary>
    /// Fill factor a gravar no script: um índice com 0 voltaria com o padrão do
    /// servidor, então, se esse padrão não for 0 nem 100, grava 100.
    /// </summary>
    public static int FillFactorEfetivo(int doIndice, int padraoDoServidor) =>
        doIndice == 0 && padraoDoServidor is not (0 or 100) ? 100 : doIndice;

    /// <summary>Vazia quando o índice pode ser excluído e recriado sem perder nada.</summary>
    public static List<string> MotivosParaRecusar(DefinicaoIndice def)
    {
        var motivos = new List<string>();
        void Se(bool condicao, string motivo)
        {
            if (condicao)
            {
                motivos.Add(motivo);
            }
        }

        Se(def.Tipo is not ("CLUSTERED" or "NONCLUSTERED"),
            $"é do tipo \"{def.Tipo}\" (só CLUSTERED e NONCLUSTERED comuns são recriados)");
        Se(def.Colunas.Count == 0, "não foi possível ler as colunas-chave");
        Se(def.Particionado, "é particionado");
        Se(def.Desabilitado, "está desabilitado (voltaria habilitado)");
        Se(def.EhClustered && def.OutroIndiceDesabilitado,
            "é clustered e a tabela tem outro índice desabilitado (que voltaria habilitado)");
        Se(def.Hipotetico, "é um índice hipotético");
        Se(def.CriadoPeloAjusteAutomatico, "foi criado pelo ajuste automático do Azure");
        Se(def.CompressaoXml, "usa XML_COMPRESSION");
        Se(def.SuprimeAvisoDeDuplicada, "usa SUPPRESS_MESSAGES");
        Se(def.AmostraFixaNaEstatistica, "tem a amostra da estatística fixada");
        Se(def.TemDescricao, "tem descrição (propriedade estendida), que seria apagada");
        Se(def.EhClustered && def.EmViewIndexada, "é o clustered de uma view indexada (excluí-lo apaga os outros índices da view)");
        Se(def.EhClustered && def.TabelaComFilestream, "é o clustered de uma tabela com FILESTREAM");
        Se(def.TabelaEmMemoria, "é de uma tabela em memória");
        Se(def.Compressao?.ToUpperInvariant() is not ("NONE" or "ROW" or "PAGE"),
            "não foi possível ler a compressão, ou ela não é NONE, ROW nem PAGE");
        Se(string.IsNullOrWhiteSpace(def.Filegroup), "não foi possível ler o filegroup");

        foreach (var chave in def.ChavesEstrangeiras)
        {
            motivos.Add($"é usado pela chave estrangeira \"{chave.Nome}\" da tabela {chave.Tabela}");
        }

        return motivos;
    }

    public static string MontarExclusao(DefinicaoIndice def) => def.EhRestricao
        ? $"ALTER TABLE {Tabela(def)} DROP CONSTRAINT {Nome(def.Nome)};"
        : $"DROP INDEX {Nome(def.Nome)} ON {Tabela(def)};";

    /// <summary>
    /// Conteúdo do arquivo salvo antes de excluir o índice. Nos comentários, quebra
    /// de linha em nome vira espaço: senão o resto do nome sairia do comentário e
    /// seria executado como comando.
    /// </summary>
    public static string MontarArquivo(DefinicaoIndice def, string? servidor, string? banco, DateTime geradoEm)
    {
        static string Linha(string texto) => "-- " + texto.ReplaceLineEndings(" ") + "\n";

        return Linha("Script de recriação gerado automaticamente pelo SQL Rocket") +
            Linha($"Servidor: {servidor}    Banco: {banco}") +
            Linha($"Tabela: {Tabela(def)}    Índice: {Nome(def.Nome)}") +
            Linha($"Gerado em: {geradoEm:dd/MM/yyyy HH:mm:ss}") +
            Linha("Guarde este arquivo ANTES de excluir o índice — é a forma de recriá-lo se precisar reverter.") +
            "\n" + MontarRecriacao(def) + "\n";
    }

    public static string MontarRecriacao(DefinicaoIndice def)
    {
        var colunas = string.Join(", ", def.Colunas.Select(c => $"{Nome(c.Nome)} {(c.Descendente ? "DESC" : "ASC")}"));
        var partes = new List<string>();

        if (def.EhRestricao)
        {
            partes.Add($"ALTER TABLE {Tabela(def)} ADD CONSTRAINT {Nome(def.Nome)} " +
                $"{(def.ChavePrimaria ? "PRIMARY KEY" : "UNIQUE")} {def.Tipo} ({colunas})");
        }
        else
        {
            partes.Add($"CREATE {(def.Unico ? "UNIQUE " : string.Empty)}{def.Tipo} INDEX {Nome(def.Nome)} ON {Tabela(def)} ({colunas})");
            if (def.Incluidas.Count > 0)
            {
                partes.Add($"INCLUDE ({string.Join(", ", def.Incluidas.Select(Nome))})");
            }
            if (!string.IsNullOrWhiteSpace(def.Filtro))
            {
                partes.Add($"WHERE {def.Filtro}");
            }
        }

        var opcoes = new List<string>();
        if (def.PadIndex) opcoes.Add("PAD_INDEX = ON");
        if (def.FillFactor != 0) opcoes.Add($"FILLFACTOR = {def.FillFactor}");
        if (def.IgnorarChaveDuplicada) opcoes.Add("IGNORE_DUP_KEY = ON");
        if (def.SemRecalculoEstatistica) opcoes.Add("STATISTICS_NORECOMPUTE = ON");
        if (!def.BloqueioDeLinha) opcoes.Add("ALLOW_ROW_LOCKS = OFF");
        if (!def.BloqueioDePagina) opcoes.Add("ALLOW_PAGE_LOCKS = OFF");
        if (def.OtimizarChaveSequencial) opcoes.Add("OPTIMIZE_FOR_SEQUENTIAL_KEY = ON");
        if (def.Compressao?.ToUpperInvariant() is "ROW" or "PAGE") opcoes.Add($"DATA_COMPRESSION = {def.Compressao.ToUpperInvariant()}");
        if (opcoes.Count > 0)
        {
            partes.Add($"WITH ({string.Join(", ", opcoes)})");
        }

        if (!string.IsNullOrWhiteSpace(def.Filegroup))
        {
            partes.Add($"ON {Nome(def.Filegroup)}");
        }

        return string.Join("\n", partes) + ";";
    }

    /// <summary>
    /// Lote de uma coluna, para rodar numa transação só: exclui os índices (o
    /// clustered por último), altera a coluna e recria os mesmos índices (o
    /// clustered primeiro).
    /// </summary>
    public static string MontarLoteCollation(IReadOnlyList<DefinicaoIndice> definicoes, string alterColumn)
    {
        var comandos = definicoes.OrderBy(d => d.EhClustered).Select(MontarExclusao)
            .Append(alterColumn)
            .Concat(definicoes.OrderByDescending(d => d.EhClustered).Select(MontarRecriacao));
        return string.Join("\n", comandos);
    }

    private static string Nome(string nome) => $"[{IdentificadorSql.EscaparColchetes(nome)}]";

    // Esquema e tabela sempre da definição, cada um no seu colchete: a tabela pode ter ponto no nome.
    private static string Tabela(DefinicaoIndice def) => $"{Nome(def.Esquema)}.{Nome(def.Tabela)}";
}
