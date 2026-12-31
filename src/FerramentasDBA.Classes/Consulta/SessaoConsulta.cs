using System.Diagnostics;
using System.Globalization;
using FerramentasDBA.Classes.Infraestrutura;
using FerramentasDBA.Classes.Models;
using Microsoft.Data.SqlClient;

namespace FerramentasDBA.Classes.Consulta;

/// <summary>
/// A conexão de uma aba do editor de consultas.
///
/// Ao contrário dos módulos (que abrem e fecham uma conexão por operação),
/// aqui a conexão fica aberta enquanto a aba existir. É o que faz tabelas
/// #temporárias, comandos SET, USE e transações continuarem valendo de uma
/// execução para a outra, como no SSMS.
/// </summary>
public sealed class SessaoConsulta : IAsyncDisposable
{
    private const string ColunaPlanoXml = "Microsoft SQL Server 2005 XML Showplan";

    private readonly Conectar_SQL _conectar;
    private SqlConnection? _conexao;

    public SessaoConsulta(Conectar_SQL conectar)
    {
        _conectar = conectar ?? throw new ArgumentNullException(nameof(conectar));
        Banco = conectar.ConfiguracaoAtual?.InitialDatabase ?? string.Empty;
    }

    public string Servidor => _conectar.ConfiguracaoAtual?.ServerName ?? string.Empty;

    /// <summary>Banco atual da sessão. Muda sozinho quando o script executa USE.</summary>
    public string Banco { get; private set; }

    /// <summary>Número da sessão no servidor (SPID), para localizar no Active Monitor.</summary>
    public int? Spid { get; private set; }

    /// <summary>Transações abertas nesta sessão (@@TRANCOUNT) ao fim da última execução.</summary>
    public int TransacoesAbertas { get; private set; }

    public bool Executando { get; private set; }

    /// <summary>Nome do banco que a aba perdeu (apagado ou inacessível), enquanto não escolher outro.</summary>
    public string? BancoPerdido { get; private set; }

    /// <summary>
    /// A aba está sem banco: nada vai ao servidor até escolher um. Não é o mesmo
    /// que <see cref="Banco"/> vazio, que significa "banco padrão do login".
    /// </summary>
    public bool SemBanco => BancoPerdido is not null;

    private const string AvisoSemBanco = "Escolha um banco na lista. Nada foi executado.";

    /// <summary>
    /// Deixa a aba sem banco. Devolve false, sem mexer em nada, se houver
    /// consulta em execução ou uma transação ainda viva nesta conexão.
    /// </summary>
    public async Task<bool> FicarSemBancoAsync()
    {
        if (Executando || SemBanco)
        {
            return false;
        }

        Executando = true;
        try
        {
            if (TransacoesAbertas > 0)
            {
                await AtualizarEstadoAsync().ConfigureAwait(false);
                if (TransacoesAbertas > 0 && _conexao?.State == System.Data.ConnectionState.Open)
                {
                    return false;
                }
            }

            await FecharAsync().ConfigureAwait(false);
            TransacoesAbertas = 0;
            BancoPerdido = Banco;
            Banco = string.Empty;
            return true;
        }
        finally
        {
            Executando = false;
        }
    }

    /// <summary>Executa o script inteiro, lote a lote.</summary>
    public Task<ResultadoConsultaDto> ExecutarAsync(string script, OpcoesConsulta opcoes, CancellationToken ct = default) =>
        ComandarAsync(script, opcoes, somentePlano: false, ct);

    /// <summary>Pede ao servidor só o plano estimado. Nada do script é executado.</summary>
    public Task<ResultadoConsultaDto> ObterPlanoEstimadoAsync(string script, CancellationToken ct = default) =>
        ComandarAsync(script, new OpcoesConsulta(), somentePlano: true, ct);

    public Task ConfirmarTransacaoAsync(CancellationToken ct = default) =>
        EncerrarTransacaoAsync("WHILE @@TRANCOUNT > 0 COMMIT TRANSACTION;", ct);

    public Task DesfazerTransacaoAsync(CancellationToken ct = default) =>
        EncerrarTransacaoAsync("IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;", ct);

    /// <summary>
    /// Troca o banco da sessão. Reconecta em vez de usar USE porque o Azure SQL
    /// não aceita USE; por isso é recusado com transação aberta.
    /// </summary>
    public async Task TrocarBancoAsync(string banco, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(banco) || banco.Equals(Banco, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        if (Executando)
        {
            throw new InvalidOperationException("Espere a consulta terminar antes de trocar de banco.");
        }

        if (TransacoesAbertas > 0)
        {
            throw new InvalidOperationException("Confirme ou desfaça a transação aberta antes de trocar de banco.");
        }

        var anterior = Banco;
        var perdido = BancoPerdido;
        await FecharAsync().ConfigureAwait(false);
        Banco = banco;
        BancoPerdido = null;
        try
        {
            await GarantirConexaoAsync(ct).ConfigureAwait(false);
        }
        catch
        {
            Banco = anterior;
            BancoPerdido = perdido;
            throw;
        }
    }

    /// <summary>
    /// Os bancos do servidor, pela conexão do login (não a da aba). Se o banco
    /// informado no login não abrir mais, a lista é buscada pelo master.
    /// </summary>
    public async Task<List<string>> ListarBancosAsync(CancellationToken ct = default)
    {
        var builder = new SqlConnectionStringBuilder(_conectar.ObterStringConexao());
        try
        {
            return await LerBancosAsync(builder.ConnectionString, ct).ConfigureAwait(false);
        }
        catch (SqlException ex) when (ex.Number is 4060 or 4064)
        {
            builder.InitialCatalog = "master";
            return await LerBancosAsync(builder.ConnectionString, ct).ConfigureAwait(false);
        }
    }

    private static async Task<List<string>> LerBancosAsync(string stringConexao, CancellationToken ct)
    {
        var bancos = new List<string>();
        await using var conexao = new SqlConnection(stringConexao);
        await conexao.OpenAsync(ct).ConfigureAwait(false);
        await using var comando = new SqlCommand("SELECT name FROM sys.databases ORDER BY name;", conexao);
        await using var leitor = await comando.ExecuteReaderAsync(ct).ConfigureAwait(false);
        while (await leitor.ReadAsync(ct).ConfigureAwait(false))
        {
            bancos.Add(leitor.GetString(0));
        }

        return bancos;
    }

    /// <summary>
    /// O banco da aba deixou de existir (ou de abrir)? Não estar na lista não
    /// basta: sem VIEW ANY DATABASE o login não vê todos os bancos que usa. Só
    /// o erro 4060 conta; outra falha sai como exceção.
    /// </summary>
    public async Task<bool> BancoSumiuAsync(IReadOnlyList<string> bancos, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(bancos);
        if (SemBanco || string.IsNullOrWhiteSpace(Banco) || bancos.Contains(Banco, StringComparer.Ordinal))
        {
            return false;
        }

        await using var conexao = new SqlConnection(StringConexao(auxiliar: false));
        try
        {
            await conexao.OpenAsync(ct).ConfigureAwait(false);
            return false;
        }
        catch (SqlException ex) when (ex.Number == 4060)
        {
            return true;
        }
    }

    public async Task<List<ObjetoBancoDto>> ListarObjetosAsync(CancellationToken ct = default)
    {
        const string sql = """
            SELECT s.name, o.name, RTRIM(o.type)
            FROM sys.objects AS o
            INNER JOIN sys.schemas AS s ON s.schema_id = o.schema_id
            WHERE o.type IN ('U', 'V', 'P', 'FN', 'IF', 'TF') AND o.is_ms_shipped = 0
            ORDER BY s.name, o.name;
            """;

        var objetos = new List<ObjetoBancoDto>();
        await using var conexao = await AbrirConexaoAuxiliarAsync(ct).ConfigureAwait(false);
        await using var comando = new SqlCommand(sql, conexao);
        await using var leitor = await comando.ExecuteReaderAsync(ct).ConfigureAwait(false);
        while (await leitor.ReadAsync(ct).ConfigureAwait(false))
        {
            objetos.Add(new ObjetoBancoDto
            {
                Schema = leitor.GetString(0), Nome = leitor.GetString(1), Tipo = leitor.GetString(2)
            });
        }

        return objetos;
    }

    public async Task<List<ColunaObjetoDto>> ListarColunasAsync(ObjetoBancoDto objeto, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(objeto);

        const string sql = """
            SELECT c.name, t.name, c.max_length, c.precision, c.scale, c.is_nullable,
                   CAST(CASE WHEN EXISTS
                   (
                       SELECT 1
                       FROM sys.index_columns AS ic
                       INNER JOIN sys.indexes AS i ON i.object_id = ic.object_id AND i.index_id = ic.index_id
                       WHERE i.is_primary_key = 1 AND ic.object_id = c.object_id AND ic.column_id = c.column_id
                   ) THEN 1 ELSE 0 END AS bit)
            FROM sys.columns AS c
            INNER JOIN sys.types AS t ON t.user_type_id = c.user_type_id
            WHERE c.object_id = OBJECT_ID(@objeto)
            ORDER BY c.column_id;
            """;

        var colunas = new List<ColunaObjetoDto>();
        await using var conexao = await AbrirConexaoAuxiliarAsync(ct).ConfigureAwait(false);
        await using var comando = new SqlCommand(sql, conexao);
        comando.Parameters.AddWithValue("@objeto", NomeDelimitado(objeto));
        await using var leitor = await comando.ExecuteReaderAsync(ct).ConfigureAwait(false);
        while (await leitor.ReadAsync(ct).ConfigureAwait(false))
        {
            colunas.Add(new ColunaObjetoDto
            {
                Nome = leitor.GetString(0),
                Tipo = DescreverTipo(leitor.GetString(1), leitor.GetInt16(2), leitor.GetByte(3), leitor.GetByte(4)),
                AceitaNulo = leitor.GetBoolean(5),
                EhChavePrimaria = leitor.GetBoolean(6)
            });
        }

        return colunas;
    }

    /// <summary>Monta um SELECT com as colunas escritas uma a uma, em vez de SELECT *.</summary>
    public static string MontarSelect(ObjetoBancoDto objeto, IReadOnlyList<ColunaObjetoDto> colunas, int linhas = 100)
    {
        ArgumentNullException.ThrowIfNull(objeto);
        ArgumentNullException.ThrowIfNull(colunas);

        var lista = colunas.Count == 0
            ? "*"
            : string.Join(",\n       ", colunas.Select(c => Delimitar(c.Nome)));
        var chaves = colunas.Where(c => c.EhChavePrimaria).Select(c => Delimitar(c.Nome) + " DESC").ToList();
        var ordem = chaves.Count == 0 ? string.Empty : $"\nORDER BY {string.Join(", ", chaves)}";

        return $"SELECT TOP ({linhas})\n       {lista}\nFROM {NomeDelimitado(objeto)}{ordem};\n";
    }

    public static string NomeDelimitado(ObjetoBancoDto objeto) => $"{Delimitar(objeto.Schema)}.{Delimitar(objeto.Nome)}";

    public async ValueTask DisposeAsync() => await FecharAsync().ConfigureAwait(false);

    /// <summary>
    /// O script tem SET SHOWPLAN_XML, _ALL ou _TEXT (fora de texto e de comentário)? Um OFF no
    /// próprio script faria o "Plano estimado" executar os lotes seguintes.
    /// </summary>
    public static bool MexeNoShowplan(string script) =>
        LeitorTSql.LerTokens(script).Any(t => t.EhUmaDe("SHOWPLAN_XML", "SHOWPLAN_ALL", "SHOWPLAN_TEXT"));

    // ----------------------------------------------------------------
    // Execução
    // ----------------------------------------------------------------

    private async Task<ResultadoConsultaDto> ComandarAsync(
        string script, OpcoesConsulta opcoes, bool somentePlano, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(opcoes);
        if (SemBanco)
        {
            throw new InvalidOperationException(AvisoSemBanco);
        }

        if (Executando)
        {
            throw new InvalidOperationException("Já existe uma consulta em execução nesta aba.");
        }

        if (somentePlano && MexeNoShowplan(script))
        {
            throw new InvalidOperationException(
                "Tire o SET SHOWPLAN do script: o Plano estimado já faz isso. Nada foi executado.");
        }

        // Antes de abrir a conexão: um "GO" inválido não deve chegar ao servidor.
        var lotes = LeitorTSql.SepararLotes(script);

        Executando = true;
        var resultado = new ResultadoConsultaDto();
        var relogio = Stopwatch.StartNew();
        try
        {
            var perdeuSessao = TransacoesAbertas > 0 && _conexao?.State != System.Data.ConnectionState.Open;
            var conexao = await GarantirConexaoAsync(ct).ConfigureAwait(false);
            if (perdeuSessao)
            {
                TransacoesAbertas = 0;
                throw new InvalidOperationException(
                    "A conexão caiu com uma transação aberta, e o servidor desfez essa transação. " +
                    "Uma nova conexão já foi aberta: confira os dados e execute de novo.");
            }

            // Leitura síncrona numa thread de trabalho: no SqlClient ela é bem
            // mais rápida que a assíncrona para resultados grandes, e a tela
            // continua livre do mesmo jeito.
            await Task.Run(() => ExecutarLotes(conexao, lotes, opcoes, somentePlano, resultado, ct), CancellationToken.None)
                .ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            resultado.Cancelado = true;
        }
        finally
        {
            await AtualizarEstadoAsync().ConfigureAwait(false);
            Executando = false;
            resultado.Duracao = relogio.Elapsed;
        }

        await SugerirNomesAsync(script, resultado, ct).ConfigureAwait(false);
        return resultado;
    }

    // Para tabela, procedure ou coluna que não existe, procura no banco nomes
    // parecidos com o digitado. É só um complemento: se falhar, fica a
    // orientação sem os nomes.
    private async Task SugerirNomesAsync(string script, ResultadoConsultaDto resultado, CancellationToken ct)
    {
        var erros = resultado.Mensagens.Where(m => m.NumeroErro is ExplicadorErroSql.ColunaInvalida
            or ExplicadorErroSql.ObjetoInvalido or ExplicadorErroSql.ProcedureInexistente).Take(20).ToList();
        if (erros.Count == 0 || resultado.Cancelado)
        {
            return;
        }

        try
        {
            var objetos = await ListarObjetosAsync(ct).ConfigureAwait(false);
            var palavras = LeitorTSql.LerTokens(script)
                .Where(t => t.Tipo is TipoTokenSql.Palavra or TipoTokenSql.IdentificadorDelimitado)
                .Select(t => t.Valor.Trim('[', ']', '"')).ToHashSet(StringComparer.OrdinalIgnoreCase);

            var colunas = new List<string>();
            if (erros.Any(m => m.NumeroErro == ExplicadorErroSql.ColunaInvalida))
            {
                foreach (var objeto in objetos.Where(o => o.Tipo is "U" or "V" && palavras.Contains(o.Nome)).Take(10))
                {
                    colunas.AddRange((await ListarColunasAsync(objeto, ct).ConfigureAwait(false)).Select(c => c.Nome));
                }
            }

            foreach (var erro in erros)
            {
                // O texto já vem com "Erro 207, nível 16...": o nome é o único trecho entre aspas.
                if (ExplicadorErroSql.NomeCitado(erro.Texto) is not { } nome)
                {
                    continue;
                }

                var candidatos = erro.NumeroErro switch
                {
                    ExplicadorErroSql.ColunaInvalida => colunas,
                    ExplicadorErroSql.ProcedureInexistente => objetos.Where(o => o.Tipo == "P").Select(o => o.NomeExibicao),
                    _ => objetos.Where(o => o.Tipo is "U" or "V").Select(o => o.NomeExibicao)
                };
                erro.ComoArrumar = ExplicadorErroSql.ComoArrumar(erro.NumeroErro, erro.Texto, ExplicadorErroSql.Parecidos(nome, candidatos));
            }
        }
        catch (Exception ex) when (ex is SqlException or InvalidOperationException or OperationCanceledException)
        {
            // Ver comentário do método.
        }
    }

    /// <summary>
    /// O erro mostra que o USE do lote pode não ter trocado o banco: 911 (não
    /// existe), 916 (sem acesso), 40508 (Azure SQL não troca de banco com USE)
    /// ou qualquer outro erro com a conexão fora do banco do último USE (banco
    /// fora do ar, em restauração, erro de sintaxe no lote). Erro em lote sem
    /// USE não conta, e USE HINT e USE PLAN são dicas de consulta, não troca.
    /// </summary>
    public static bool UseFalhou(int numeroErro, string lote, string bancoAtual)
    {
        var tokens = LeitorTSql.LerTokens(lote).Where(t => t.Tipo != TipoTokenSql.Comentario).ToList();
        string? destino = null;
        for (var i = 0; i < tokens.Count - 1; i++)
        {
            if (tokens[i].Eh("USE") && !tokens[i + 1].Eh("PLAN") &&
                !(tokens[i + 1].Eh("HINT") && i + 2 < tokens.Count && tokens[i + 2].Eh("(")))
            {
                destino = AnalisadorBoasPraticas.NomeDeBanco(tokens[i + 1]) ?? string.Empty;
            }
        }

        return destino is not null &&
            (numeroErro is 911 or 916 or 40508 || !destino.Equals(bancoAtual, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Roda os lotes em ordem, cada um tantas vezes quanto o "GO n" pedir.
    /// <paramref name="executar"/> devolve os números dos erros daquela execução,
    /// ou null para parar. Quando um USE falha, nada mais roda, para nenhum
    /// comando cair no banco errado; devolve o número do erro nesse caso.
    /// </summary>
    public static int? PercorrerLotes(IReadOnlyList<LoteSql> lotes, Func<LoteSql, IReadOnlyList<int>?> executar, Func<string> bancoAtual)
    {
        foreach (var lote in lotes)
        {
            for (var vez = 0; vez < lote.Repeticoes; vez++)
            {
                if (executar(lote) is not { } erros)
                {
                    return null;
                }

                foreach (var numero in erros)
                {
                    if (UseFalhou(numero, lote.Texto, bancoAtual()))
                    {
                        return numero;
                    }
                }
            }
        }

        return null;
    }

    private static void ExecutarLotes(SqlConnection conexao, List<LoteSql> lotes, OpcoesConsulta opcoes,
        bool somentePlano, ResultadoConsultaDto resultado, CancellationToken ct)
    {
        var linhaDoLote = 1;
        var errosDoLote = new List<int>();

        void AoReceberMensagem(object _, SqlInfoMessageEventArgs e)
        {
            // Com FireInfoMessageEventOnUserErrors os erros comuns também
            // chegam por aqui, e o lote segue como no SSMS.
            foreach (SqlError erro in e.Errors)
            {
                // Nível até 10 é aviso ou PRINT, não erro.
                if (erro.Class > 10)
                {
                    errosDoLote.Add(erro.Number);
                }

                AdicionarMensagem(resultado, erro, linhaDoLote);
            }
        }

        conexao.FireInfoMessageEventOnUserErrors = true;
        conexao.InfoMessage += AoReceberMensagem;
        var ligados = new List<string>();
        try
        {
            void Ligar(string opcao)
            {
                ExecutarSimples(conexao, $"SET {opcao} ON;");
                ligados.Add(opcao);
            }

            if (somentePlano)
            {
                Ligar("SHOWPLAN_XML");
            }
            else
            {
                if (opcoes.AbrirTransacao)
                {
                    ExecutarSimples(conexao, "IF @@TRANCOUNT = 0 BEGIN TRANSACTION;");
                }

                if (opcoes.IncluirEstatisticas)
                {
                    Ligar("STATISTICS IO");
                    Ligar("STATISTICS TIME");
                }

                if (opcoes.IncluirPlanoReal)
                {
                    Ligar("STATISTICS XML");
                }
            }

            var useFalho = PercorrerLotes(lotes, lote =>
            {
                linhaDoLote = lote.LinhaInicial;
                errosDoLote.Clear();
                ct.ThrowIfCancellationRequested();
                try
                {
                    ExecutarLote(conexao, lote, opcoes, resultado, ct);
                }
                catch (SqlException ex) when (!ct.IsCancellationRequested)
                {
                    foreach (SqlError erro in ex.Errors)
                    {
                        AdicionarMensagem(resultado, erro, linhaDoLote);
                    }

                    // Só chegam aqui falhas graves ou tempo esgotado.
                    // Os lotes seguintes podem depender deste: para tudo.
                    return null;
                }
                catch (Exception) when (ct.IsCancellationRequested)
                {
                    throw new OperationCanceledException(ct);
                }

                return errosDoLote;
            }, () => conexao.Database);

            if (useFalho is { } numero)
            {
                resultado.Mensagens.Add(new MensagemConsultaDto
                {
                    EhErro = true,
                    Texto = $"Script interrompido: houve erro ({numero}) no lote do USE, e a conexão continua no " +
                            $"banco {conexao.Database}. Os lotes seguintes não foram executados. O que rodou antes não foi desfeito: " +
                            "se houver transação aberta, confira e escolha Confirmar ou Desfazer."
                });
            }
        }
        finally
        {
            for (var i = ligados.Count - 1; i >= 0 && conexao.State == System.Data.ConnectionState.Open; i--)
            {
                try
                {
                    ExecutarSimples(conexao, $"SET {ligados[i]} OFF;");
                }
                catch (SqlException)
                {
                    // Uma sessão presa em SHOWPLAN responderia toda consulta
                    // com um plano: melhor derrubá-la e abrir outra depois.
                    conexao.Close();
                }
            }

            conexao.InfoMessage -= AoReceberMensagem;
            conexao.FireInfoMessageEventOnUserErrors = false;
        }
    }

    private static void ExecutarLote(SqlConnection conexao, LoteSql lote, OpcoesConsulta opcoes,
        ResultadoConsultaDto resultado, CancellationToken ct)
    {
        using var comando = new SqlCommand(lote.Texto, conexao) { CommandTimeout = opcoes.TempoLimiteSegundos };
        comando.StatementCompleted += (_, e) => resultado.Mensagens.Add(new MensagemConsultaDto
        {
            Texto = e.RecordCount == 1 ? "(1 linha afetada)" : $"({e.RecordCount:N0} linhas afetadas)"
        });

        // Cancel() não tem efeito se chegar um instante antes de o comando
        // começar no servidor; por isso insiste até o lote terminar.
        using var loteTerminou = new CancellationTokenSource();
        var fim = loteTerminou.Token;
        using var cancelamento = ct.Register(() => _ = Task.Run(async () =>
        {
            while (!fim.IsCancellationRequested)
            {
                comando.Cancel();
                await Task.Delay(500, CancellationToken.None).ConfigureAwait(false);
            }
        }, CancellationToken.None));
        try
        {
            LerLote(comando, lote, opcoes, resultado, ct);
        }
        finally
        {
            loteTerminou.Cancel();
        }
    }

    private static void LerLote(SqlCommand comando, LoteSql lote, OpcoesConsulta opcoes,
        ResultadoConsultaDto resultado, CancellationToken ct)
    {
        var podePararNoLimite = opcoes.MaximoLinhas > 0 && AnalisadorBoasPraticas.EhApenasUmSelect(lote.Texto);

        using var leitor = comando.ExecuteReader();
        do
        {
            if (leitor.FieldCount == 0)
            {
                continue;
            }

            if (leitor.FieldCount == 1 && leitor.GetName(0) == ColunaPlanoXml)
            {
                while (leitor.Read())
                {
                    resultado.PlanosXml.Add(leitor.GetString(0));
                }

                continue;
            }

            LerConjunto(leitor, opcoes.MaximoLinhas, resultado, ct, podePararNoLimite && !opcoes.IncluirPlanoReal, out var parou);
            if (parou)
            {
                // Sem isto, fechar o leitor esperaria o servidor mandar todas
                // as linhas que faltam.
                comando.Cancel();
                try
                {
                    leitor.Close();
                }
                catch (SqlException)
                {
                    // Resposta esperada do próprio cancelamento.
                }

                return;
            }
        }
        while (leitor.NextResult());

        ct.ThrowIfCancellationRequested();
    }

    private static void LerConjunto(SqlDataReader leitor, int maximo, ResultadoConsultaDto resultado,
        CancellationToken ct, bool podeParar, out bool parou)
    {
        parou = false;
        var conjunto = new ConjuntoResultadoDto();
        for (var i = 0; i < leitor.FieldCount; i++)
        {
            var nome = leitor.GetName(i);
            conjunto.Colunas.Add(string.IsNullOrEmpty(nome) ? "(sem nome)" : nome);
        }

        resultado.Conjuntos.Add(conjunto);

        while (leitor.Read())
        {
            ct.ThrowIfCancellationRequested();

            if (maximo > 0 && conjunto.Linhas.Count >= maximo)
            {
                conjunto.Truncado = true;
                if (podeParar)
                {
                    parou = true;
                    return;
                }

                // Há outros comandos no lote: descarta o excedente, mas deixa
                // o servidor chegar até eles.
                continue;
            }

            var valores = new object?[leitor.FieldCount];
            for (var i = 0; i < valores.Length; i++)
            {
                valores[i] = LerValor(leitor, i);
            }

            conjunto.Linhas.Add(valores);
        }
    }

    private static object? LerValor(SqlDataReader leitor, int i)
    {
        if (leitor.IsDBNull(i))
        {
            return null;
        }

        try
        {
            return leitor.GetValue(i);
        }
        catch (Exception ex) when (ex is not SqlException)
        {
            // geography, geometry e hierarchyid precisam de uma biblioteca à
            // parte; decimal acima de 28 dígitos não cabe no decimal do .NET.
            try
            {
                return leitor.GetProviderSpecificValue(i).ToString();
            }
            catch (Exception ex2) when (ex2 is not SqlException)
            {
                return $"({leitor.GetDataTypeName(i)}: não exibível)";
            }
        }
    }

    private static void AdicionarMensagem(ResultadoConsultaDto resultado, SqlError erro, int linhaDoLote)
    {
        if (erro.Number == 0 && erro.Class == 11)
        {
            // "Operação cancelada pelo usuário": resposta do servidor ao
            // Cancel(), inclusive quando paramos no limite de linhas.
            return;
        }

        if (erro.Class <= 10)
        {
            resultado.Mensagens.Add(new MensagemConsultaDto { Texto = erro.Message });
            return;
        }

        // Erro dentro de procedure: a linha é a da procedure, não a do script.
        var emProcedure = !string.IsNullOrEmpty(erro.Procedure);
        int? linha = emProcedure || erro.LineNumber < 1 ? null : erro.LineNumber + linhaDoLote - 1;
        var onde = emProcedure
            ? $", procedure {erro.Procedure}, linha {erro.LineNumber}"
            : linha is null ? string.Empty : $", linha {linha}";

        resultado.Mensagens.Add(new MensagemConsultaDto
        {
            EhErro = true,
            NumeroErro = erro.Number,
            ComoArrumar = ExplicadorErroSql.ComoArrumar(erro.Number, erro.Message),
            Linha = linha,
            Texto = erro.Number == -2
                ? "Tempo limite esgotado: a consulta foi interrompida."
                : $"Erro {erro.Number}, nível {erro.Class}{onde}: {erro.Message}"
        });
    }

    // ----------------------------------------------------------------
    // Conexão
    // ----------------------------------------------------------------

    private string StringConexao(bool auxiliar)
    {
        if (SemBanco)
        {
            throw new InvalidOperationException(AvisoSemBanco);
        }

        var builder = new SqlConnectionStringBuilder(_conectar.ObterStringConexao())
        {
            ApplicationName = $"{Conectar_SQL.NomeAplicacao} - Consulta",
            // Sem pool a conexão fecha de verdade ao fechar a aba, e o servidor
            // desfaz na hora qualquer transação esquecida aberta.
            Pooling = auxiliar
        };

        if (!string.IsNullOrWhiteSpace(Banco))
        {
            builder.InitialCatalog = Banco;
        }

        return builder.ConnectionString;
    }

    private async Task<SqlConnection> GarantirConexaoAsync(CancellationToken ct)
    {
        if (_conexao?.State == System.Data.ConnectionState.Open)
        {
            return _conexao;
        }

        await FecharAsync().ConfigureAwait(false);
        var conexao = new SqlConnection(StringConexao(auxiliar: false));
        try
        {
            await conexao.OpenAsync(ct).ConfigureAwait(false);
        }
        catch
        {
            await conexao.DisposeAsync().ConfigureAwait(false);
            throw;
        }

        _conexao = conexao;
        Banco = conexao.Database;
        Spid = conexao.ServerProcessId;
        return conexao;
    }

    // O painel de objetos usa outra conexão para não esperar a consulta em
    // andamento nem participar da transação do usuário.
    private async Task<SqlConnection> AbrirConexaoAuxiliarAsync(CancellationToken ct)
    {
        var conexao = new SqlConnection(StringConexao(auxiliar: true));
        try
        {
            await conexao.OpenAsync(ct).ConfigureAwait(false);
            // Sem banco, uma busca antiga que terminou agora não o traz de volta.
            if (!SemBanco && string.IsNullOrWhiteSpace(Banco))
            {
                Banco = conexao.Database;
            }

            return conexao;
        }
        catch
        {
            await conexao.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    private async Task EncerrarTransacaoAsync(string sql, CancellationToken ct)
    {
        if (Executando)
        {
            throw new InvalidOperationException("Espere a consulta terminar.");
        }

        if (_conexao?.State != System.Data.ConnectionState.Open)
        {
            TransacoesAbertas = 0;
            throw new InvalidOperationException("A conexão caiu, e o servidor desfez a transação que estava aberta.");
        }

        Executando = true;
        try
        {
            await using var comando = new SqlCommand(sql, _conexao) { CommandTimeout = 0 };
            await comando.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
        }
        finally
        {
            await AtualizarEstadoAsync().ConfigureAwait(false);
            Executando = false;
        }
    }

    private async Task AtualizarEstadoAsync()
    {
        if (_conexao?.State != System.Data.ConnectionState.Open)
        {
            return;
        }

        Banco = _conexao.Database;
        try
        {
            await using var comando = new SqlCommand("SELECT @@TRANCOUNT;", _conexao);
            TransacoesAbertas = Convert.ToInt32(await comando.ExecuteScalarAsync().ConfigureAwait(false), CultureInfo.InvariantCulture);
        }
        catch (SqlException)
        {
            // Não dá para saber o estado: mantém o último conhecido, para não
            // dizer que não há transação quando talvez haja.
        }
    }

    private async Task FecharAsync()
    {
        var conexao = _conexao;
        _conexao = null;
        Spid = null;
        if (conexao is not null)
        {
            await conexao.DisposeAsync().ConfigureAwait(false);
            TransacoesAbertas = 0;
        }
    }

    private static void ExecutarSimples(SqlConnection conexao, string sql)
    {
        using var comando = new SqlCommand(sql, conexao);
        comando.ExecuteNonQuery();
    }

    public static string Delimitar(string nome) => $"[{IdentificadorSql.EscaparColchetes(nome)}]";

    private static string DescreverTipo(string tipo, short tamanho, byte precisao, byte escala) => tipo switch
    {
        "varchar" or "char" or "varbinary" or "binary" => $"{tipo}({(tamanho < 0 ? "max" : tamanho)})",
        "nvarchar" or "nchar" => $"{tipo}({(tamanho < 0 ? "max" : tamanho / 2)})",
        "decimal" or "numeric" => $"{tipo}({precisao},{escala})",
        "datetime2" or "time" or "datetimeoffset" => $"{tipo}({escala})",
        _ => tipo
    };
}
