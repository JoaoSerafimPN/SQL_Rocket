using FerramentasDBA.Classes.Infraestrutura;
using FerramentasDBA.Classes.Models;
using FerramentasDBA.Classes.Modulos;
using Xunit;

namespace FerramentasDBA.Classes.Tests;

public class ScriptColunaTests
{
    [Fact]
    public void MotivosDeProtecao_ColunaComumNaoEhRecusada() =>
        Assert.Empty(ScriptColuna.MotivosDeProtecao(mascara: false, sparse: false));

    [Theory]
    [InlineData(true, false, "MASKED")]
    [InlineData(false, true, "SPARSE")]
    public void MotivosDeProtecao_DizOQueSeriaPerdido(bool mascara, bool sparse, string esperado) =>
        Assert.Contains(esperado, Assert.Single(ScriptColuna.MotivosDeProtecao(mascara, sparse)));

    [Fact]
    public void MotivosDeProtecao_OsDois() =>
        Assert.Equal(2, ScriptColuna.MotivosDeProtecao(mascara: true, sparse: true).Count);

    private static ColunaTabelaDto Texto(string nome = "Nome", string tabela = "T", string collation = "Latin1_General_CS_AS", int tamanho = 80) => new()
    {
        Esquema = "dbo",
        Tabela = tabela,
        NomeColuna = nome,
        TipoDado = "varchar",
        MaxLength = tamanho,
        Collation = collation
    };

    private static ColunaTabelaDto Numero(string nome = "Id", string tabela = "T") => new()
    {
        Esquema = "dbo",
        Tabela = tabela,
        NomeColuna = nome,
        TipoDado = "int"
    };

    private static ComparacaoColunaDto Linha(ColunaTabelaDto? origem, ColunaTabelaDto? destino) =>
        new() { DefinicaoOrigem = origem, DefinicaoDestino = destino };

    /// <summary>Planeja Origem → Destino. A tabela dbo.T existe nos dois lados (coluna Chave).</summary>
    private static AplicacaoComparadorDto Aplicar(ColunaTabelaDto? fonte, ColunaTabelaDto? alvo) =>
        ScriptColuna.Planejar(
            new[] { Linha(fonte, alvo) },
            Lista(Numero("Chave"), fonte),
            Lista(Numero("Chave"), alvo),
            origemParaDestino: true);

    private static ColunaTabelaDto[] Lista(params ColunaTabelaDto?[] colunas) => colunas.OfType<ColunaTabelaDto>().ToArray();

    [Fact]
    public void ColunaExistente_MantemACollationDoLadoAlterado_NosDoisSentidos()
    {
        var a = Texto(collation: "Latin1_General_CS_AS", tamanho: 80);
        var b = Texto(collation: "Latin1_General_BIN2", tamanho: 50);

        var ida = Aplicar(a, b);
        var volta = ScriptColuna.Planejar(new[] { Linha(a, b) }, new[] { b }, new[] { a }, origemParaDestino: false);

        Assert.Equal("ALTER TABLE [dbo].[T] ALTER COLUMN [Nome] [varchar](80) COLLATE Latin1_General_BIN2 NOT NULL;", ida.Lote);
        Assert.Equal("ALTER TABLE [dbo].[T] ALTER COLUMN [Nome] [varchar](50) COLLATE Latin1_General_CS_AS NOT NULL;", volta.Lote);
        Assert.Equal(new[] { "Coluna alterada dbo.T.Nome" }, ida.Aplicaveis);
        Assert.Contains(ida.Avisos, x => x.StartsWith("A collation atual") && x.Contains("dbo.T.Nome"));
    }

    [Fact]
    public void ColunaNova_UsaACollationDoLadoCopiado_InclusiveMax()
    {
        var plano = Aplicar(Texto(tamanho: -1) with { TipoDado = "nvarchar", Nulavel = true }, null);

        Assert.Equal("ALTER TABLE [dbo].[T] ADD [Nome] [nvarchar](MAX) COLLATE Latin1_General_CS_AS NULL;", plano.Lote);
        Assert.Equal(new[] { "Coluna nova dbo.T.Nome" }, plano.Aplicaveis);
    }

    [Fact]
    public void ColunaNovaQueNaoETexto_SaiSemCollate() =>
        Assert.Equal("ALTER TABLE [dbo].[T] ADD [Id] [int] NOT NULL;", Aplicar(Numero(), null).Lote);

    [Fact]
    public void TabelaNova_UsaACollationDoLadoCopiado_ETrazTodasAsColunas()
    {
        var id = Numero("Id", "Inteira") with { Posicao = 1, IsIdentity = true };
        var nome = Texto("Nome", "Inteira", tamanho: -1) with { Posicao = 2 };

        var plano = ScriptColuna.Planejar(new[] { Linha(nome, null) }, new[] { nome, id }, Lista(Numero("Chave")), true);

        Assert.Equal(
            "CREATE TABLE [dbo].[Inteira] (\n    [Id] [int] IDENTITY(1,1) NOT NULL,\n" +
            "    [Nome] [varchar](MAX) COLLATE Latin1_General_CS_AS NOT NULL\n);", plano.Lote);
        Assert.Equal(new[] { "Tabela nova dbo.Inteira (2 coluna(s))" }, plano.Aplicaveis);
        Assert.Contains(plano.Avisos, x => x.StartsWith("Coluna e tabela novas saem sem"));
    }

    [Fact]
    public void TabelaNova_ComVariasLinhas_EntraUmaVezSo()
    {
        var id = Numero("Id", "Inteira");
        var nome = Texto("Nome", "Inteira");

        var plano = ScriptColuna.Planejar(new[] { Linha(id, null), Linha(nome, null) }, new[] { id, nome }, Array.Empty<ColunaTabelaDto>(), true);

        Assert.Single(plano.Aplicaveis);
    }

    [Fact]
    public void TabelaQueJaExiste_NuncaGeraCreateTable() =>
        Assert.DoesNotContain("CREATE TABLE", Aplicar(Texto(), null).Lote);

    [Fact]
    public void NumeroQueViraTexto_UsaACollationDoLadoCopiado()
    {
        var plano = Aplicar(Texto(tamanho: 20), Numero("Nome"));

        Assert.Equal("ALTER TABLE [dbo].[T] ALTER COLUMN [Nome] [varchar](20) COLLATE Latin1_General_CS_AS NOT NULL;", plano.Lote);
        Assert.Contains(plano.Avisos, x => x.StartsWith("Passam a ser texto"));
    }

    [Fact]
    public void TextoQueViraNumero_SaiSemCollate()
    {
        var plano = Aplicar(Numero("Nome"), Texto());

        Assert.Equal("ALTER TABLE [dbo].[T] ALTER COLUMN [Nome] [int] NOT NULL;", plano.Lote);
        Assert.Contains(plano.Avisos, x => x.StartsWith("Mudam de tipo"));
    }

    [Fact]
    public void SoACollationDifere_EIgualComObservacaoESemComando()
    {
        var a = Texto(collation: "Latin1_General_CS_AS");
        var b = Texto(collation: "Latin1_General_BIN2");

        var plano = Aplicar(a, b);

        Assert.True(ScriptColuna.Iguais(a, b));
        Assert.Equal("Collation diferente (o Aplicar não muda)", ScriptColuna.Observacao(a, b));
        Assert.Empty(plano.Lote);
        Assert.Empty(plano.Aplicaveis);
        Assert.Empty(plano.Recusados);
    }

    [Fact]
    public void Observacao_DizOndeHaMascaraESparse_EFicaVaziaSemNada()
    {
        Assert.Equal("MASKED na origem; SPARSE na origem e no destino",
            ScriptColuna.Observacao(Texto() with { Mascara = true, Sparse = true }, Texto() with { Sparse = true }));
        Assert.Equal("MASKED no destino", ScriptColuna.Observacao(null, Texto() with { Mascara = true }));
        Assert.Empty(ScriptColuna.Observacao(Texto(), Texto()));
    }

    [Theory]
    [InlineData(true, false, "MASKED")]
    [InlineData(false, true, "SPARSE")]
    public void MascaraOuSparse_EmQualquerLado_Recusa(bool mascara, bool sparse, string esperado)
    {
        ColunaTabelaDto Protegida(ColunaTabelaDto c) => c with { Mascara = mascara, Sparse = sparse };
        var copiada = Texto(tamanho: 80);
        var alterada = Texto(tamanho: 50);

        foreach (var (plano, lado) in new[]
        {
            (Aplicar(Protegida(copiada), alterada), "no lado copiado"),
            (Aplicar(copiada, Protegida(alterada)), "no lado alterado"),
            (Aplicar(Protegida(copiada), null), "no lado copiado")
        })
        {
            Assert.Empty(plano.Lote);
            var motivo = Assert.Single(Assert.Single(plano.Recusados).Motivos);
            Assert.Contains(esperado, motivo);
            Assert.StartsWith(lado, motivo);
        }
    }

    [Theory]
    [InlineData(true, false, "MASKED")]
    [InlineData(false, true, "SPARSE")]
    public void MascaraOuSparse_EmTabelaNova_RecusaATabelaInteira(bool mascara, bool sparse, string esperado)
    {
        var id = Numero("Id", "Inteira");
        var doc = Texto("Doc", "Inteira") with { Mascara = mascara, Sparse = sparse };

        var plano = ScriptColuna.Planejar(new[] { Linha(id, null) }, new[] { id, doc }, Array.Empty<ColunaTabelaDto>(), true);

        Assert.Empty(plano.Lote);
        var recusado = Assert.Single(plano.Recusados);
        Assert.Equal("dbo.Inteira (tabela nova)", recusado.Item);
        var motivo = Assert.Single(recusado.Motivos);
        Assert.StartsWith("coluna Doc: ", motivo);
        Assert.Contains(esperado, motivo);
    }

    [Theory]
    [InlineData("is_computed", true, "calculada")]
    [InlineData("graph_type", 1, "grafo")]
    [InlineData("generated_always_type", (byte)1, "GENERATED ALWAYS")]
    [InlineData("encryption_type", 2, "Always Encrypted")]
    [InlineData("is_filestream", true, "FILESTREAM")]
    [InlineData("is_column_set", true, "conjunto de colunas esparsas")]
    [InlineData("xml_collection_id", 65537, "XML com esquema")]
    [InlineData("is_rowguidcol", true, "ROWGUIDCOL")]
    [InlineData("nao_replica_", true, "NOT FOR REPLICATION")]
    [InlineData("tipo_do_usuario_", true, "tipo criado pelo usuário")]
    public void OutroRecurso_RecusaNosDoisLados(string colunaDoCatalogo, object valor, string esperado)
    {
        var recursos = ScriptColuna.OutrosRecursos(new Dictionary<string, object?> { [colunaDoCatalogo] = valor });
        var comRecurso = Texto(tamanho: 80) with { Recursos = recursos };

        Assert.Contains(esperado, Assert.Single(recursos));
        Assert.Contains(esperado, Assert.Single(Assert.Single(Aplicar(comRecurso, Texto(tamanho: 50)).Recusados).Motivos));
        Assert.Contains(esperado, Assert.Single(Assert.Single(Aplicar(Texto(tamanho: 50), comRecurso).Recusados).Motivos));
    }

    [Fact]
    public void OutrosRecursos_ColunaComumNaoTemNenhum() =>
        Assert.Empty(ScriptColuna.OutrosRecursos(new Dictionary<string, object?>
        {
            ["is_computed"] = false,
            ["graph_type"] = null,
            ["generated_always_type"] = (byte)0,
            ["encryption_type"] = null,
            ["is_filestream"] = false,
            ["is_column_set"] = false,
            ["xml_collection_id"] = 0,
            ["is_rowguidcol"] = false,
            ["nao_replica_"] = null,
            ["tipo_do_usuario_"] = false
        }));

    [Theory]
    [InlineData("is_rowguidcol", "ROWGUIDCOL")]
    [InlineData("nao_replica_", "NOT FOR REPLICATION")]
    [InlineData("tipo_do_usuario_", "tipo criado pelo usuário")]
    public void RecursoQueSeriaPerdido_RecusaColunaNovaETabelaNovaInteira(string colunaDoCatalogo, string esperado)
    {
        var recursos = ScriptColuna.OutrosRecursos(new Dictionary<string, object?> { [colunaDoCatalogo] = true });
        var id = Numero("Id", "Inteira");
        var guia = Numero("Guia", "Inteira") with { Recursos = recursos };

        var coluna = Aplicar(Numero("Guia") with { Recursos = recursos }, null);
        var tabela = ScriptColuna.Planejar(new[] { Linha(id, null) }, new[] { id, guia }, Array.Empty<ColunaTabelaDto>(), true);

        Assert.Empty(coluna.Lote);
        Assert.Contains(esperado, Assert.Single(Assert.Single(coluna.Recusados).Motivos));
        Assert.Empty(tabela.Lote);
        var recusada = Assert.Single(tabela.Recusados);
        Assert.Equal("dbo.Inteira (tabela nova)", recusada.Item);
        Assert.Contains(esperado, Assert.Single(recusada.Motivos));
    }

    [Fact]
    public void Observacao_MostraORecursoEOLado_MesmoEmColunaIgual()
    {
        var comum = Numero("Taxa");
        var doTipo = comum with { Recursos = new[] { "é de um tipo criado pelo usuário" } };

        Assert.True(ScriptColuna.Iguais(doTipo, doTipo));
        Assert.Equal("na origem e no destino: é de um tipo criado pelo usuário", ScriptColuna.Observacao(doTipo, doTipo));
        Assert.Equal("na origem: é de um tipo criado pelo usuário", ScriptColuna.Observacao(doTipo, comum));
        Assert.Equal("no destino: é de um tipo criado pelo usuário", ScriptColuna.Observacao(null, doTipo));
    }

    [Fact]
    public void ColunaNova_AvisaOQueNaoVai_AlterColumnNao()
    {
        Assert.Contains(Aplicar(Texto(), null).Avisos, x => x.StartsWith("Coluna e tabela novas saem sem"));
        Assert.DoesNotContain(Aplicar(Texto(tamanho: 80), Texto(tamanho: 50)).Avisos, x => x.StartsWith("Coluna e tabela novas"));
    }

    [Fact]
    public void TipoQueNaoAceitaCollate_RecusaSoQuandoEOLadoCopiado()
    {
        var sysname = Texto(tamanho: 128) with { TipoDado = "sysname", MaxLength = null, SemCollate = true };

        Assert.Contains("sysname", Assert.Single(Assert.Single(Aplicar(sysname, null).Recusados).Motivos));
        Assert.Empty(Aplicar(Texto(), sysname).Recusados);
    }

    [Fact]
    public void IdentitySoDeUmLado_Recusa()
    {
        var plano = Aplicar(Numero() with { IsIdentity = true }, Numero());

        Assert.Empty(plano.Lote);
        Assert.Contains("IDENTITY", Assert.Single(Assert.Single(plano.Recusados).Motivos));
    }

    [Fact]
    public void NomesQueSoDiferemEmMaiusculas_SaoMarcados_ENenhumaColunaSai()
    {
        var marcadas = ScriptColuna.MarcarRepetidas(new[] { Texto("Nome"), Texto("NOME"), Numero() });

        Assert.Equal(3, marcadas.Count);
        Assert.Equal(new[] { true, true, false }, marcadas.Select(c => c.Recursos.Count > 0));
    }

    [Fact]
    public void PontoNoNome_NaoFazAlterarATabelaErrada()
    {
        var copiada = Texto("b.c", "a", tamanho: 80);
        var deOutraTabela = Texto("c", "a.b", tamanho: 50);

        var plano = Aplicar(copiada, deOutraTabela);

        Assert.Empty(plano.Lote);
        Assert.Contains("não distingue", Assert.Single(Assert.Single(plano.Recusados).Motivos));
    }

    [Fact]
    public void DatetimeComCasas_MantemAsCasas()
    {
        var copiada = Numero("Hora") with { TipoDado = "datetime2", Escala = 3, Nulavel = true };

        var plano = Aplicar(copiada, copiada with { Nulavel = false });

        Assert.Equal("ALTER TABLE [dbo].[T] ALTER COLUMN [Hora] [datetime2](3) NULL;", plano.Lote);
        Assert.False(ScriptColuna.Iguais(copiada, copiada with { Escala = 7 }));
    }

    [Fact]
    public void DataNotNullNova_PreencheComGetDate_EAvisa()
    {
        var plano = Aplicar(Numero("Data") with { TipoDado = "datetime" }, null);

        Assert.Equal("ALTER TABLE [dbo].[T] ADD [Data] [datetime] NOT NULL DEFAULT GETDATE() WITH VALUES;", plano.Lote);
        Assert.Contains(plano.Avisos, x => x.Contains("GETDATE()"));
        Assert.DoesNotContain(Aplicar(Numero(), null).Avisos, x => x.Contains("GETDATE()"));
    }

    [Fact]
    public void NomeDeCollationInvalido_Recusa()
    {
        var plano = Aplicar(Texto(collation: "X; DROP TABLE dbo.T;--"), null);

        Assert.Empty(plano.Lote);
        Assert.Contains("collation", Assert.Single(Assert.Single(plano.Recusados).Motivos));
    }

    [Fact]
    public void UmAplicavelEUmRecusado_OLoteSoTemOAplicavel()
    {
        var boa = Texto("A");
        var protegida = Texto("B") with { Mascara = true };

        var plano = ScriptColuna.Planejar(new[] { Linha(boa, null), Linha(protegida, null) },
            new[] { boa, protegida }, new[] { Numero("Chave") }, true);

        Assert.Contains("[A]", plano.Lote);
        Assert.DoesNotContain("[B]", plano.Lote);
        Assert.Equal("dbo.T.B", Assert.Single(plano.Recusados).Item);
    }

    [Fact]
    public void ColunaSoDoLadoAlterado_EContadaSemComando()
    {
        var plano = Aplicar(null, Numero());

        Assert.Equal(1, plano.SoNoAlvo);
        Assert.Empty(plano.Lote);
        Assert.Empty(plano.Recusados);
    }

    [Fact]
    public void DefinicaoMudada_EmQualquerLado_ErroESemLote()
    {
        var copiada = Texto(tamanho: 80);
        var alterada = Texto(tamanho: 50);
        var linhas = new[] { Linha(copiada, alterada) };

        foreach (var (fonte, alvo) in new (ColunaTabelaDto?, ColunaTabelaDto?)[]
        {
            (copiada with { MaxLength = 100 }, alterada),
            (copiada, alterada with { MaxLength = 95 }),
            (copiada with { Collation = "Latin1_General_BIN2" }, alterada),
            (copiada, alterada with { Collation = "Latin1_General_BIN2" }),
            (copiada, null)
        })
        {
            var erro = Assert.Throws<InvalidOperationException>(
                () => ScriptColuna.Planejar(linhas, Lista(fonte), Lista(alvo), true));
            Assert.Equal(ScriptColuna.ColunasMudaram, erro.Message);
        }
    }

    [Fact]
    public void LerColuna_TrazTamanhoCasasCollationEProtecoes()
    {
        var linha = new Dictionary<string, object?>
        {
            ["esquema_"] = "dbo", ["tabela_"] = "T", ["name"] = "C", ["column_id"] = 3, ["tipo_"] = "nvarchar",
            ["max_length"] = (short)40, ["precision"] = (byte)0, ["scale"] = (byte)0, ["is_nullable"] = true,
            ["is_identity"] = false, ["collation_name"] = "Latin1_General_BIN2", ["is_sparse"] = true,
            ["tipo_do_usuario_"] = false
        };

        var texto = Modulo_Comparador.LerColuna(linha, mascara: true);
        linha["tipo_"] = "datetime2";
        linha["scale"] = (byte)3;
        var hora = Modulo_Comparador.LerColuna(linha, mascara: false);
        linha["tipo_"] = "Apelido";
        linha["tipo_do_usuario_"] = true;
        linha["is_sparse"] = false;

        Assert.Equal("nvarchar(20) COLLATE Latin1_General_BIN2 NULL MASKED SPARSE", texto.Resumo);
        Assert.False(texto.SemCollate);
        Assert.Equal((byte)3, hora.Escala);
        var doUsuario = Modulo_Comparador.LerColuna(linha, mascara: false);
        Assert.False(doUsuario.SemCollate);
        Assert.Single(ScriptColuna.Motivos(doUsuario, null));
        linha["tipo_"] = "sysname";
        linha["tipo_do_usuario_"] = false;
        Assert.True(Modulo_Comparador.LerColuna(linha, mascara: false).SemCollate);
    }

    private static ColunaTabelaDto Vetor(int? dimensoes, bool float16 = false, bool nulavel = true) => new()
    {
        Esquema = "dbo",
        Tabela = "T",
        NomeColuna = "Embedding",
        Posicao = 2,
        TipoDado = "vector",
        Dimensoes = dimensoes,
        VetorFloat16 = float16,
        Nulavel = nulavel
    };

    [Theory]
    [InlineData(4, false)]
    [InlineData(3, true)]
    public void Vector_DimensaoOuTipoBaseDiferente_EDiferenteERecusado(int dimensoes, bool float16)
    {
        var fonte = Vetor(dimensoes, float16);
        var alvo = Vetor(3);

        var plano = Aplicar(fonte, alvo);

        Assert.False(ScriptColuna.Iguais(fonte, alvo));
        Assert.Empty(plano.Lote);
        Assert.Contains(Assert.Single(plano.Recusados).Motivos, m => m.Contains("vector"));
    }

    [Fact]
    public void Vector_Igual_NaoGeraComando()
    {
        var plano = Aplicar(Vetor(3), Vetor(3));

        Assert.Empty(plano.Lote);
        Assert.Empty(plano.Recusados);
    }

    [Theory]
    [InlineData(false, "[vector](3) NULL")]
    [InlineData(true, "[vector](3, float16) NULL")]
    public void Vector_ColunaETabelaNovas_LevamADimensao(bool float16, string esperado)
    {
        Assert.Contains(esperado, Aplicar(Vetor(3, float16), null).Lote);
        Assert.Contains(esperado, ScriptColuna.Planejar(
            new[] { Linha(Vetor(3, float16), null) }, new[] { Vetor(3, float16) }, Array.Empty<ColunaTabelaDto>(), true).Lote);
    }

    [Fact]
    public void Vector_SemADimensaoLida_NuncaECriado()
    {
        var plano = Aplicar(Vetor(null), null);

        Assert.Empty(plano.Lote);
        Assert.Single(plano.Recusados);
    }

    [Fact]
    public void Vector_LidoDeSysColumns_EOServidorSemAColunaNaoQuebra()
    {
        var linha = new Dictionary<string, object?>
        {
            ["esquema_"] = "dbo", ["tabela_"] = "T", ["name"] = "Embedding", ["tipo_"] = "vector",
            ["column_id"] = 2, ["is_nullable"] = true, ["is_identity"] = false
        };
        Assert.Null(Modulo_Comparador.LerColuna(linha, false).Dimensoes);

        linha["vector_dimensions"] = 3;
        linha["vector_base_type"] = (byte)1;
        var lida = Modulo_Comparador.LerColuna(linha, false);

        Assert.Equal(3, lida.Dimensoes);
        Assert.StartsWith("vector(3, float16)", lida.Resumo);
    }
}
