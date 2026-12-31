using FerramentasDBA.Classes.Consulta;
using Xunit;

namespace FerramentasDBA.Classes.Tests;

public class ConsultaErrosTests
{
    [Theory]
    [InlineData("Invalid column name 'Nomee'.")]
    [InlineData("Nome de coluna 'Nomee' inválido.")]
    public void ComoArrumar_FuncionaEmQualquerIdiomaESugereONome(string mensagem)
    {
        var dica = ExplicadorErroSql.ComoArrumar(207, mensagem, new[] { "Nome" });

        Assert.Contains("\"Nomee\"", dica);
        Assert.Contains("Você quis dizer: Nome?", dica);
    }

    [Fact]
    public void ComoArrumar_ErroDesconhecidoNaoInventaOrientacao()
    {
        Assert.Null(ExplicadorErroSql.ComoArrumar(99999, "Qualquer coisa"));
    }

    [Theory]
    [InlineData("Pedidoo", "dbo.Pedido")]
    [InlineData("dbo.Pdido", "dbo.Pedido")]
    [InlineData("[dbo].[pedidos]", "dbo.Pedido")]
    [InlineData("Cliente", "dbo.Clientes")]
    public void Parecidos_AchaONomeQuaseCerto(string digitado, string esperado)
    {
        var existentes = new[] { "dbo.Produto", "dbo.Pedido", "dbo.Clientes", "dbo.Nota" };

        Assert.Equal(esperado, ExplicadorErroSql.Parecidos(digitado, existentes)[0]);
    }

    [Fact]
    public void Parecidos_NaoSugereNomeSemRelacao()
    {
        Assert.Empty(ExplicadorErroSql.Parecidos("Fornecedor", new[] { "dbo.Pedido", "dbo.Id", "dbo.Nota" }));
    }
}
