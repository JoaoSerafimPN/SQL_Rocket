using System.Text;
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
        var espacos = (await Modulo_Indices.LerLinhasAsync(alvo, "SELECT name FROM sys.data_spaces;", ct))
            .Select(l => (string)l["name"]!).ToList();
        // Onde está cada tabela hoje (heap ou clustered): criar um clustered noutro lugar a move.
        var locais = (await Modulo_Indices.LerLinhasAsync(alvo,
                "SELECT OBJECT_SCHEMA_NAME(I.object_id) AS esquema_, OBJECT_NAME(I.object_id) AS tabela_, D.name AS espaco_ " +
                "FROM sys.indexes AS I JOIN sys.data_spaces AS D ON D.data_space_id = I.data_space_id " +
                "JOIN sys.tables AS T ON T.object_id = I.object_id WHERE I.index_id IN (0, 1);", ct))
            .Select(l => ((string)l["esquema_"]!, (string)l["tabela_"]!, (string)l["espaco_"]!)).ToList();

        return PlanejarIndices(linhas, indicesOrigem, indicesDestino, fillFactorPadrao, espacos, locais, origemParaDestino);
    }

    /// <summary>
    /// A parte sem conexão de <see cref="PrepararAplicacaoAsync"/>. As listas trazem
    /// TODOS os índices de cada banco, inclusive chaves e restrições.
    /// </summary>
    /// <param name="fillFactorPadraoAlvo">Padrão do servidor alterado, para o índice com fill factor 0.</param>
    /// <param name="locaisAlvo">Filegroup ou esquema de partição em que cada tabela do lado alterado está.</param>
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
        IReadOnlyList<(string Esquema, string Tabela, string Espaco)> locaisAlvo,
        bool origemParaDestino)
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
        var recusados = new List<ItemRecusadoDto>();
        var avisos = new List<string>();
        var soNoAlvo = 0;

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
            var motivos = ScriptIndice.MotivosParaAplicar(fonte, daTabela, espacosAlvo);
            if (motivos.Count > 0)
            {
                recusados.Add(new ItemRecusadoDto(item, motivos));
                continue;
            }

            var local = locaisAlvo.FirstOrDefault(l => Mesmo(l.Esquema, fonte.Esquema) && Mesmo(l.Tabela, fonte.Tabela)).Espaco;
            if (fonte.EhClustered && local is not null && !Mesmo(local, fonte.Filegroup!))
            {
                avisos.Add($"{item} é clustered e fica em \"{fonte.Filegroup}\": move a tabela inteira de \"{local}\" para lá.");
            }

            aplicaveis.Add((fonte with { FillFactor = ScriptIndice.FillFactorEfetivo(fonte.FillFactor, fillFactorPadraoAlvo) }, atual));
        }

        // Todas as exclusões antes (clustered por último) e depois as criações (clustered primeiro),
        // para os nonclustered não serem reconstruídos à toa.
        var comandos = aplicaveis.Where(a => a.Atual is not null).Select(a => a.Atual!).OrderBy(d => d.EhClustered)
            .Select(ScriptIndice.MontarExclusao)
            .Concat(aplicaveis.Select(a => a.Novo).OrderByDescending(d => d.EhClustered).Select(ScriptIndice.MontarRecriacao));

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

    private static async Task ConferirEExecutarAsync(
        Conectar_SQL conexaoAlvo, string bancoAlvo, AplicacaoComparadorDto confirmado, AplicacaoComparadorDto atual,
        string mensagemSeMudou, CancellationToken ct)
    {
        if (confirmado.Lote != atual.Lote)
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
    /// "Igual"/"diferente" considera tipo de dado, tamanho/precisão/escala,
    /// nulidade e IDENTITY — não considera DEFAULT, collation da coluna,
    /// nem PRIMARY KEY/FOREIGN KEY/CHECK/triggers (ficam de fora do escopo
    /// desta primeira versão, assim como fill factor/filtro ficaram de
    /// fora de "Comparador &gt; Índices"). Uma tabela criada do zero por
    /// <see cref="AplicarBancosAsync"/> sai sem nenhuma dessas
    /// constraints/chaves.
    /// </remarks>
    public async Task<List<ComparacaoColunaDto>> CompararBancosAsync(
        Conectar_SQL conexaoOrigem,
        string bancoOrigem,
        Conectar_SQL conexaoDestino,
        string bancoDestino,
        CancellationToken ct = default)
    {
        var colunasOrigem = await ObterDefinicoesColunasAsync(conexaoOrigem, bancoOrigem, ct);
        var colunasDestino = await ObterDefinicoesColunasAsync(conexaoDestino, bancoDestino, ct);

        var chaves = colunasOrigem.Keys.Union(colunasDestino.Keys, StringComparer.OrdinalIgnoreCase)
            .OrderBy(chave => chave, StringComparer.OrdinalIgnoreCase);

        var resultado = new List<ComparacaoColunaDto>();
        foreach (var chave in chaves)
        {
            colunasOrigem.TryGetValue(chave, out var defOrigem);
            colunasDestino.TryGetValue(chave, out var defDestino);

            var referencia = defOrigem ?? defDestino!;
            var status = (defOrigem, defDestino) switch
            {
                (null, not null) => "Ausente na Origem",
                (not null, null) => "Ausente no Destino",
                _ => ColunasIguais(defOrigem!, defDestino!) ? "Igual" : "Diferente"
            };

            resultado.Add(new ComparacaoColunaDto
            {
                Tabela = referencia.TabelaCompleta,
                NomeColuna = referencia.NomeColuna,
                Status = status,
                DescricaoOrigem = defOrigem?.Resumo ?? "(não existe)",
                DescricaoDestino = defDestino?.Resumo ?? "(não existe)",
                DefinicaoOrigem = defOrigem,
                DefinicaoDestino = defDestino
            });
        }

        return resultado;
    }

    /// <summary>
    /// Aplica a definição de coluna de um lado no outro, para as linhas
    /// informadas — mesma semântica de direção de
    /// <see cref="AplicarIndicesAsync"/> (<paramref name="origemParaDestino"/>
    /// = true copia da ORIGEM para o DESTINO; false o contrário) e mesma
    /// regra de segurança: uma linha sem definição no lado "fonte" da
    /// direção escolhida é ignorada silenciosamente.
    /// </summary>
    /// <remarks>
    /// Particularidade em relação a índices: uma coluna não existe sozinha
    /// — precisa de uma tabela. Quando NENHUMA coluna de uma tabela existe
    /// no lado que recebe a aplicação (a tabela inteira está ausente lá),
    /// em vez de tentar ALTER TABLE numa tabela inexistente, monta um
    /// CREATE TABLE com TODAS as colunas conhecidas da tabela de origem —
    /// mesmo que só uma das colunas tenha sido selecionada/esteja na lista
    /// de <paramref name="linhas"/> — para nunca criar uma tabela faltando
    /// colunas (pedido explícito do usuário). Quando a tabela já existe no
    /// lado de destino, cada coluna vira um ADD COLUMN (se estava ausente)
    /// ou ALTER COLUMN (se só a definição divergia).
    ///
    /// Limitações conhecidas desta primeira versão (herdadas de não
    /// rastrear DEFAULT/constraints — ver <see cref="CompararBancosAsync"/>):
    /// um ADD COLUMN NOT NULL falha se a tabela de destino já tiver linhas
    /// (o SQL Server exige um DEFAULT nesse caso — erro 4901, traduzido de
    /// forma amigável em Menu_Raiz.ObterMensagemAmigavel). Exceção
    /// combinada com o usuário: para colunas de data/hora (ver
    /// <see cref="TiposDataHora"/>) o próprio <see cref="MontarAddColumn"/>
    /// já contorna isso sozinho, adicionando "DEFAULT GETDATE() WITH
    /// VALUES" — as linhas já existentes recebem a data/hora do momento em
    /// que o ADD COLUMN rodou como valor de preenchimento (o DBA pode
    /// ajustar depois, se precisar de um valor histórico real). Para os
    /// demais tipos a limitação continua valendo: sem DEFAULT rastreado, um
    /// ADD COLUMN NOT NULL numa tabela com linhas falha e cai no erro 4901
    /// explicado acima. Além disso, um ALTER COLUMN falha se a coluna
    /// estiver em uso por um índice/constraint/coluna computada, ou se os
    /// dados existentes não couberem no novo tipo/tamanho; e não é possível
    /// ALTER COLUMN para adicionar/remover IDENTITY. Igual a
    /// <see cref="AplicarIndicesAsync"/>, todo o lote roda dentro de uma
    /// transação explícita (<see cref="Conectar_SQL.ExecutarLoteEmTransacaoAsync"/>) — se uma
    /// dessas falhas acontecer no meio do lote, tudo que já tinha sido
    /// aplicado antes dela nessa mesma chamada é desfeito também.
    /// </remarks>
    public async Task AplicarBancosAsync(
        Conectar_SQL conexaoOrigem,
        string bancoOrigem,
        Conectar_SQL conexaoDestino,
        string bancoDestino,
        IEnumerable<ComparacaoColunaDto> linhas,
        bool origemParaDestino,
        CancellationToken ct = default)
    {
        var linhasComFonte = linhas
            .Where(l => (origemParaDestino ? l.DefinicaoOrigem : l.DefinicaoDestino) is not null)
            .ToList();

        if (linhasComFonte.Count == 0)
        {
            return;
        }

        var conexaoFonte = origemParaDestino ? conexaoOrigem : conexaoDestino;
        var bancoFonte = origemParaDestino ? bancoOrigem : bancoDestino;
        var conexaoAlvo = origemParaDestino ? conexaoDestino : conexaoOrigem;
        var bancoAlvo = origemParaDestino ? bancoDestino : bancoOrigem;

        // Colunas completas de TODAS as tabelas da fonte — só usado quando
        // uma tabela precisa ser criada do zero no destino (ver <remarks>
        // acima), pra não criar uma tabela incompleta.
        var colunasFonteCompletas = await ObterDefinicoesColunasAsync(conexaoFonte, bancoFonte, ct);

        // Catálogo completo de colunas do ALVO — usado só para checar se a
        // tabela já existe lá. Importante: essa checagem NÃO pode ser feita
        // olhando só pra "linhas" (já filtradas para excluir as "Igual"),
        // porque se TODAS as colunas diferentes/selecionadas de uma tabela
        // forem "Ausente no Destino" (ex.: só colunas novas foram
        // adicionadas na origem), toda linha do grupo teria
        // DefinicaoDestino nulo mesmo com a tabela já existindo no alvo
        // (com outras colunas iguais, que ficaram de fora de "linhas") —
        // isso faria o código tentar um CREATE TABLE numa tabela que já
        // existe (erro "There is already an object named ...").
        var colunasAlvoCompletas = await ObterDefinicoesColunasAsync(conexaoAlvo, bancoAlvo, ct);

        var lote = new StringBuilder();
        foreach (var grupo in linhasComFonte.GroupBy(l => l.Tabela, StringComparer.OrdinalIgnoreCase))
        {
            var tabelaExisteNoAlvo = colunasAlvoCompletas.Values
                .Any(c => string.Equals(c.TabelaCompleta, grupo.Key, StringComparison.OrdinalIgnoreCase));

            if (!tabelaExisteNoAlvo)
            {
                var todasColunasDaTabela = colunasFonteCompletas.Values
                    .Where(c => string.Equals(c.TabelaCompleta, grupo.Key, StringComparison.OrdinalIgnoreCase))
                    .OrderBy(c => c.Posicao)
                    .ToList();

                if (todasColunasDaTabela.Count > 0)
                {
                    lote.AppendLine(MontarCreateTable(todasColunasDaTabela));
                }
                continue;
            }

            foreach (var linha in grupo)
            {
                var definicaoFonte = (origemParaDestino ? linha.DefinicaoOrigem : linha.DefinicaoDestino)!;
                var definicaoAlvo = origemParaDestino ? linha.DefinicaoDestino : linha.DefinicaoOrigem;

                lote.AppendLine(definicaoAlvo is null ? MontarAddColumn(definicaoFonte) : MontarAlterColumn(definicaoFonte));
            }
        }

        if (lote.Length == 0)
        {
            return;
        }

        await using SqlConnection conexao = await conexaoAlvo.AbrirConexaoAsync(ct);
        if (!string.IsNullOrWhiteSpace(bancoAlvo))
        {
            conexao.ChangeDatabase(bancoAlvo);
        }

        await Conectar_SQL.ExecutarLoteEmTransacaoAsync(conexao, lote.ToString(), ct);
    }

    /// <summary>Nomes de tipo (sys.types.name) cujo tamanho é em caracteres/bytes (precisa de "(n)" ou "(MAX)").</summary>
    private static readonly string[] TiposComTamanhoCaracteres = { "char", "varchar", "nchar", "nvarchar", "binary", "varbinary" };

    /// <summary>Nomes de tipo cujo tamanho é precisão/escala (precisa de "(p, s)").</summary>
    private static readonly string[] TiposComPrecisao = { "decimal", "numeric" };

    /// <summary>
    /// Tipos de data/hora para os quais <see cref="MontarAddColumn"/>
    /// contorna sozinho o erro 4901 (ADD COLUMN NOT NULL sem DEFAULT numa
    /// tabela com linhas) usando GETDATE() como valor de preenchimento —
    /// pedido explícito do usuário depois de esbarrar nesse erro numa
    /// coluna de data. Não se aplica a nenhum outro tipo (string/numérico/
    /// bit etc.) — nesses casos a limitação documentada continua valendo.
    /// </summary>
    private static readonly string[] TiposDataHora = { "date", "datetime", "datetime2", "smalldatetime", "datetimeoffset" };

    /// <summary>
    /// Coleta a definição de todas as colunas de todas as tabelas de
    /// usuário do banco informado, indexadas por "esquema.tabela.coluna" —
    /// usado por <see cref="CompararBancosAsync"/> para os dois lados da
    /// comparação e por <see cref="AplicarBancosAsync"/> para montar um
    /// CREATE TABLE completo quando a tabela inteira está ausente no alvo.
    /// </summary>
    private static async Task<Dictionary<string, ColunaTabelaDto>> ObterDefinicoesColunasAsync(
        Conectar_SQL conexaoInfo, string banco, CancellationToken ct)
    {
        var colunas = new Dictionary<string, ColunaTabelaDto>(StringComparer.OrdinalIgnoreCase);

        await using SqlConnection conexao = await conexaoInfo.AbrirConexaoAsync(ct);
        if (!string.IsNullOrWhiteSpace(banco))
        {
            conexao.ChangeDatabase(banco);
        }

        await using SqlCommand comando = conexao.CreateCommand();
        comando.CommandText = @"
            SELECT
                s.name AS Esquema, t.name AS Tabela, c.name AS NomeColuna, c.column_id AS Posicao,
                ty.name AS TipoDado, c.max_length AS MaxLength, c.precision AS Precisao, c.scale AS Escala,
                c.is_nullable AS Nulavel, c.is_identity AS IsIdentity
            FROM sys.columns c
            INNER JOIN sys.tables t ON c.object_id = t.object_id
            INNER JOIN sys.schemas s ON t.schema_id = s.schema_id
            INNER JOIN sys.types ty ON c.user_type_id = ty.user_type_id
            WHERE t.is_ms_shipped = 0
            ORDER BY s.name, t.name, c.column_id;";

        await using SqlDataReader leitor = await comando.ExecuteReaderAsync(ct);
        while (await leitor.ReadAsync(ct))
        {
            var esquema = leitor.GetString(0);
            var tabela = leitor.GetString(1);
            var nomeColuna = leitor.GetString(2);
            var tipoDado = leitor.GetString(4);
            var maxLength = leitor.GetInt16(5);

            int? tamanhoCaracteres = null;
            if (TiposComTamanhoCaracteres.Contains(tipoDado, StringComparer.OrdinalIgnoreCase))
            {
                // nchar/nvarchar guardam o tamanho em bytes (2 por caractere);
                // -1 é o marcador de (MAX) e não deve ser dividido.
                tamanhoCaracteres = maxLength == -1
                    ? -1
                    : tipoDado.Equals("nchar", StringComparison.OrdinalIgnoreCase) || tipoDado.Equals("nvarchar", StringComparison.OrdinalIgnoreCase)
                        ? maxLength / 2
                        : maxLength;
            }

            byte? precisao = null;
            byte? escala = null;
            if (TiposComPrecisao.Contains(tipoDado, StringComparer.OrdinalIgnoreCase))
            {
                precisao = leitor.GetByte(6);
                escala = leitor.GetByte(7);
            }

            var chave = $"{esquema}.{tabela}.{nomeColuna}";
            colunas[chave] = new ColunaTabelaDto
            {
                Esquema = esquema,
                Tabela = tabela,
                NomeColuna = nomeColuna,
                Posicao = leitor.GetInt32(3),
                TipoDado = tipoDado,
                MaxLength = tamanhoCaracteres,
                Precisao = precisao,
                Escala = escala,
                Nulavel = leitor.GetBoolean(8),
                IsIdentity = leitor.GetBoolean(9)
            };
        }

        return colunas;
    }

    /// <summary>
    /// Compara a estrutura funcional de duas definições de coluna já
    /// casadas por nome — ver escopo (o que entra/não entra) na
    /// documentação de <see cref="CompararBancosAsync"/>.
    /// </summary>
    private static bool ColunasIguais(ColunaTabelaDto a, ColunaTabelaDto b)
    {
        return string.Equals(a.TipoDado, b.TipoDado, StringComparison.OrdinalIgnoreCase)
            && a.MaxLength == b.MaxLength
            && a.Precisao == b.Precisao
            && a.Escala == b.Escala
            && a.Nulavel == b.Nulavel
            && a.IsIdentity == b.IsIdentity;
    }

    /// <summary>Monta o pedaço "[tipo](tamanho)" ou "[tipo](precisão, escala)" de uma definição de coluna, compartilhado por CREATE TABLE/ADD COLUMN/ALTER COLUMN.</summary>
    private static string MontarDefinicaoTipoColuna(ColunaTabelaDto coluna)
    {
        if (TiposComTamanhoCaracteres.Contains(coluna.TipoDado, StringComparer.OrdinalIgnoreCase) && coluna.MaxLength.HasValue)
        {
            var tamanho = coluna.MaxLength.Value == -1 ? "MAX" : coluna.MaxLength.Value.ToString();
            return $"[{coluna.TipoDado}]({tamanho})";
        }

        if (TiposComPrecisao.Contains(coluna.TipoDado, StringComparer.OrdinalIgnoreCase) && coluna.Precisao.HasValue)
        {
            return $"[{coluna.TipoDado}]({coluna.Precisao}, {coluna.Escala ?? 0})";
        }

        return $"[{coluna.TipoDado}]";
    }

    /// <summary>
    /// Monta um CREATE TABLE completo a partir de TODAS as colunas
    /// conhecidas de uma tabela de origem (usado quando a tabela inteira
    /// está ausente no lado de destino — ver <see cref="AplicarBancosAsync"/>).
    /// Sai sem PRIMARY KEY/FOREIGN KEY/CHECK/DEFAULT/índices — só as colunas.
    /// </summary>
    private static string MontarCreateTable(List<ColunaTabelaDto> colunas)
    {
        var primeira = colunas[0];
        var definicoesColunas = colunas
            .OrderBy(c => c.Posicao)
            .Select(c => $"    [{IdentificadorSql.EscaparColchetes(c.NomeColuna)}] {MontarDefinicaoTipoColuna(c)} " +
                         $"{(c.IsIdentity ? "IDENTITY(1,1) " : string.Empty)}{(c.Nulavel ? "NULL" : "NOT NULL")}");

        return $"CREATE TABLE [{IdentificadorSql.EscaparColchetes(primeira.Esquema)}].[{IdentificadorSql.EscaparColchetes(primeira.Tabela)}] (\n" +
               string.Join(",\n", definicoesColunas) + "\n);";
    }

    /// <summary>
    /// Monta um ALTER TABLE ... ADD (coluna) a partir da definição de
    /// origem — tabela de destino já existe, só falta a coluna. Para uma
    /// coluna NOT NULL de data/hora (<see cref="TiposDataHora"/>), inclui
    /// "DEFAULT GETDATE() WITH VALUES" para contornar sozinho o erro 4901
    /// do SQL Server (ADD COLUMN NOT NULL sem DEFAULT numa tabela com
    /// linhas) — as linhas existentes recebem a data/hora do momento do
    /// ADD como valor de preenchimento. Para os demais tipos NOT NULL essa
    /// situação continua sem contorno automático (ver <see cref="AplicarBancosAsync"/>).
    /// </summary>
    private static string MontarAddColumn(ColunaTabelaDto coluna)
    {
        var identity = coluna.IsIdentity ? "IDENTITY(1,1) " : string.Empty;
        var nulidade = coluna.Nulavel ? "NULL" : "NOT NULL";

        var defaultPreenchimento = !coluna.Nulavel && !coluna.IsIdentity
            && TiposDataHora.Contains(coluna.TipoDado, StringComparer.OrdinalIgnoreCase)
            ? " DEFAULT GETDATE() WITH VALUES"
            : string.Empty;

        return $"ALTER TABLE [{IdentificadorSql.EscaparColchetes(coluna.Esquema)}].[{IdentificadorSql.EscaparColchetes(coluna.Tabela)}] " +
               $"ADD [{IdentificadorSql.EscaparColchetes(coluna.NomeColuna)}] {MontarDefinicaoTipoColuna(coluna)} " +
               $"{identity}{nulidade}{defaultPreenchimento};";
    }

    /// <summary>Monta um ALTER TABLE ... ALTER COLUMN a partir da definição de origem — coluna já existe no destino, só a definição diverge. Não altera IDENTITY (o SQL Server não permite via ALTER COLUMN).</summary>
    private static string MontarAlterColumn(ColunaTabelaDto coluna)
    {
        return $"ALTER TABLE [{IdentificadorSql.EscaparColchetes(coluna.Esquema)}].[{IdentificadorSql.EscaparColchetes(coluna.Tabela)}] " +
               $"ALTER COLUMN [{IdentificadorSql.EscaparColchetes(coluna.NomeColuna)}] {MontarDefinicaoTipoColuna(coluna)} " +
               $"{(coluna.Nulavel ? "NULL" : "NOT NULL")};";
    }
}
