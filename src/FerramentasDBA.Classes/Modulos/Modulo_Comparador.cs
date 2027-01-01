using System.Text.Json;
using FerramentasDBA.Classes.Infraestrutura;
using FerramentasDBA.Classes.Models;
using Microsoft.Data.SqlClient;

namespace FerramentasDBA.Classes.Modulos;

/// <summary>
/// Atende ao menu raiz "Comparador" (Índices, Banco de dados).
///
/// Pressupõe duas conexões (origem/destino): o banco de ORIGEM é sempre um
/// banco da instância já conectada na ferramenta (reaproveita o mesmo
/// <see cref="Conectar_SQL"/> — cada método abre sua própria conexão e troca
/// de banco via <see cref="SqlConnection.ChangeDatabase"/>); o de DESTINO
/// pode ser outro banco da MESMA instância (o mesmo <see cref="Conectar_SQL"/>,
/// banco diferente) ou de uma instância totalmente diferente (um
/// <see cref="Conectar_SQL"/> próprio, configurado à parte pela tela com
/// servidor/usuário/senha informados ali mesmo).
///
/// "Comparador &gt; Índices" (<see cref="CompararIndicesAsync"/>/
/// <see cref="AplicarIndicesAsync"/>) e "Comparador &gt; Banco de dados"
/// (<see cref="CompararBancosAsync"/>/<see cref="AplicarBancosAsync"/>)
/// estão implementados — T-SQL próprio em ambos, pedido do usuário sem
/// script fornecido (mesma autorização geral já dada em rodadas
/// anteriores).
/// </summary>
public class Modulo_Comparador
{
    /// <summary>
    /// Compara os índices existentes entre dois bancos (ex: Homologação x
    /// Produção) — casados por tabela + nome do índice. Cada linha do
    /// resultado vem com "Status" igual a "Igual", "Diferente", "Ausente na
    /// Origem" ou "Ausente no Destino" (ver <see cref="ComparacaoIndiceDto"/>).
    /// O que entra na comparação está em <see cref="ScriptIndice.Diferencas"/>.
    /// </summary>
    /// <remarks>
    /// Chave primária, restrição única, índice hipotético, índice de view e
    /// tipos que não são CLUSTERED/NONCLUSTERED ficam de fora
    /// (ver <see cref="IndiceComparavel"/>).
    /// </remarks>
    public async Task<List<ComparacaoIndiceDto>> CompararIndicesAsync(
        Conectar_SQL conexaoOrigem,
        string bancoOrigem,
        Conectar_SQL conexaoDestino,
        string bancoDestino,
        CancellationToken ct = default)
    {
        var indicesOrigem = MapaDeIndices((await LerIndicesAsync(conexaoOrigem, bancoOrigem, ct)).Where(IndiceComparavel), bancoOrigem);
        var indicesDestino = MapaDeIndices((await LerIndicesAsync(conexaoDestino, bancoDestino, ct)).Where(IndiceComparavel), bancoDestino);

        var chaves = indicesOrigem.Keys.Union(indicesDestino.Keys, StringComparer.OrdinalIgnoreCase)
            .OrderBy(chave => chave, StringComparer.OrdinalIgnoreCase);

        var resultado = new List<ComparacaoIndiceDto>();
        foreach (var chave in chaves)
        {
            var defOrigem = indicesOrigem.GetValueOrDefault(chave);
            var defDestino = indicesDestino.GetValueOrDefault(chave);

            var referencia = defOrigem ?? defDestino!;
            var status = (defOrigem, defDestino) switch
            {
                (null, not null) => "Ausente na Origem",
                (not null, null) => "Ausente no Destino",
                _ => ScriptIndice.Diferencas(defOrigem!, defDestino!).Count == 0 ? "Igual" : "Diferente"
            };

            resultado.Add(new ComparacaoIndiceDto
            {
                Tabela = $"{referencia.Esquema}.{referencia.Tabela}",
                NomeIndice = referencia.Nome,
                Status = status,
                DescricaoOrigem = defOrigem is null ? "(não existe)" : ScriptIndice.Resumo(defOrigem),
                DescricaoDestino = defDestino is null ? "(não existe)" : ScriptIndice.Resumo(defDestino),
                DefinicaoOrigem = defOrigem,
                DefinicaoDestino = defDestino
            });
        }

        return resultado;
    }

    /// <summary>
    /// Ambientes dos dois lados e se são o mesmo servidor, segundo o próprio SQL Server
    /// (o endereço digitado não serve: o mesmo servidor atende por vários).
    /// Falha de conexão sobe como erro.
    /// </summary>
    public async Task<AmbienteDoComparador> LerAmbienteAsync(
        Conectar_SQL principal, Conectar_SQL destino, CancellationToken ct = default)
    {
        var mesmo = ReferenceEquals(principal, destino)
            ? true
            : AmbienteDoComparador.Mesmo(
                await LerNomeDoServidorAsync(principal, ct).ConfigureAwait(false),
                await LerNomeDoServidorAsync(destino, ct).ConfigureAwait(false));

        return new AmbienteDoComparador(
            principal.ConfiguracaoAtual?.Classificacao ?? ClassificacaoConexao.NaoInformada,
            destino.ConfiguracaoAtual?.Classificacao ?? ClassificacaoConexao.NaoInformada,
            mesmo);
    }

    private static async Task<string?> LerNomeDoServidorAsync(Conectar_SQL conexao, CancellationToken ct)
    {
        await using var aberta = await conexao.AbrirConexaoAsync(ct).ConfigureAwait(false);
        await using var comando = aberta.CreateCommand();
        comando.CommandText = "SELECT CAST(SERVERPROPERTY('ServerName') AS nvarchar(128));";
        return await comando.ExecuteScalarAsync(ct).ConfigureAwait(false) as string;
    }

    public const string IndicesMudaram = "Os índices mudaram desde a comparação. Compare de novo. Nada foi alterado.";

    /// <summary>
    /// Lê os dois lados de novo e monta o que seria aplicado, sem alterar nada:
    /// o lote, os aplicáveis, os recusados com o motivo e os avisos.
    /// </summary>
    /// <exception cref="InvalidOperationException">Uma linha escolhida mudou desde a comparação.</exception>
    public async Task<AplicacaoComparadorDto> PrepararAplicacaoAsync(
        Conectar_SQL conexaoOrigem,
        string bancoOrigem,
        Conectar_SQL conexaoDestino,
        string bancoDestino,
        IReadOnlyList<ComparacaoIndiceDto> linhas,
        bool origemParaDestino,
        CancellationToken ct = default)
    {
        var indicesOrigem = await LerIndicesAsync(conexaoOrigem, bancoOrigem, ct);
        var indicesDestino = await LerIndicesAsync(conexaoDestino, bancoDestino, ct);

        await using var alvo = origemParaDestino
            ? await AbrirNoBancoAsync(conexaoDestino, bancoDestino, ct)
            : await AbrirNoBancoAsync(conexaoOrigem, bancoOrigem, ct);

        var fillFactorPadrao = await Modulo_Indices.LerFillFactorPadraoAsync(alvo, ct);
        // Pergunta pela coluna, e não pela versão: o Azure SQL tem a opção e informa versão 12.
        var aceitaChaveSequencial = (await Modulo_Indices.LerLinhasAsync(alvo,
            "SELECT 1 AS existe_ FROM sys.all_columns " +
            "WHERE object_id = OBJECT_ID(N'sys.indexes') AND name = N'optimize_for_sequential_key';", ct)).Count > 0;
        var espacos = (await Modulo_Indices.LerLinhasAsync(alvo, "SELECT name FROM sys.data_spaces;", ct))
            .Select(l => (string)l["name"]!).ToList();
        // Onde e como está cada tabela hoje (heap ou clustered): criar um clustered noutro lugar a move,
        // tira a partição, e sem DATA_COMPRESSION ele herda a compressão dela.
        var locais = (await Modulo_Indices.LerLinhasAsync(alvo,
                "SELECT OBJECT_SCHEMA_NAME(I.object_id) AS esquema_, OBJECT_NAME(I.object_id) AS tabela_, D.name AS espaco_, D.type AS tipo_espaco_, " +
                "(SELECT TOP (1) P.data_compression_desc FROM sys.partitions AS P WHERE P.object_id = I.object_id " +
                "AND P.index_id = I.index_id ORDER BY P.data_compression DESC) AS compressao_ " +
                "FROM sys.indexes AS I JOIN sys.data_spaces AS D ON D.data_space_id = I.data_space_id " +
                "JOIN sys.tables AS T ON T.object_id = I.object_id WHERE I.index_id IN (0, 1);", ct))
            .Select(l => ((string)l["esquema_"]!, (string)l["tabela_"]!, (string)l["espaco_"]!,
                ((string)l["tipo_espaco_"]!).Trim() == "PS", (string?)l["compressao_"])).ToList();

        return PlanejarIndices(
            linhas, indicesOrigem, indicesDestino, fillFactorPadrao, espacos, locais, origemParaDestino, aceitaChaveSequencial);
    }

    /// <summary>
    /// A parte sem conexão de <see cref="PrepararAplicacaoAsync"/>. As listas trazem
    /// TODOS os índices de cada banco, inclusive chaves e restrições.
    /// </summary>
    /// <param name="fillFactorPadraoAlvo">Padrão do servidor alterado, para o índice com fill factor 0.</param>
    /// <param name="locaisAlvo">Onde cada tabela do lado alterado está, se é particionada e a compressão atual dela.</param>
    /// <remarks>
    /// "Aplicar" nunca exclui um índice sem ter a definição para recriá-lo no
    /// lugar: o que só existe no lado alterado é apenas contado.
    /// </remarks>
    public static AplicacaoComparadorDto PlanejarIndices(
        IReadOnlyList<ComparacaoIndiceDto> linhas,
        IReadOnlyList<DefinicaoIndice> indicesOrigem,
        IReadOnlyList<DefinicaoIndice> indicesDestino,
        int fillFactorPadraoAlvo,
        IReadOnlyCollection<string> espacosAlvo,
        IReadOnlyList<(string Esquema, string Tabela, string Espaco, bool Particionada, string? Compressao)> locaisAlvo,
        bool origemParaDestino,
        bool alvoAceitaChaveSequencial = true)
    {
        var origem = MapaDeIndices(indicesOrigem, "de origem");
        var destino = MapaDeIndices(indicesDestino, "de destino");
        var indicesAlvo = origemParaDestino ? indicesDestino : indicesOrigem;

        static DefinicaoIndice? Comparavel(Dictionary<string, DefinicaoIndice> mapa, string chave) =>
            mapa.GetValueOrDefault(chave) is { } def && IndiceComparavel(def) ? def : null;
        static bool Mudou(DefinicaoIndice? antes, DefinicaoIndice? agora) =>
            JsonSerializer.Serialize(antes) != JsonSerializer.Serialize(agora);
        static bool Mesmo(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

        var aplicaveis = new List<(DefinicaoIndice Novo, DefinicaoIndice? Atual)>();
        var escreverSemCompressao = new HashSet<DefinicaoIndice>(ReferenceEqualityComparer.Instance);
        var recusados = new List<ItemRecusadoDto>();
        var avisos = new List<string>();
        var soNoAlvo = 0;
        var tiramCompressao = new List<string>();
        var mudamCompressao = new List<string>();

        foreach (var linha in linhas)
        {
            var referencia = linha.DefinicaoOrigem ?? linha.DefinicaoDestino!;
            var chave = ChaveDeIndice(referencia);
            var agoraOrigem = Comparavel(origem, chave);
            var agoraDestino = Comparavel(destino, chave);
            if (Mudou(linha.DefinicaoOrigem, agoraOrigem) || Mudou(linha.DefinicaoDestino, agoraDestino))
            {
                throw new InvalidOperationException(IndicesMudaram);
            }

            var (fonte, atual) = origemParaDestino ? (agoraOrigem, agoraDestino) : (agoraDestino, agoraOrigem);
            if (fonte is null)
            {
                soNoAlvo++;
                continue;
            }

            if (atual is not null && ScriptIndice.Diferencas(fonte, atual).Count == 0)
            {
                continue;
            }

            var item = $"{fonte.Esquema}.{fonte.Tabela} / {fonte.Nome}";
            var daTabela = indicesAlvo.Where(i => Mesmo(i.Esquema, fonte.Esquema) && Mesmo(i.Tabela, fonte.Tabela)).ToList();
            var motivos = ScriptIndice.MotivosParaAplicar(fonte, daTabela, espacosAlvo, alvoAceitaChaveSequencial);
            var local = locaisAlvo.FirstOrDefault(l => Mesmo(l.Esquema, fonte.Esquema) && Mesmo(l.Tabela, fonte.Tabela));
            if (fonte.EhClustered && local.Particionada)
            {
                motivos.Add("no lado alterado, a tabela é particionada, e criar o clustered tiraria a partição dela");
            }

            if (motivos.Count > 0)
            {
                recusados.Add(new ItemRecusadoDto(item, motivos));
                continue;
            }

            if (fonte.EhClustered && local.Espaco is not null && !Mesmo(local.Espaco, fonte.Filegroup!))
            {
                avisos.Add($"{item} é clustered e fica em \"{fonte.Filegroup}\": move a tabela inteira de \"{local.Espaco}\" para lá.");
            }

            var novo = fonte with { FillFactor = ScriptIndice.FillFactorEfetivo(fonte.FillFactor, fillFactorPadraoAlvo) };
            // A compressão do clustered é a da tabela inteira: vale para heap e para clustered recriado.
            if (fonte.EhClustered && local.Compressao is { } antes && !Mesmo(antes, fonte.Compressao!))
            {
                var semCompressao = Mesmo(fonte.Compressao!, "NONE");
                (semCompressao ? tiramCompressao : mudamCompressao)
                    .Add($"{item} ({antes} → {fonte.Compressao!.ToUpperInvariant()})");
                if (semCompressao)
                {
                    escreverSemCompressao.Add(novo);
                }
            }

            aplicaveis.Add((novo, atual));
        }

        // No começo da lista e um aviso por caso, para não sumir no meio dos outros.
        static string Nomes(List<string> itens) =>
            $"em {itens.Count} tabela(s): {string.Join(", ", itens.Take(5))}" +
            (itens.Count > 5 ? $" e mais {itens.Count - 5}." : ".");
        if (mudamCompressao.Count > 0)
        {
            avisos.Insert(0, $"Aplicar o clustered muda a compressão da tabela inteira, {Nomes(mudamCompressao)}");
        }
        if (tiramCompressao.Count > 0)
        {
            avisos.Insert(0, "Aplicar o clustered tira a compressão da tabela inteira, que passa a ocupar mais espaço, " +
                Nomes(tiramCompressao));
        }

        // Todas as exclusões antes (clustered por último) e depois as criações (clustered primeiro),
        // para os nonclustered não serem reconstruídos à toa.
        var comandos = aplicaveis.Where(a => a.Atual is not null).Select(a => a.Atual!).OrderBy(d => d.EhClustered)
            .Select(ScriptIndice.MontarExclusao)
            .Concat(aplicaveis.Select(a => a.Novo).OrderByDescending(d => d.EhClustered)
                .Select(d => ScriptIndice.MontarRecriacao(d, escreverSemCompressao.Contains(d))));

        if (ScriptIndice.AvisoDeAmostraDesconhecida(aplicaveis
                .Where(a => a.Novo.AmostraFixaDesconhecida || a.Atual?.AmostraFixaDesconhecida == true)
                .Select(a => $"{a.Novo.Esquema}.{a.Novo.Tabela} / {a.Novo.Nome}").ToList()) is { } amostra)
        {
            avisos.Insert(0, amostra);
        }

        return new AplicacaoComparadorDto
        {
            Lote = string.Join("\n", comandos),
            Aplicaveis = aplicaveis.Select(a => $"{a.Novo.Esquema}.{a.Novo.Tabela} / {a.Novo.Nome}").ToList(),
            Recusados = recusados,
            SoNoAlvo = soNoAlvo,
            Avisos = avisos
        };
    }

    /// <summary>
    /// Aplica o que foi confirmado. Os dois lados são lidos e preparados outra vez,
    /// e nada é executado se o lote não for idêntico ao confirmado. O lote roda numa
    /// transação só: se um índice falhar, tudo volta.
    /// </summary>
    /// <exception cref="InvalidOperationException">Os índices mudaram desde a comparação ou a confirmação.</exception>
    public async Task AplicarIndicesAsync(
        Conectar_SQL conexaoOrigem,
        string bancoOrigem,
        Conectar_SQL conexaoDestino,
        string bancoDestino,
        IReadOnlyList<ComparacaoIndiceDto> linhas,
        bool origemParaDestino,
        AplicacaoComparadorDto confirmado,
        CancellationToken ct = default)
    {
        var atual = await PrepararAplicacaoAsync(
            conexaoOrigem, bancoOrigem, conexaoDestino, bancoDestino, linhas, origemParaDestino, ct);

        await ConferirEExecutarAsync(
            origemParaDestino ? conexaoDestino : conexaoOrigem,
            origemParaDestino ? bancoDestino : bancoOrigem,
            confirmado, atual, IndicesMudaram, ct);
    }

    /// <summary>
    /// Os avisos entram: a compressão da tabela pode mudar durante a pergunta sem mudar o lote.
    /// </summary>
    public static bool IgualAoConfirmado(AplicacaoComparadorDto confirmado, AplicacaoComparadorDto atual) =>
        confirmado.Lote == atual.Lote && confirmado.Avisos.SequenceEqual(atual.Avisos);

    private static async Task ConferirEExecutarAsync(
        Conectar_SQL conexaoAlvo, string bancoAlvo, AplicacaoComparadorDto confirmado, AplicacaoComparadorDto atual,
        string mensagemSeMudou, CancellationToken ct)
    {
        if (!IgualAoConfirmado(confirmado, atual))
        {
            throw new InvalidOperationException(mensagemSeMudou);
        }

        if (atual.Lote.Length == 0)
        {
            return;
        }

        await using var conexao = await AbrirNoBancoAsync(conexaoAlvo, bancoAlvo, ct);
        await Conectar_SQL.ExecutarLoteEmTransacaoAsync(conexao, atual.Lote, ct);
    }

    private static async Task<SqlConnection> AbrirNoBancoAsync(Conectar_SQL conexaoInfo, string banco, CancellationToken ct)
    {
        var conexao = await conexaoInfo.AbrirConexaoAsync(ct);
        try
        {
            if (!string.IsNullOrWhiteSpace(banco))
            {
                conexao.ChangeDatabase(banco);
            }

            return conexao;
        }
        catch
        {
            await conexao.DisposeAsync();
            throw;
        }
    }

    /// <summary>Todos os índices das tabelas de usuário do banco, inclusive chaves e restrições.</summary>
    private static async Task<List<DefinicaoIndice>> LerIndicesAsync(Conectar_SQL conexaoInfo, string banco, CancellationToken ct)
    {
        await using var conexao = await AbrirNoBancoAsync(conexaoInfo, banco, ct);
        return await Modulo_Indices.LerDefinicoesAsync(conexao, null, null, ct);
    }

    /// <summary>Os índices que o Comparador mostra e recria (os criados com CREATE INDEX).</summary>
    public static bool IndiceComparavel(DefinicaoIndice def) =>
        !def.EhRestricao && !def.Hipotetico && def.Tipo is "CLUSTERED" or "NONCLUSTERED";

    private static string ChaveDeIndice(DefinicaoIndice def) => $"{def.Esquema}\u0001{def.Tabela}\u0001{def.Nome}";

    private static Dictionary<string, DefinicaoIndice> MapaDeIndices(IEnumerable<DefinicaoIndice> indices, string banco)
    {
        var mapa = new Dictionary<string, DefinicaoIndice>(StringComparer.OrdinalIgnoreCase);
        foreach (var indice in indices)
        {
            if (!mapa.TryAdd(ChaveDeIndice(indice), indice))
            {
                throw new InvalidOperationException(
                    $"O banco {banco} tem índices que o programa não distingue (os nomes só diferem em maiúsculas): " +
                    $"{indice.Esquema}.{indice.Tabela} / {indice.Nome}. Nada foi alterado.");
            }
        }

        return mapa;
    }

    /// <summary>
    /// Compara a estrutura de tabelas/colunas entre dois bancos — casadas
    /// por tabela + nome da coluna, uma linha por coluna (uma tabela
    /// inteira ausente de um lado aparece como TODAS as suas colunas em
    /// "Ausente na Origem"/"Ausente no Destino" — não existe uma linha
    /// separada "a nível de tabela").
    /// </summary>
    /// <remarks>
    /// O que entra no status está em <see cref="ScriptColuna.Iguais"/>. Collation,
    /// MASKED e SPARSE aparecem em "Observação" e nas definições, sem mudar o status.
    /// DEFAULT, chaves, CHECK, gatilhos e opções da tabela não são comparados.
    /// </remarks>
    public async Task<List<ComparacaoColunaDto>> CompararBancosAsync(
        Conectar_SQL conexaoOrigem,
        string bancoOrigem,
        Conectar_SQL conexaoDestino,
        string bancoDestino,
        CancellationToken ct = default)
    {
        var colunasOrigem = MapaDeColunas(await ObterDefinicoesColunasAsync(conexaoOrigem, bancoOrigem, ct));
        var colunasDestino = MapaDeColunas(await ObterDefinicoesColunasAsync(conexaoDestino, bancoDestino, ct));

        var chaves = colunasOrigem.Keys.Union(colunasDestino.Keys, StringComparer.OrdinalIgnoreCase)
            .OrderBy(chave => chave, StringComparer.OrdinalIgnoreCase);

        var resultado = new List<ComparacaoColunaDto>();
        foreach (var chave in chaves)
        {
            var defOrigem = colunasOrigem.GetValueOrDefault(chave);
            var defDestino = colunasDestino.GetValueOrDefault(chave);

            var referencia = defOrigem ?? defDestino!;
            var status = (defOrigem, defDestino) switch
            {
                (null, not null) => "Ausente na Origem",
                (not null, null) => "Ausente no Destino",
                _ => ScriptColuna.Iguais(defOrigem!, defDestino!) ? "Igual" : "Diferente"
            };

            resultado.Add(new ComparacaoColunaDto
            {
                Tabela = referencia.TabelaCompleta,
                NomeColuna = referencia.NomeColuna,
                Status = status,
                DescricaoOrigem = defOrigem?.Resumo ?? "(não existe)",
                DescricaoDestino = defDestino?.Resumo ?? "(não existe)",
                Observacao = ScriptColuna.Observacao(defOrigem, defDestino),
                DefinicaoOrigem = defOrigem,
                DefinicaoDestino = defDestino
            });
        }

        return resultado;
    }

    /// <summary>
    /// Lê os dois lados de novo e monta o que seria aplicado, sem alterar nada
    /// (ver <see cref="ScriptColuna.Planejar"/>).
    /// </summary>
    /// <exception cref="InvalidOperationException">Uma linha escolhida mudou desde a comparação.</exception>
    public async Task<AplicacaoComparadorDto> PrepararAplicacaoBancosAsync(
        Conectar_SQL conexaoOrigem,
        string bancoOrigem,
        Conectar_SQL conexaoDestino,
        string bancoDestino,
        IReadOnlyList<ComparacaoColunaDto> linhas,
        bool origemParaDestino,
        CancellationToken ct = default)
    {
        var origem = await ObterDefinicoesColunasAsync(conexaoOrigem, bancoOrigem, ct);
        var destino = await ObterDefinicoesColunasAsync(conexaoDestino, bancoDestino, ct);

        return origemParaDestino
            ? ScriptColuna.Planejar(linhas, origem, destino, origemParaDestino)
            : ScriptColuna.Planejar(linhas, destino, origem, origemParaDestino);
    }

    /// <summary>
    /// Aplica o que foi confirmado, com a mesma regra de
    /// <see cref="AplicarIndicesAsync"/>: prepara outra vez, só executa se o lote for
    /// idêntico e roda tudo numa transação só.
    /// </summary>
    /// <remarks>
    /// O SQL Server ainda pode recusar um comando (coluna presa a índice ou chave, dado
    /// que não cabe no novo tipo, ADD NOT NULL numa tabela com linhas — erro 4901);
    /// nesse caso nada fica aplicado.
    /// </remarks>
    /// <exception cref="InvalidOperationException">As colunas mudaram desde a comparação ou a confirmação.</exception>
    public async Task AplicarBancosAsync(
        Conectar_SQL conexaoOrigem,
        string bancoOrigem,
        Conectar_SQL conexaoDestino,
        string bancoDestino,
        IReadOnlyList<ComparacaoColunaDto> linhas,
        bool origemParaDestino,
        AplicacaoComparadorDto confirmado,
        CancellationToken ct = default)
    {
        var atual = await PrepararAplicacaoBancosAsync(
            conexaoOrigem, bancoOrigem, conexaoDestino, bancoDestino, linhas, origemParaDestino, ct);

        await ConferirEExecutarAsync(
            origemParaDestino ? conexaoDestino : conexaoOrigem,
            origemParaDestino ? bancoDestino : bancoOrigem,
            confirmado, atual, ScriptColuna.ColunasMudaram, ct);
    }

    /// <summary>Por chave; nas repetidas (já marcadas como recusadas) fica a primeira.</summary>
    private static Dictionary<string, ColunaTabelaDto> MapaDeColunas(List<ColunaTabelaDto> colunas) =>
        colunas.GroupBy(ScriptColuna.Chave, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

    /// <summary>Todas as colunas de todas as tabelas de usuário do banco.</summary>
    private static async Task<List<ColunaTabelaDto>> ObterDefinicoesColunasAsync(
        Conectar_SQL conexaoInfo, string banco, CancellationToken ct)
    {
        await using var conexao = await AbrirNoBancoAsync(conexaoInfo, banco, ct);

        var comMascara = await Modulo_Admin.LerColunasComMascaraAsync(conexao, ct);

        // "c.*" e coluna procurada pelo nome: sys.columns ganha colunas a cada versão, e
        // citar uma que não existe dá erro no servidor antigo.
        var linhas = await Modulo_Indices.LerLinhasAsync(conexao,
            "SELECT S.name AS esquema_, T.name AS tabela_, TY.name AS tipo_, TY.is_user_defined AS tipo_do_usuario_, " +
            "IC.is_not_for_replication AS nao_replica_, C.* " +
            "FROM sys.columns AS C " +
            "JOIN sys.tables AS T ON T.object_id = C.object_id " +
            "JOIN sys.schemas AS S ON S.schema_id = T.schema_id " +
            "JOIN sys.types AS TY ON TY.user_type_id = C.user_type_id " +
            "LEFT JOIN sys.identity_columns AS IC ON IC.object_id = C.object_id AND IC.column_id = C.column_id " +
            "WHERE T.is_ms_shipped = 0 " +
            "ORDER BY S.name, T.name, C.column_id;", ct);

        return ScriptColuna.MarcarRepetidas(linhas
            .Select(l => LerColuna(l, comMascara.Contains((Convert.ToInt32(l["object_id"]), Convert.ToInt32(l["column_id"])))))
            .ToList());
    }

    /// <summary>Uma linha da consulta de <see cref="ObterDefinicoesColunasAsync"/>.</summary>
    public static ColunaTabelaDto LerColuna(IReadOnlyDictionary<string, object?> linha, bool mascara)
    {
        var tipo = (string)linha["tipo_"]!;
        bool Tipo(params string[] nomes) => nomes.Contains(tipo, StringComparer.OrdinalIgnoreCase);

        int? tamanho = null;
        if (Tipo("char", "varchar", "nchar", "nvarchar", "binary", "varbinary"))
        {
            // nchar/nvarchar guardam o tamanho em bytes (2 por caractere); -1 é (MAX).
            var bytes = Convert.ToInt32(linha["max_length"]);
            tamanho = bytes != -1 && Tipo("nchar", "nvarchar") ? bytes / 2 : bytes;
        }

        var exato = Tipo("decimal", "numeric");
        // Colunas de sys.columns só do SQL Server 2025 e do Azure SQL, lidas do "C.*".
        var vetor = Tipo("vector");

        return new ColunaTabelaDto
        {
            Esquema = (string)linha["esquema_"]!,
            Tabela = (string)linha["tabela_"]!,
            NomeColuna = (string)linha["name"]!,
            Posicao = Convert.ToInt32(linha["column_id"]),
            TipoDado = tipo,
            MaxLength = tamanho,
            Precisao = exato ? Convert.ToByte(linha["precision"]) : null,
            Escala = exato || Tipo("time", "datetime2", "datetimeoffset") ? Convert.ToByte(linha["scale"]) : null,
            Dimensoes = vetor && linha.GetValueOrDefault("vector_dimensions") is { } dimensoes ? Convert.ToInt32(dimensoes) : null,
            VetorFloat16 = vetor && linha.GetValueOrDefault("vector_base_type") is { } tipoBase && Convert.ToInt32(tipoBase) == 1,
            Nulavel = Convert.ToBoolean(linha["is_nullable"]),
            IsIdentity = Convert.ToBoolean(linha["is_identity"]),
            Collation = linha.GetValueOrDefault("collation_name") as string,
            Mascara = mascara,
            Sparse = linha.GetValueOrDefault("is_sparse") is { } sparse && Convert.ToBoolean(sparse),
            SemCollate = Tipo("sysname"),
            Recursos = ScriptColuna.OutrosRecursos(linha)
        };
    }
}
