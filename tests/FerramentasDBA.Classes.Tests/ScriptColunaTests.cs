using FerramentasDBA.Classes.Infraestrutura;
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
}
