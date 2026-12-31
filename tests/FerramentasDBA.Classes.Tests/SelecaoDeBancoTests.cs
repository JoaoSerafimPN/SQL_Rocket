using FerramentasDBA.Classes.Infraestrutura;
using Xunit;

namespace FerramentasDBA.Classes.Tests;

public class SelecaoDeBancoTests
{
    [Fact]
    public void AposAtualizar_MantemOBancoQueAindaExiste() =>
        Assert.Equal("Vendas", SelecaoDeBanco.AposAtualizar("Vendas", new[] { "master", "Vendas" }));

    [Theory]
    [InlineData("Vendas")]
    [InlineData(null)]
    public void AposAtualizar_NuncaEscolheOutroBanco(string? escolhido) =>
        Assert.Null(SelecaoDeBanco.AposAtualizar(escolhido, new[] { "master", "Estoque" }));
}
