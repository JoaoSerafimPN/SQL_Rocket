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
        bool particionada = false, bool comprimida = false) =>
        Modulo_Comparador.PlanejarIndices(linhas, origem, destino, fillFactor, new[] { "PRIMARY", "FG2" },
            new[] { ("dbo", "Cmp", local, particionada, comprimida) }, origemParaDestino);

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
    [InlineData("CLUSTERED", true, true)]
    [InlineData("CLUSTERED", false, false)]
    [InlineData("NONCLUSTERED", true, false)]
    public void SemCompressaoSoEhEscritaNoClusteredDeTabelaComprimida(string tipo, bool comprimida, bool escreve)
    {
        var a = Indice() with { Tipo = tipo };

        var plano = Planejar(new[] { Linha(a, null) }, new[] { a }, Array.Empty<DefinicaoIndice>(), comprimida: comprimida);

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
}
