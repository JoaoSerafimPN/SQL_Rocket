using FerramentasDBA.Classes.Infraestrutura;
using FerramentasDBA.Classes.Models;
using FerramentasDBA.Classes.Modulos;
using Xunit;

namespace FerramentasDBA.Classes.Tests;

public class ComparadorIndicesTests
{
    private static DefinicaoIndice Indice(string nome = "IX_A", string tabela = "Cmp") => new()
    {
        Esquema = "dbo",
        Tabela = tabela,
        Nome = nome,
        Tipo = "NONCLUSTERED",
        Colunas = new ColunaIndiceDto[] { new() { Nome = "Cod" } },
        Compressao = "NONE",
        Filegroup = "PRIMARY"
    };

    private static ComparacaoIndiceDto Linha(DefinicaoIndice? origem, DefinicaoIndice? destino) =>
        new() { DefinicaoOrigem = origem, DefinicaoDestino = destino };

    private static AplicacaoComparadorDto Planejar(
        ComparacaoIndiceDto[] linhas, DefinicaoIndice[] origem, DefinicaoIndice[] destino,
        bool origemParaDestino = true, int fillFactor = 0, string local = "PRIMARY",
        bool particionada = false, string compressao = "NONE") =>
        Modulo_Comparador.PlanejarIndices(linhas, origem, destino, fillFactor, new[] { "PRIMARY", "FG2" },
            new[] { ("dbo", "Cmp", local, particionada, (string?)compressao) }, origemParaDestino);

    [Fact]
    public void Diferente_ExcluiERecriaNoLadoAlterado_NosDoisSentidos()
    {
        var a = Indice() with { Filtro = "([Cod]>(10))" };
        var b = Indice() with { Filtro = "([Cod]>(20))" };

        var ida = Planejar(new[] { Linha(a, b) }, new[] { a }, new[] { b });
        var volta = Planejar(new[] { Linha(a, b) }, new[] { a }, new[] { b }, origemParaDestino: false);

        Assert.Equal(ScriptIndice.MontarExclusao(b) + "\n" + ScriptIndice.MontarRecriacao(a), ida.Lote);
        Assert.Equal(ScriptIndice.MontarExclusao(a) + "\n" + ScriptIndice.MontarRecriacao(b), volta.Lote);
        Assert.Equal(new[] { "dbo.Cmp / IX_A" }, ida.Aplicaveis);
    }

    [Fact]
    public void Recusado_NaoEntraNoLote_EOAplicavelContinua()
    {
        var a = Indice("IX_A") with { FillFactor = 80 };
        var atualA = Indice("IX_A");
        var d = Indice("IX_Desc") with { FillFactor = 80 };
        var atualD = Indice("IX_Desc") with { TemDescricao = true };

        var plano = Planejar(new[] { Linha(a, atualA), Linha(d, atualD) }, new[] { a, d }, new[] { atualA, atualD });

        Assert.DoesNotContain("IX_Desc", plano.Lote);
        Assert.Contains("IX_A", plano.Lote);
        Assert.Equal("dbo.Cmp / IX_Desc", Assert.Single(plano.Recusados).Item);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ChaveSequencial_EmServidorSemAOpcao_RecusaSoEsseIndice_NosDoisSentidos(bool origemParaDestino)
    {
        var comOpcao = Indice("IX_Seq") with { OtimizarChaveSequencial = true };
        var comum = Indice("IX_A") with { FillFactor = 80 };
        var fontes = new[] { comOpcao, comum };
        var linhas = origemParaDestino
            ? new[] { Linha(comOpcao, null), Linha(comum, null) }
            : new[] { Linha(null, comOpcao), Linha(null, comum) };
        var nenhum = Array.Empty<DefinicaoIndice>();

        AplicacaoComparadorDto Plano(bool aceita) => Modulo_Comparador.PlanejarIndices(
            linhas, origemParaDestino ? fontes : nenhum, origemParaDestino ? nenhum : fontes, 0, new[] { "PRIMARY" },
            new[] { ("dbo", "Cmp", "PRIMARY", false, (string?)"NONE") }, origemParaDestino, aceita);

        var semOpcao = Plano(false);
        Assert.Equal(ScriptIndice.MontarRecriacao(comum), semOpcao.Lote);
        var recusado = Assert.Single(semOpcao.Recusados);
        Assert.Equal("dbo.Cmp / IX_Seq", recusado.Item);
        Assert.Contains("OPTIMIZE_FOR_SEQUENTIAL_KEY", recusado.Motivos.Single());

        var comSuporte = Plano(true);
        Assert.Empty(comSuporte.Recusados);
        Assert.Contains("OPTIMIZE_FOR_SEQUENTIAL_KEY = ON", comSuporte.Lote);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AmostraFixaDesconhecida_AvisaNaPergunta_EContinuaAplicavel(bool noAlterado)
    {
        var a = Indice() with { FillFactor = 80, AmostraFixaDesconhecida = !noAlterado };
        var b = Indice() with { AmostraFixaDesconhecida = noAlterado };

        var plano = Planejar(new[] { Linha(a, b) }, new[] { a }, new[] { b });

        Assert.Empty(plano.Recusados);
        Assert.NotEmpty(plano.Lote);
        Assert.Contains("dbo.Cmp / IX_A", Assert.Single(plano.Avisos));
    }

    [Fact]
    public void SoNoLadoAlterado_EhContadoESemComando()
    {
        var b = Indice();

        var plano = Planejar(new[] { Linha(null, b) }, Array.Empty<DefinicaoIndice>(), new[] { b });

        Assert.Equal(1, plano.SoNoAlvo);
        Assert.Empty(plano.Lote);
        Assert.Empty(plano.Aplicaveis);
    }

    [Fact]
    public void ChavePrimariaComOMesmoNomeNoAlvo_NuncaEhExcluida()
    {
        var a = Indice();
        var chave = Indice() with { ChavePrimaria = true, Unico = true };

        var plano = Planejar(new[] { Linha(a, null) }, new[] { a }, new[] { chave });

        Assert.Empty(plano.Lote);
        Assert.Contains("mesmo nome", Assert.Single(plano.Recusados).Motivos.Single());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void MudouDesdeAComparacao_EmQualquerLado_NaoMontaNada(bool mudouNaFonte)
    {
        var a = Indice() with { FillFactor = 80 };
        var b = Indice();
        var depois = (mudouNaFonte ? a : b) with { TemDescricao = true };

        var erro = Assert.Throws<InvalidOperationException>(() => Planejar(
            new[] { Linha(a, b) }, new[] { mudouNaFonte ? depois : a }, new[] { mudouNaFonte ? b : depois }));

        Assert.Equal(Modulo_Comparador.IndicesMudaram, erro.Message);
    }

    [Fact]
    public void ApagadoDesdeAComparacao_NaoMontaNada()
    {
        var a = Indice() with { FillFactor = 80 };

        Assert.Throws<InvalidOperationException>(() =>
            Planejar(new[] { Linha(a, Indice()) }, new[] { a }, Array.Empty<DefinicaoIndice>()));
    }

    [Fact]
    public void FillFactorZero_UsaOPadraoDoServidorAlterado()
    {
        var a = Indice();

        var plano = Planejar(new[] { Linha(a, null) }, new[] { a }, Array.Empty<DefinicaoIndice>(), fillFactor: 80);

        Assert.Contains("FILLFACTOR = 100", plano.Lote);
    }

    [Fact]
    public void ClusteredNoutroFilegroup_Avisa()
    {
        var a = Indice() with { Tipo = "CLUSTERED", Filegroup = "FG2" };

        var plano = Planejar(new[] { Linha(a, null) }, new[] { a }, Array.Empty<DefinicaoIndice>());

        Assert.Contains("move a tabela inteira", Assert.Single(plano.Avisos));
        Assert.Empty(Planejar(new[] { Linha(a, null) }, new[] { a }, Array.Empty<DefinicaoIndice>(), local: "FG2").Avisos);
    }

    [Theory]
    [InlineData("CLUSTERED", "PAGE", true)]
    [InlineData("CLUSTERED", "NONE", false)]
    [InlineData("NONCLUSTERED", "PAGE", false)]
    public void SemCompressaoSoEhEscritaNoClusteredDeTabelaComprimida(string tipo, string compressao, bool escreve)
    {
        var a = Indice() with { Tipo = tipo };

        var plano = Planejar(new[] { Linha(a, null) }, new[] { a }, Array.Empty<DefinicaoIndice>(), compressao: compressao);

        Assert.Equal(
            escreve ? ScriptIndice.MontarRecriacao(a).Replace("\nON ", "\nWITH (DATA_COMPRESSION = NONE)\nON ") : ScriptIndice.MontarRecriacao(a),
            plano.Lote);
    }

    [Fact]
    public void ClusteredEmTabelaParticionada_EhRecusado()
    {
        var a = Indice() with { Tipo = "CLUSTERED" };
        var comum = Indice("IX_B");

        var plano = Planejar(new[] { Linha(a, null), Linha(comum, null) }, new[] { a, comum }, Array.Empty<DefinicaoIndice>(),
            particionada: true);

        Assert.Equal(ScriptIndice.MontarRecriacao(comum), plano.Lote);
        var recusado = Assert.Single(plano.Recusados);
        Assert.Equal("dbo.Cmp / IX_A", recusado.Item);
        Assert.Contains("particionada", Assert.Single(recusado.Motivos));
        Assert.Empty(plano.Avisos);
    }

    [Theory]
    [InlineData("NONCLUSTERED COLUMNSTORE", false, false)]
    [InlineData("NONCLUSTERED", true, false)]
    [InlineData("NONCLUSTERED", false, true)]
    public void IndiceComparavel_DeixaDeFora(string tipo, bool restricao, bool hipotetico) =>
        Assert.False(Modulo_Comparador.IndiceComparavel(
            Indice() with { Tipo = tipo, RestricaoUnica = restricao, Hipotetico = hipotetico }));

    [Theory]
    // Sem clustered na tabela (heap) e com clustered (recriado): tirar, mudar e passar a comprimir.
    [InlineData("PAGE", "NONE", false, "tira a compressão", "PAGE → NONE")]
    [InlineData("PAGE", "NONE", true, "tira a compressão", "PAGE → NONE")]
    [InlineData("PAGE", "ROW", false, "muda a compressão", "PAGE → ROW")]
    [InlineData("ROW", "PAGE", true, "muda a compressão", "ROW → PAGE")]
    [InlineData("NONE", "PAGE", false, "muda a compressão", "NONE → PAGE")]
    [InlineData("NONE", "ROW", true, "muda a compressão", "NONE → ROW")]
    public void ClusteredQueMudaACompressaoDaTabela_Avisa(
        string antes, string depois, bool jaTemClustered, string texto, string mudanca)
    {
        var a = Indice() with { Tipo = "CLUSTERED", Compressao = depois };
        var atual = jaTemClustered ? a with { Compressao = antes } : null;
        var noAlvo = atual is null ? Array.Empty<DefinicaoIndice>() : new[] { atual };

        var plano = Planejar(new[] { Linha(a, atual) }, new[] { a }, noAlvo, compressao: antes);

        var aviso = Assert.Single(plano.Avisos);
        Assert.Contains(texto, aviso);
        Assert.Contains($"dbo.Cmp / IX_A ({mudanca})", aviso);
    }

    [Theory]
    [InlineData("CLUSTERED", "PAGE", "PAGE")]
    [InlineData("CLUSTERED", "NONE", "NONE")]
    [InlineData("NONCLUSTERED", "PAGE", "NONE")]
    public void SemMudarACompressaoDaTabela_NaoAvisa(string tipo, string antes, string depois)
    {
        var a = Indice() with { Tipo = tipo, Compressao = depois };

        var plano = Planejar(new[] { Linha(a, null) }, new[] { a }, Array.Empty<DefinicaoIndice>(), compressao: antes);

        Assert.Empty(plano.Avisos);
    }

    [Fact]
    public void ClusteredRecusado_NaoAvisaDeCompressao()
    {
        var a = Indice() with { Tipo = "CLUSTERED", TemDescricao = true };

        var plano = Planejar(new[] { Linha(a, null) }, new[] { a }, Array.Empty<DefinicaoIndice>(), compressao: "PAGE");

        Assert.Single(plano.Recusados);
        Assert.Empty(plano.Avisos);
    }

    [Fact]
    public void VariasTabelas_OAvisoDeCompressaoEUmSo_VemPrimeiro_EContaAsQueNaoCabem()
    {
        var indices = Enumerable.Range(1, 8)
            .Select(n => Indice(tabela: $"T{n}") with { Tipo = "CLUSTERED", Filegroup = "FG2" }).ToArray();

        var plano = Modulo_Comparador.PlanejarIndices(
            indices.Select(i => Linha(i, null)).ToArray(), indices, Array.Empty<DefinicaoIndice>(), 0,
            new[] { "PRIMARY", "FG2" },
            indices.Select(i => ("dbo", i.Tabela, "PRIMARY", false, (string?)"PAGE")).ToArray(), origemParaDestino: true);

        Assert.StartsWith("Aplicar o clustered tira a compressão da tabela inteira", plano.Avisos[0]);
        Assert.Contains("em 8 tabela(s)", plano.Avisos[0]);
        Assert.EndsWith("e mais 3.", plano.Avisos[0]);
        Assert.Equal(9, plano.Avisos.Count);
    }

    [Theory]
    [InlineData("L", "L", true)]
    [InlineData("L", "M", false)]
    public void SoEIgualAoConfirmadoComOMesmoLoteEOsMesmosAvisos(string lote, string aviso, bool igual)
    {
        static AplicacaoComparadorDto Plano(string l, string a) => new() { Lote = l, Avisos = new[] { a } };

        Assert.Equal(igual, Modulo_Comparador.IgualAoConfirmado(Plano("L", "L"), Plano(lote, aviso)));
    }
}
