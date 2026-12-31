using FerramentasDBA.Classes.Infraestrutura;
using Xunit;

namespace FerramentasDBA.Classes.Tests;

public class ResumoComparacaoTests
{
    [Theory]
    [InlineData(10, 0, 0, 0, "Tudo igual!")]
    [InlineData(10, 0, 0, 1, "Estrutura igual, 1 observação(ões)")]
    [InlineData(10, 0, 0, 3, "Estrutura igual, 3 observação(ões)")]
    [InlineData(10, 2, 1, 4, "3 diferença(s) em 10 colunas")]
    [InlineData(0, 0, 0, 0, "Nenhum(a) colunas encontrado(a).")]
    public void Titulo_SoDizTudoIgualSemDiferencaNemObservacao(
        int total, int diferentes, int ausentes, int observacoes, string esperado) =>
        Assert.Equal(esperado, ResumoComparacao.Titulo(total, diferentes, ausentes, "colunas", observacoes));

    /// <summary>A observação de um recurso, sem collation diferente, também impede o "Tudo igual!".</summary>
    [Fact]
    public void Titulo_ContaObservacaoQueNaoEDeCollation()
    {
        var comum = new FerramentasDBA.Classes.Models.ColunaTabelaDto { TipoDado = "uniqueidentifier" };
        var observacao = ScriptColuna.Observacao(comum with { Recursos = new[] { "é ROWGUIDCOL" } }, comum);

        Assert.NotEmpty(observacao);
        Assert.NotEqual(ResumoComparacao.TudoIgual,
            ResumoComparacao.Titulo(1, 0, 0, "colunas", observacao.Length > 0 ? 1 : 0));
    }
}
