using FerramentasDBA.Classes.Models;

namespace FerramentasDBA.Classes.Infraestrutura;

/// <summary>Chave estrangeira apoiada no índice (a tabela é a que tem a chave estrangeira).</summary>
public sealed record ChaveEstrangeiraDependente(string Nome, string Tabela);

/// <summary>
/// Tudo o que o programa precisa saber de um índice para excluí-lo e recriá-lo
/// igual, ou para recusar. Preenchida em Modulo_Indices.LerDefinicoesAsync.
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

    /// <summary>Sem a linha em sys.stats não se sabe o STATISTICS_NORECOMPUTE: o índice é recusado.</summary>
    public bool EstatisticaIlegivel { get; init; }

    // Situações que o script não sabe repetir.
    public bool Particionado { get; init; }
    public bool Desabilitado { get; init; }
    public bool OutroIndiceDesabilitado { get; init; }
    public bool Hipotetico { get; init; }
    public bool CriadoPeloAjusteAutomatico { get; init; }
    public bool CompressaoXml { get; init; }
    public bool SuprimeAvisoDeDuplicada { get; init; }
    public bool AmostraFixaNaEstatistica { get; init; }

    /// <summary>O servidor tem amostra fixa, mas o login não conseguiu ler a deste índice: avisa, não recusa.</summary>
    public bool AmostraFixaDesconhecida { get; init; }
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

    /// <summary>
    /// Amostra fixa (PERSIST_SAMPLE_PERCENT) da estatística de um índice. Do 2019 em diante,
    /// sys.stats diz. No 2016 SP1 CU4 e no 2017 CU1, só sys.dm_db_stats_properties, que não
    /// devolve nada sem SELECT nas colunas. Build sem a coluna não tem o recurso.
    /// </summary>
    /// <param name="estatistica">A linha de sys.stats; nulo quando não há.</param>
    /// <param name="propriedades">
    /// A linha de sys.stats com OUTER APPLY em sys.dm_db_stats_properties, mais data_ (STATS_DATE);
    /// nulo quando a consulta não foi feita.
    /// </param>
    public static (bool Fixa, bool Desconhecida) LerAmostraFixa(
        IReadOnlyDictionary<string, object?>? estatistica, IReadOnlyDictionary<string, object?>? propriedades)
    {
        if (estatistica is not null && estatistica.TryGetValue("has_persisted_sample", out var tem))
        {
            return (tem is not null && Convert.ToBoolean(tem), false);
        }

        if (propriedades is null || !propriedades.TryGetValue("persisted_sample_percent", out var percentual))
        {
            return (false, false);
        }

        // Sem data, a estatística nunca foi montada (tabela vazia) e não tem amostra guardada.
        return percentual is null
            ? (false, propriedades.GetValueOrDefault("data_") is not null)
            : (Convert.ToDouble(percentual) > 0, false);
    }

    /// <summary>Texto para a pergunta de confirmação; nulo quando não há índice nessa situação.</summary>
    public static string? AvisoDeAmostraDesconhecida(IReadOnlyList<string> indices) => indices.Count == 0
        ? null
        : "Não foi possível saber se a estatística destes índices tem a amostra fixada (o login não consegue lê-la): " +
          string.Join(", ", indices.Take(5)) + (indices.Count > 5 ? $" e mais {indices.Count - 5}" : string.Empty) +
          ". Se forem excluídos e recriados, a amostra fixa se perde.";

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
        Se(def.EstatisticaIlegivel, "não foi possível ler a estatística do índice");

        foreach (var chave in def.ChavesEstrangeiras)
        {
            motivos.Add($"é usado pela chave estrangeira \"{chave.Nome}\" da tabela {chave.Tabela}");
        }

        return motivos;
    }

    /// <summary>
    /// Nomes do que difere entre duas definições do mesmo índice; vazia quando são
    /// iguais. Fill factor 0 e 100 são o mesmo. O filtro diferencia maiúsculas,
    /// porque 'ABC' e 'abc' podem ser filtros diferentes.
    /// </summary>
    public static List<string> Diferencas(DefinicaoIndice a, DefinicaoIndice b)
    {
        var diferencas = new List<string>();
        void Se(bool diferente, string nome)
        {
            if (diferente)
            {
                diferencas.Add(nome);
            }
        }

        static bool Outro(string? x, string? y) => !string.Equals(x, y, StringComparison.OrdinalIgnoreCase);
        static int Fill(int valor) => valor == 100 ? 0 : valor;

        Se(a.Unico != b.Unico, "único");
        Se(Outro(a.Tipo, b.Tipo), "tipo");
        Se(a.Colunas.Count != b.Colunas.Count
            || a.Colunas.Zip(b.Colunas).Any(p => Outro(p.First.Nome, p.Second.Nome) || p.First.Descendente != p.Second.Descendente),
            "colunas-chave");
        Se(!new HashSet<string>(a.Incluidas, StringComparer.OrdinalIgnoreCase).SetEquals(b.Incluidas), "INCLUDE");
        Se(!string.Equals(a.Filtro ?? string.Empty, b.Filtro ?? string.Empty, StringComparison.Ordinal), "filtro");
        Se(Fill(a.FillFactor) != Fill(b.FillFactor), "fill factor");
        Se(a.PadIndex != b.PadIndex, "PAD_INDEX");
        Se(a.IgnorarChaveDuplicada != b.IgnorarChaveDuplicada, "IGNORE_DUP_KEY");
        Se(a.BloqueioDeLinha != b.BloqueioDeLinha, "ALLOW_ROW_LOCKS");
        Se(a.BloqueioDePagina != b.BloqueioDePagina, "ALLOW_PAGE_LOCKS");
        Se(a.SemRecalculoEstatistica != b.SemRecalculoEstatistica, "STATISTICS_NORECOMPUTE");
        Se(a.OtimizarChaveSequencial != b.OtimizarChaveSequencial, "OPTIMIZE_FOR_SEQUENTIAL_KEY");
        Se(Outro(a.Compressao, b.Compressao), "compressão");
        Se(Outro(a.Filegroup, b.Filegroup), "filegroup");
        Se(a.Desabilitado != b.Desabilitado, "desabilitado");
        Se(a.Particionado != b.Particionado, "particionado");

        return diferencas;
    }

    /// <summary>Texto da grade de comparação: as mesmas opções de <see cref="MontarRecriacao"/> e o estado do índice.</summary>
    public static string Resumo(DefinicaoIndice def)
    {
        var partes = new List<string> { $"{(def.Unico ? "UNIQUE " : string.Empty)}{def.Tipo} ({ColunasChave(def)})" };
        partes.AddRange(Complementos(def));
        if (def.Particionado)
        {
            partes.Add($"particionado em {def.Filegroup} (faixas não comparadas)");
        }
        else if (!string.IsNullOrWhiteSpace(def.Filegroup))
        {
            partes.Add($"ON {Nome(def.Filegroup)}");
        }

        if (def.Desabilitado)
        {
            partes.Add("desabilitado");
        }

        return string.Join(" ", partes);
    }

    /// <summary>
    /// Recusas do Comparador antes de levar <paramref name="fonte"/> (lado copiado)
    /// para o lado alterado. O índice copiado precisa poder ser refeito, e o que
    /// será apagado no alvo não pode ter nada que se perderia. Vazia quando pode.
    /// </summary>
    /// <param name="indicesDaTabelaNoAlvo">Todos os índices da tabela no lado alterado, inclusive chaves e restrições.</param>
    /// <param name="espacosDoAlvo">Nomes dos filegroups e esquemas de partição do lado alterado.</param>
    /// <param name="alvoAceitaChaveSequencial">O servidor alterado tem OPTIMIZE_FOR_SEQUENTIAL_KEY (SQL Server 2019+ e Azure SQL).</param>
    public static List<string> MotivosParaAplicar(
        DefinicaoIndice fonte, IReadOnlyList<DefinicaoIndice> indicesDaTabelaNoAlvo, IEnumerable<string> espacosDoAlvo,
        bool alvoAceitaChaveSequencial = true)
    {
        static bool MesmoNome(DefinicaoIndice a, DefinicaoIndice b) => string.Equals(a.Nome, b.Nome, StringComparison.OrdinalIgnoreCase);

        // No lado copiado nada é apagado: chave estrangeira e índice desabilitado de lá não contam.
        var motivos = MotivosParaRecusar(fonte with
            {
                ChavesEstrangeiras = Array.Empty<ChaveEstrangeiraDependente>(),
                OutroIndiceDesabilitado = false,
                TemDescricao = false
            })
            .Select(m => "no lado copiado, " + m)
            .ToList();
        if (fonte.TemDescricao)
        {
            motivos.Add("no lado copiado, tem descrição (propriedade estendida), que não seria copiada");
        }

        if (fonte.OtimizarChaveSequencial && !alvoAceitaChaveSequencial)
        {
            motivos.Add("no lado alterado, o servidor não aceita OPTIMIZE_FOR_SEQUENTIAL_KEY, usada no lado copiado (existe a partir do SQL Server 2019 e no Azure SQL)");
        }

        var atual = indicesDaTabelaNoAlvo.FirstOrDefault(i => MesmoNome(i, fonte));
        if (atual is { EhRestricao: true })
        {
            motivos.Add("no lado alterado, já existe uma chave ou restrição com o mesmo nome");
        }
        else if (atual is not null)
        {
            motivos.AddRange(MotivosParaRecusar(atual).Select(m => "no lado alterado, " + m));
        }

        var outros = indicesDaTabelaNoAlvo.Where(i => !MesmoNome(i, fonte)).ToList();
        if (fonte.EhClustered)
        {
            // Inclui o columnstore clustered ("CLUSTERED COLUMNSTORE").
            if (outros.FirstOrDefault(i => i.Tipo.StartsWith("CLUSTERED", StringComparison.OrdinalIgnoreCase)) is { } clustered)
            {
                motivos.Add($"no lado alterado, a tabela já tem o índice clustered \"{clustered.Nome}\"");
            }

            if (atual is not { EhClustered: true } && outros.Any(i => i.Desabilitado))
            {
                motivos.Add("no lado alterado, criar o clustered religaria um índice desabilitado da tabela");
            }
        }

        if (!string.IsNullOrWhiteSpace(fonte.Filegroup)
            && !espacosDoAlvo.Contains(fonte.Filegroup, StringComparer.OrdinalIgnoreCase))
        {
            motivos.Add($"no lado alterado, não existe o filegroup ou esquema de partição \"{fonte.Filegroup}\"");
        }

        return motivos;
    }

    /// <summary>
    /// Único lugar com REBUILD. PAD_INDEX, ALLOW_ROW_LOCKS e ALLOW_PAGE_LOCKS não
    /// são citados, e o índice mantém os que tem. ONLINE e SORT_IN_TEMPDB não são
    /// gravados no índice. Columnstore não recebe opção nenhuma.
    /// </summary>
    /// <param name="tipo">sys.indexes.type: 3 XML, 4 espacial, 5 e 6 columnstore.</param>
    /// <param name="semRecalculo">
    /// O STATISTICS_NORECOMPUTE lido do índice, repetido aqui. Nulo: não há linha em sys.stats.
    /// </param>
    /// <returns>Nulo quando o Rebuild deve ser recusado: índice comum sem o valor lido.</returns>
    public static string? MontarRebuild(string tabela, string indice, int tipo, bool? semRecalculo)
    {
        var comando = $"ALTER INDEX {Nome(indice)} ON {IdentificadorSql.Qualificar(tabela)} REBUILD PARTITION = ALL";
        var opcoes = "ONLINE = OFF, SORT_IN_TEMPDB = OFF";
        if (tipo is 5 or 6)
        {
            return comando + ";";
        }

        if (semRecalculo is { } valor)
        {
            opcoes = $"STATISTICS_NORECOMPUTE = {(valor ? "ON" : "OFF")}, {opcoes}";
        }
        else if (tipo is not (3 or 4))
        {
            return null;
        }

        return $"{comando} WITH ({opcoes});";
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

    /// <param name="escreverSemCompressao">
    /// Escreve DATA_COMPRESSION = NONE: num clustered criado sobre tabela comprimida, omitir herda a compressão dela.
    /// </param>
    public static string MontarRecriacao(DefinicaoIndice def, bool escreverSemCompressao = false)
    {
        var colunas = ColunasChave(def);
        var partes = new List<string>();

        if (def.EhRestricao)
        {
            partes.Add($"ALTER TABLE {Tabela(def)} ADD CONSTRAINT {Nome(def.Nome)} " +
                $"{(def.ChavePrimaria ? "PRIMARY KEY" : "UNIQUE")} {def.Tipo} ({colunas})");
        }
        else
        {
            partes.Add($"CREATE {(def.Unico ? "UNIQUE " : string.Empty)}{def.Tipo} INDEX {Nome(def.Nome)} ON {Tabela(def)} ({colunas})");
        }

        partes.AddRange(Complementos(def, escreverSemCompressao));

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
            .Concat(definicoes.OrderByDescending(d => d.EhClustered).Select(d => MontarRecriacao(d)));
        return string.Join("\n", comandos);
    }

    private static string ColunasChave(DefinicaoIndice def) =>
        string.Join(", ", def.Colunas.Select(c => $"{Nome(c.Nome)} {(c.Descendente ? "DESC" : "ASC")}"));

    // INCLUDE e WHERE (que restrição não tem) e o WITH.
    private static IEnumerable<string> Complementos(DefinicaoIndice def, bool escreverSemCompressao = false)
    {
        if (!def.EhRestricao)
        {
            if (def.Incluidas.Count > 0)
            {
                yield return $"INCLUDE ({string.Join(", ", def.Incluidas.Select(Nome))})";
            }
            if (!string.IsNullOrWhiteSpace(def.Filtro))
            {
                yield return $"WHERE {def.Filtro}";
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
        else if (escreverSemCompressao) opcoes.Add("DATA_COMPRESSION = NONE");
        if (opcoes.Count > 0)
        {
            yield return $"WITH ({string.Join(", ", opcoes)})";
        }
    }

    private static string Nome(string nome) => $"[{IdentificadorSql.EscaparColchetes(nome)}]";

    // Esquema e tabela sempre da definição, cada um no seu colchete: a tabela pode ter ponto no nome.
    private static string Tabela(DefinicaoIndice def) => $"{Nome(def.Esquema)}.{Nome(def.Tabela)}";
}
