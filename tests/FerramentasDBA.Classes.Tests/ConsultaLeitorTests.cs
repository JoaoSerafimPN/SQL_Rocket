using FerramentasDBA.Classes.Consulta;
using Xunit;

namespace FerramentasDBA.Classes.Tests;

public class ConsultaLeitorTests
{
    [Fact]
    public void SepararLotes_SeparaNoGoEGuardaALinhaInicial()
    {
        var lotes = LeitorTSql.SepararLotes("SELECT 1\r\nGO\r\nSELECT 2\r\ngo -- fim\r\nSELECT 3");

        Assert.Equal(3, lotes.Count);
        Assert.Contains("SELECT 2", lotes[1].Texto);
        Assert.Equal(1, lotes[0].LinhaInicial);
        // O lote começa logo depois do GO, ainda na linha 2: é assim que a
        // linha de um erro (relativa ao lote) volta a ser a linha do script.
        Assert.Equal(2, lotes[1].LinhaInicial);
        Assert.Equal(4, lotes[2].LinhaInicial);
    }

    [Theory]
    [InlineData("SELECT 'a\nGO\nb'")]
    [InlineData("/* x\nGO\n*/ SELECT 1")]
    [InlineData("SELECT 1 AS [a\nGO\nb]")]
    [InlineData("SELECT 1 AS go")]
    [InlineData("SELECT 1\nGO SELECT 2")]
    public void SepararLotes_NaoSeparaQuandoOGoNaoEhSeparador(string script)
    {
        Assert.Single(LeitorTSql.SepararLotes(script));
    }

    [Fact]
    public void SepararLotes_RespeitaORepetidorEIgnoraLotesVazios()
    {
        var lotes = LeitorTSql.SepararLotes("GO\nINSERT INTO dbo.T (A) VALUES (1)\nGO 5\n-- só comentário\nGO\n");

        Assert.Single(lotes);
        Assert.Equal(5, lotes[0].Repeticoes);
        Assert.Throws<InvalidOperationException>(() => LeitorTSql.SepararLotes("SELECT 1\nGO 99999999"));
    }

    [Fact]
    public void LerTokens_EntendeAspasDobradasEComentarioAninhado()
    {
        var tokens = LeitorTSql.LerTokens("SELECT N'it''s', [a]]b] /* a /* b */ c */ FROM t -- x");

        Assert.Contains(tokens, t => t.Tipo == TipoTokenSql.Texto && t.Valor == "N'it''s'");
        Assert.Contains(tokens, t => t.Tipo == TipoTokenSql.IdentificadorDelimitado && t.Valor == "[a]]b]");
        Assert.Contains(tokens, t => t.Tipo == TipoTokenSql.Comentario && t.Valor == "/* a /* b */ c */");
        Assert.Equal(2, tokens.Count(t => t.Tipo == TipoTokenSql.Comentario));
    }

    [Theory]
    [InlineData("'aberto")]
    [InlineData("[aberto")]
    [InlineData("/* aberto")]
    [InlineData("N")]
    [InlineData("@")]
    [InlineData("-")]
    [InlineData("")]
    public void LerTokens_ScriptIncompletoNaoFalha(string script)
    {
        // O editor analisa enquanto o usuário digita: texto pela metade é o normal.
        Assert.Equal(script, string.Concat(LeitorTSql.LerTokens(script).Select(t => t.Valor)));
        Assert.NotNull(AnalisadorBoasPraticas.Analisar(script));
    }

    [Fact]
    public void PalavrasChaveEmMaiusculas_NaoMexeEmTextoNomeNemComentario()
    {
        Assert.Equal(
            "SELECT nome, [select], 'from' FROM dbo.order WHERE x IS NULL -- select",
            LeitorTSql.PalavrasChaveEmMaiusculas(
                "select nome, [select], 'from' from dbo.order where x is null -- select"));
    }
}
