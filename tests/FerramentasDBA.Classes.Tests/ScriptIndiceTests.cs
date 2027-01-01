using FerramentasDBA.Classes.Infraestrutura;
using FerramentasDBA.Classes.Models;
using Xunit;

namespace FerramentasDBA.Classes.Tests;

public class ScriptIndiceTests
{
    private static DefinicaoIndice Indice(string esquema = "dbo", string tabela = "Cliente", string nome = "IX_A") => new()
    {
        Esquema = esquema,
        Tabela = tabela,
        Nome = nome,
        Tipo = "NONCLUSTERED",
        Colunas = new ColunaIndiceDto[] { new() { Nome = "Data" } },
        Compressao = "NONE",
        Filegroup = "PRIMARY"
    };

    [Theory]
    [InlineData("auditoria", "Log", "[auditoria].[Log]")]
    [InlineData("dbo", "Minha.Tabela", "[dbo].[Minha.Tabela]")]
    public void Scripts_UsamEsquemaETabelaDaDefinicao(string esquema, string tabela, string esperado)
    {
        var indice = Indice(esquema, tabela);
        var restricao = indice with { RestricaoUnica = true, Unico = true };

        Assert.Equal($"DROP INDEX [IX_A] ON {esperado};", ScriptIndice.MontarExclusao(indice));
        Assert.Equal($"ALTER TABLE {esperado} DROP CONSTRAINT [IX_A];", ScriptIndice.MontarExclusao(restricao));
        Assert.Equal($"CREATE NONCLUSTERED INDEX [IX_A] ON {esperado} ([Data] ASC)\nON [PRIMARY];",
            ScriptIndice.MontarRecriacao(indice));
        Assert.Equal($"ALTER TABLE {esperado} ADD CONSTRAINT [IX_A] UNIQUE NONCLUSTERED ([Data] ASC)\nON [PRIMARY];",
            ScriptIndice.MontarRecriacao(restricao));
    }

    [Fact]
    public void Scripts_EscapamColcheteNoNome()
    {
        var indice = Indice("a]b", "t]", "i]x");

        Assert.Equal("DROP INDEX [i]]x] ON [a]]b].[t]]];", ScriptIndice.MontarExclusao(indice));
        Assert.StartsWith("CREATE NONCLUSTERED INDEX [i]]x] ON [a]]b].[t]]] (", ScriptIndice.MontarRecriacao(indice));
    }

    [Fact]
    public void Recriacao_ComTodasAsOpcoesJuntas()
    {
        var indice = Indice() with
        {
            Unico = true,
            Colunas = new ColunaIndiceDto[] { new() { Nome = "Nome", Descendente = true }, new() { Nome = "Id" } },
            Incluidas = new[] { "Data", "Cod" },
            Filtro = "([Id]>(0))",
            PadIndex = true,
            FillFactor = 80,
            IgnorarChaveDuplicada = true,
            SemRecalculoEstatistica = true,
            BloqueioDeLinha = false,
            BloqueioDePagina = false,
            OtimizarChaveSequencial = true,
            Compressao = "PAGE",
            Filegroup = "INDICES"
        };

        Assert.Equal(
            "CREATE UNIQUE NONCLUSTERED INDEX [IX_A] ON [dbo].[Cliente] ([Nome] DESC, [Id] ASC)\n" +
            "INCLUDE ([Data], [Cod])\n" +
            "WHERE ([Id]>(0))\n" +
            "WITH (PAD_INDEX = ON, FILLFACTOR = 80, IGNORE_DUP_KEY = ON, STATISTICS_NORECOMPUTE = ON, " +
            "ALLOW_ROW_LOCKS = OFF, ALLOW_PAGE_LOCKS = OFF, OPTIMIZE_FOR_SEQUENTIAL_KEY = ON, DATA_COMPRESSION = PAGE)\n" +
            "ON [INDICES];",
            ScriptIndice.MontarRecriacao(indice));
        Assert.Empty(ScriptIndice.MotivosParaRecusar(indice));
    }

    [Fact]
    public void Recriacao_DeChavePrimaria_LevaAsOpcoesSemIncludeNemWhere()
    {
        var indice = Indice() with { Tipo = "CLUSTERED", ChavePrimaria = true, Unico = true, FillFactor = 90 };

        Assert.Equal(
            "ALTER TABLE [dbo].[Cliente] ADD CONSTRAINT [IX_A] PRIMARY KEY CLUSTERED ([Data] ASC)\nWITH (FILLFACTOR = 90)\nON [PRIMARY];",
            ScriptIndice.MontarRecriacao(indice));
    }

    public static TheoryData<string> Opcoes => new()
    {
        "PAD_INDEX = ON", "FILLFACTOR = 70", "IGNORE_DUP_KEY = ON", "STATISTICS_NORECOMPUTE = ON",
        "ALLOW_ROW_LOCKS = OFF", "ALLOW_PAGE_LOCKS = OFF", "OPTIMIZE_FOR_SEQUENTIAL_KEY = ON",
        "DATA_COMPRESSION = ROW", "DATA_COMPRESSION = PAGE", "ON [OUTRO]"
    };

    [Theory]
    [MemberData(nameof(Opcoes))]
    public void Recriacao_RepeteCadaOpcaoEmSeparado(string opcao)
    {
        var indice = opcao switch
        {
            "PAD_INDEX = ON" => Indice() with { PadIndex = true },
            "FILLFACTOR = 70" => Indice() with { FillFactor = 70 },
            "IGNORE_DUP_KEY = ON" => Indice() with { IgnorarChaveDuplicada = true },
            "STATISTICS_NORECOMPUTE = ON" => Indice() with { SemRecalculoEstatistica = true },
            "ALLOW_ROW_LOCKS = OFF" => Indice() with { BloqueioDeLinha = false },
            "ALLOW_PAGE_LOCKS = OFF" => Indice() with { BloqueioDePagina = false },
            "OPTIMIZE_FOR_SEQUENTIAL_KEY = ON" => Indice() with { OtimizarChaveSequencial = true },
            "DATA_COMPRESSION = ROW" => Indice() with { Compressao = "ROW" },
            "DATA_COMPRESSION = PAGE" => Indice() with { Compressao = "PAGE" },
            _ => Indice() with { Filegroup = "OUTRO" }
        };

        var script = ScriptIndice.MontarRecriacao(indice);

        Assert.Contains(opcao, script);
        // Nada além da opção pedida: o padrão não é escrito.
        Assert.Equal(opcao.StartsWith("ON ", StringComparison.Ordinal) ? 0 : 1, script.Split("WITH (").Length - 1);
        Assert.DoesNotContain(",", script);
    }

    public static TheoryData<string> Situacoes => new()
    {
        "tipo", "sem colunas", "particionado", "desabilitado", "outro desabilitado", "hipotético", "ajuste automático",
        "XML_COMPRESSION", "SUPPRESS_MESSAGES", "amostra", "descrição", "view indexada", "FILESTREAM", "memória",
        "compressão não lida", "compressão columnstore", "filegroup", "estatística"
    };

    [Theory]
    [MemberData(nameof(Situacoes))]
    public void MotivosParaRecusar_CadaSituacaoQueSeriaPerdida(string situacao)
    {
        var clustered = Indice() with { Tipo = "CLUSTERED" };
        var indice = situacao switch
        {
            "tipo" => Indice() with { Tipo = "NONCLUSTERED COLUMNSTORE" },
            "sem colunas" => Indice() with { Colunas = Array.Empty<ColunaIndiceDto>() },
            "particionado" => Indice() with { Particionado = true },
            "desabilitado" => Indice() with { Desabilitado = true },
            "outro desabilitado" => clustered with { OutroIndiceDesabilitado = true },
            "hipotético" => Indice() with { Hipotetico = true },
            "ajuste automático" => Indice() with { CriadoPeloAjusteAutomatico = true },
            "XML_COMPRESSION" => Indice() with { CompressaoXml = true },
            "SUPPRESS_MESSAGES" => Indice() with { SuprimeAvisoDeDuplicada = true },
            "amostra" => Indice() with { AmostraFixaNaEstatistica = true },
            "descrição" => Indice() with { TemDescricao = true },
            "view indexada" => clustered with { EmViewIndexada = true },
            "FILESTREAM" => clustered with { TabelaComFilestream = true },
            "memória" => Indice() with { TabelaEmMemoria = true },
            "compressão não lida" => Indice() with { Compressao = null },
            "compressão columnstore" => Indice() with { Compressao = "COLUMNSTORE" },
            "estatística" => Indice() with { EstatisticaIlegivel = true },
            _ => Indice() with { Filegroup = null }
        };

        Assert.Single(ScriptIndice.MotivosParaRecusar(indice));
    }

    [Fact]
    public void MotivosParaRecusar_NonclusteredNaoEhRecusadoPeloQueSoAfetaOClustered() =>
        Assert.Empty(ScriptIndice.MotivosParaRecusar(
            Indice() with { OutroIndiceDesabilitado = true, EmViewIndexada = true, TabelaComFilestream = true }));

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)] // índice único comum também pode ser alvo de chave estrangeira
    public void MotivosParaRecusar_UsadoPorChaveEstrangeira(bool chavePrimaria, bool restricaoUnica)
    {
        var indice = Indice() with
        {
            Unico = true,
            ChavePrimaria = chavePrimaria,
            RestricaoUnica = restricaoUnica,
            ChavesEstrangeiras = new ChaveEstrangeiraDependente[] { new("FK_Filha", "[vendas].[Filha]") }
        };

        var motivo = Assert.Single(ScriptIndice.MotivosParaRecusar(indice));
        Assert.Contains("FK_Filha", motivo);
        Assert.Contains("[vendas].[Filha]", motivo);
    }

    [Fact]
    public void Arquivo_QuebraDeLinhaNoNomeNaoSaiDoComentario()
    {
        var indice = Indice("dbo", "Cli\r\nDROP TABLE x;", "IX\nDROP TABLE y;");

        var arquivo = ScriptIndice.MontarArquivo(indice, "srv\nSHUTDOWN;", "Vendas", new DateTime(2026, 1, 2, 3, 4, 5));

        var comando = ScriptIndice.MontarRecriacao(indice);
        var cabecalho = arquivo[..arquivo.IndexOf("\n\n", StringComparison.Ordinal)];
        Assert.All(cabecalho.Split('\n'), linha => Assert.StartsWith("-- ", linha));
        Assert.DoesNotContain('\r', cabecalho);
        Assert.Contains("-- Servidor: srv SHUTDOWN;    Banco: Vendas", cabecalho);
        Assert.EndsWith("\n\n" + comando + "\n", arquivo);
    }

    [Fact]
    public void Lote_RecriaTodoIndiceExcluidoUmaVezESoEles()
    {
        var comum = Indice(nome: "IX_Comum");
        var clustered = Indice(nome: "PK_C") with { Tipo = "CLUSTERED", ChavePrimaria = true };
        var unico = Indice(nome: "UQ_U") with { RestricaoUnica = true };

        var lote = ScriptIndice.MontarLoteCollation(new[] { comum, clustered, unico }, "ALTER COLUMN;");

        var esperado = string.Join("\n",
            ScriptIndice.MontarExclusao(comum), ScriptIndice.MontarExclusao(unico), ScriptIndice.MontarExclusao(clustered),
            "ALTER COLUMN;",
            ScriptIndice.MontarRecriacao(clustered), ScriptIndice.MontarRecriacao(comum), ScriptIndice.MontarRecriacao(unico));
        Assert.Equal(esperado, lote);
    }

    [Fact]
    public void Lote_SemIndice_SoAlteraAColuna() =>
        Assert.Equal("ALTER COLUMN;", ScriptIndice.MontarLoteCollation(Array.Empty<DefinicaoIndice>(), "ALTER COLUMN;"));

    [Theory]
    [InlineData(0, 80, 100)]  // padrão do servidor alterado: fixa o 100 no script
    [InlineData(0, 0, 0)]     // padrão de fábrica: nada a escrever
    [InlineData(0, 100, 0)]
    [InlineData(70, 80, 70)]  // fill factor do próprio índice nunca é trocado
    public void FillFactorEfetivo_SoTrocaOZeroComPadraoAlterado(int doIndice, int padrao, int esperado) =>
        Assert.Equal(esperado, ScriptIndice.FillFactorEfetivo(doIndice, padrao));

    public static TheoryData<string> Comparadas => new()
    {
        "único", "tipo", "colunas-chave", "INCLUDE", "filtro", "fill factor", "PAD_INDEX", "IGNORE_DUP_KEY",
        "ALLOW_ROW_LOCKS", "ALLOW_PAGE_LOCKS", "STATISTICS_NORECOMPUTE", "OPTIMIZE_FOR_SEQUENTIAL_KEY",
        "compressão", "filegroup", "desabilitado", "particionado"
    };

    [Theory]
    [MemberData(nameof(Comparadas))]
    public void Diferencas_CadaOpcaoApareceSozinha(string opcao)
    {
        var base_ = Indice();
        var outro = opcao switch
        {
            "único" => base_ with { Unico = true },
            "tipo" => base_ with { Tipo = "CLUSTERED" },
            "colunas-chave" => base_ with { Colunas = new ColunaIndiceDto[] { new() { Nome = "Data", Descendente = true } } },
            "INCLUDE" => base_ with { Incluidas = new[] { "Cod" } },
            "filtro" => base_ with { Filtro = "([Id]>(0))" },
            "fill factor" => base_ with { FillFactor = 80 },
            "PAD_INDEX" => base_ with { PadIndex = true },
            "IGNORE_DUP_KEY" => base_ with { IgnorarChaveDuplicada = true },
            "ALLOW_ROW_LOCKS" => base_ with { BloqueioDeLinha = false },
            "ALLOW_PAGE_LOCKS" => base_ with { BloqueioDePagina = false },
            "STATISTICS_NORECOMPUTE" => base_ with { SemRecalculoEstatistica = true },
            "OPTIMIZE_FOR_SEQUENTIAL_KEY" => base_ with { OtimizarChaveSequencial = true },
            "compressão" => base_ with { Compressao = "PAGE" },
            "filegroup" => base_ with { Filegroup = "OUTRO" },
            "desabilitado" => base_ with { Desabilitado = true },
            _ => base_ with { Particionado = true }
        };

        Assert.Equal(opcao, Assert.Single(ScriptIndice.Diferencas(base_, outro)));
        Assert.Equal(opcao, Assert.Single(ScriptIndice.Diferencas(outro, base_)));
    }

    [Fact]
    public void Diferencas_IguaisApesarDeFillFactor100EOrdemDoInclude()
    {
        var a = Indice() with { Incluidas = new[] { "Cod", "Nome" }, FillFactor = 0 };
        var b = Indice() with { Incluidas = new[] { "nome", "COD" }, FillFactor = 100 };

        Assert.Empty(ScriptIndice.Diferencas(a, b));
    }

    [Fact]
    public void Diferencas_FiltroDiferenciaMaiusculas_EColunaEmOutraOrdemDifere()
    {
        Assert.Equal(new[] { "filtro" },
            ScriptIndice.Diferencas(Indice() with { Filtro = "([N]='ABC')" }, Indice() with { Filtro = "([N]='abc')" }));

        var ab = Indice() with { Colunas = new ColunaIndiceDto[] { new() { Nome = "A" }, new() { Nome = "B" } } };
        var ba = Indice() with { Colunas = new ColunaIndiceDto[] { new() { Nome = "B" }, new() { Nome = "A" } } };
        Assert.Equal(new[] { "colunas-chave" }, ScriptIndice.Diferencas(ab, ba));
    }

    [Fact]
    public void Resumo_MostraOpcoesEEstado()
    {
        var indice = Indice() with { Filtro = "([Id]>(0))", FillFactor = 80, Desabilitado = true };

        Assert.Equal("NONCLUSTERED ([Data] ASC) WHERE ([Id]>(0)) WITH (FILLFACTOR = 80) ON [PRIMARY] desabilitado",
            ScriptIndice.Resumo(indice));
        Assert.Equal("NONCLUSTERED ([Data] ASC) particionado em PS_Ano (faixas não comparadas)",
            ScriptIndice.Resumo(Indice() with { Particionado = true, Filegroup = "PS_Ano" }));
    }

    private static readonly string[] Espacos = { "PRIMARY" };

    private static string MotivoUnico(DefinicaoIndice fonte, params DefinicaoIndice[] noAlvo) =>
        Assert.Single(ScriptIndice.MotivosParaAplicar(fonte, noAlvo, Espacos));

    [Fact]
    public void MotivosParaAplicar_NadaASeRecusar()
    {
        Assert.Empty(ScriptIndice.MotivosParaAplicar(Indice(), new[] { Indice() with { Filtro = "([Id]>(1))" } }, Espacos));
        Assert.Empty(ScriptIndice.MotivosParaAplicar(Indice(), Array.Empty<DefinicaoIndice>(), Espacos));
        // Chave estrangeira e índice desabilitado só no lado copiado: lá nada é apagado.
        Assert.Empty(ScriptIndice.MotivosParaAplicar(Indice() with
        {
            Tipo = "CLUSTERED",
            OutroIndiceDesabilitado = true,
            ChavesEstrangeiras = new ChaveEstrangeiraDependente[] { new("FK", "[dbo].[F]") }
        }, Array.Empty<DefinicaoIndice>(), Espacos));
    }

    [Fact]
    public void MotivosParaAplicar_DizDeQueLadoE()
    {
        Assert.StartsWith("no lado copiado, ", MotivoUnico(Indice() with { Particionado = true }));
        Assert.Contains("não seria copiada", MotivoUnico(Indice() with { TemDescricao = true }));
        Assert.StartsWith("no lado alterado, ", MotivoUnico(Indice(), Indice() with { TemDescricao = true }));
        Assert.Contains("particionado", MotivoUnico(Indice(), Indice() with { Particionado = true }));
        Assert.Contains("desabilitado", MotivoUnico(Indice(), Indice() with { Desabilitado = true }));
        Assert.Contains("FK", MotivoUnico(Indice(), Indice() with
        {
            ChavesEstrangeiras = new ChaveEstrangeiraDependente[] { new("FK", "[dbo].[F]") }
        }));
    }

    [Fact]
    public void MotivosParaAplicar_FilegroupQueNaoExisteNoAlvo() =>
        Assert.Contains("\"FG_Teste\"", MotivoUnico(Indice() with { Filegroup = "FG_Teste" }));

    [Fact]
    public void MotivosParaAplicar_OutroClusteredNoAlvo()
    {
        var fonte = Indice() with { Tipo = "CLUSTERED" };

        Assert.Contains("PK_C", MotivoUnico(fonte, Indice(nome: "PK_C") with { Tipo = "CLUSTERED", ChavePrimaria = true }));
        Assert.Contains("CCI", MotivoUnico(fonte, Indice(nome: "CCI") with { Tipo = "CLUSTERED COLUMNSTORE" }));
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void MotivosParaAplicar_ChaveOuRestricaoComOMesmoNome(bool chave, bool restricao) =>
        Assert.Contains("mesmo nome",
            MotivoUnico(Indice(), Indice() with { ChavePrimaria = chave, RestricaoUnica = restricao }));

    [Fact]
    public void MotivosParaAplicar_ClusteredReligariaDesabilitado()
    {
        var desabilitado = Indice(nome: "IX_Off") with { Desabilitado = true };

        Assert.Contains("desabilitado", MotivoUnico(Indice() with { Tipo = "CLUSTERED" }, desabilitado));
        // Substituindo um clustered que já existe: um motivo só.
        Assert.Contains("desabilitado", MotivoUnico(Indice() with { Tipo = "CLUSTERED" },
            Indice() with { Tipo = "CLUSTERED", OutroIndiceDesabilitado = true }, desabilitado));
        // Nonclustered não religa nada.
        Assert.Empty(ScriptIndice.MotivosParaAplicar(Indice(), new[] { desabilitado }, Espacos));
    }

    [Theory]
    [InlineData("dbo.Cmp", "IX_A", true, "[IX_A] ON [dbo].[Cmp]", "ON")]
    [InlineData("dbo.Cmp", "IX_A", false, "[IX_A] ON [dbo].[Cmp]", "OFF")]
    [InlineData("dbo.Minha.Tabela", "i]x", false, "[i]]x] ON [dbo].[Minha.Tabela]", "OFF")]
    public void Rebuild_RepeteONoRecomputeENaoTrocaAsOutrasOpcoes(
        string tabela, string indice, bool semRecalculo, string alvo, string valor) =>
        Assert.Equal(
            $"ALTER INDEX {alvo} REBUILD PARTITION = ALL WITH (STATISTICS_NORECOMPUTE = {valor}, ONLINE = OFF, SORT_IN_TEMPDB = OFF);",
            ScriptIndice.MontarRebuild(tabela, indice, 2, semRecalculo));

    [Theory]
    // 1 clustered e 2 nonclustered: sem o valor, recusa.
    [InlineData(1, true, " WITH (STATISTICS_NORECOMPUTE = ON, ONLINE = OFF, SORT_IN_TEMPDB = OFF);")]
    [InlineData(1, null, null)]
    [InlineData(2, false, " WITH (STATISTICS_NORECOMPUTE = OFF, ONLINE = OFF, SORT_IN_TEMPDB = OFF);")]
    [InlineData(2, null, null)]
    // 3 XML e 4 espacial.
    [InlineData(3, true, " WITH (STATISTICS_NORECOMPUTE = ON, ONLINE = OFF, SORT_IN_TEMPDB = OFF);")]
    [InlineData(3, null, " WITH (ONLINE = OFF, SORT_IN_TEMPDB = OFF);")]
    [InlineData(4, false, " WITH (STATISTICS_NORECOMPUTE = OFF, ONLINE = OFF, SORT_IN_TEMPDB = OFF);")]
    [InlineData(4, null, " WITH (ONLINE = OFF, SORT_IN_TEMPDB = OFF);")]
    // 5 e 6 columnstore: sem opções, com ou sem valor.
    [InlineData(5, true, ";")]
    [InlineData(5, null, ";")]
    [InlineData(6, false, ";")]
    [InlineData(6, null, ";")]
    // Outro tipo sem o valor (7, hash): recusa.
    [InlineData(7, null, null)]
    public void Rebuild_DependeDoTipoDoIndice(int tipo, bool? semRecalculo, string? fim) =>
        Assert.Equal(
            fim is null ? null : "ALTER INDEX [IX_A] ON [dbo].[Cmp] REBUILD PARTITION = ALL" + fim,
            ScriptIndice.MontarRebuild("dbo.Cmp", "IX_A", tipo, semRecalculo));

    private static Dictionary<string, object?> Colunas(params (string Nome, object? Valor)[] colunas) =>
        colunas.ToDictionary(c => c.Nome, c => c.Valor, StringComparer.OrdinalIgnoreCase);

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AmostraFixa_No2019_VemDeSysStats(bool fixa) =>
        Assert.Equal((fixa, false), ScriptIndice.LerAmostraFixa(Colunas(("has_persisted_sample", fixa)), null));

    [Theory]
    [InlineData(50.0, true)]
    [InlineData(0.0, false)]
    public void AmostraFixa_No2016e2017_VemDasPropriedadesERecusaOIndice(double percentual, bool fixa)
    {
        var lida = ScriptIndice.LerAmostraFixa(Colunas(), Colunas(("persisted_sample_percent", percentual), ("data_", DateTime.Now)));

        Assert.Equal((fixa, false), lida);
        Assert.Equal(fixa, ScriptIndice.MotivosParaRecusar(Indice() with { AmostraFixaNaEstatistica = lida.Fixa })
            .Any(m => m.Contains("amostra")));
    }

    [Fact]
    public void AmostraFixa_SemPermissaoParaLer_EDesconhecidaMasNaoRecusa()
    {
        var lida = ScriptIndice.LerAmostraFixa(Colunas(), Colunas(("persisted_sample_percent", null), ("data_", DateTime.Now)));

        Assert.Equal((false, true), lida);
        Assert.DoesNotContain(ScriptIndice.MotivosParaRecusar(Indice() with { AmostraFixaDesconhecida = true }),
            m => m.Contains("amostra"));
    }

    [Fact]
    public void AmostraFixa_BuildSemORecursoOuEstatisticaNuncaMontada_NaoAvisa()
    {
        Assert.Equal((false, false), ScriptIndice.LerAmostraFixa(Colunas(), Colunas(("data_", DateTime.Now))));
        Assert.Equal((false, false), ScriptIndice.LerAmostraFixa(Colunas(), Colunas(("persisted_sample_percent", null), ("data_", null))));
        Assert.Equal((false, false), ScriptIndice.LerAmostraFixa(Colunas(), null));
        Assert.Null(ScriptIndice.AvisoDeAmostraDesconhecida(Array.Empty<string>()));
    }
}
