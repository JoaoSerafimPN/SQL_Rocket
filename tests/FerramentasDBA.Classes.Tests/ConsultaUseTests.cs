using FerramentasDBA.Classes.Consulta;
using Xunit;

namespace FerramentasDBA.Classes.Tests;

public class ConsultaUseTests
{
    [Theory]
    [InlineData(911, "USE Vendsa")]
    [InlineData(916, "use [Vendas]; DELETE FROM dbo.T")]
    [InlineData(40508, "USE Vendas")]
    [InlineData(911, "IF 1 = 1\nUSE Vendsa")]
    public void UseFalhou_ParaOScript(int erro, string lote)
    {
        Assert.True(SessaoConsulta.UseFalhou(erro, lote));
    }

    [Theory]
    [InlineData(208, "USE Vendas; SELECT Id FROM dbo.NaoExiste")]
    [InlineData(911, "BACKUP DATABASE Vendsa TO DISK = 'v.bak'")]
    [InlineData(916, "SELECT Id FROM Outro.dbo.T")]
    [InlineData(911, "SELECT 'USE Vendas' -- USE Vendas")]
    public void UseFalhou_OutroErroOuSemUse_NaoPara(int erro, string lote)
    {
        Assert.False(SessaoConsulta.UseFalhou(erro, lote));
    }

    // Roda o script sem servidor: o lote que contém "Errado" devolve o erro.
    private static (int? Erro, List<string> Executados) Rodar(string script, int erro)
    {
        var executados = new List<string>();
        var parou = SessaoConsulta.PercorrerLotes(LeitorTSql.SepararLotes(script), lote =>
        {
            executados.Add(lote.Texto.Trim());
            return lote.Texto.Contains("Errado") ? new[] { erro } : Array.Empty<int>();
        });
        return (parou, executados);
    }

    [Theory]
    [InlineData(911)]
    [InlineData(916)]
    [InlineData(40508)]
    public void PercorrerLotes_UseFalho_NaoRodaOsSeguintes(int erro)
    {
        var (parou, executados) = Rodar("SELECT 1\nGO\nUSE Errado\nGO\nDELETE FROM dbo.T\nGO\nTRUNCATE TABLE dbo.T", erro);

        Assert.Equal(erro, parou);
        Assert.Equal(new[] { "SELECT 1", "USE Errado" }, executados);
    }

    [Fact]
    public void PercorrerLotes_UseFalhoComGoN_NaoRepete()
    {
        var (parou, executados) = Rodar("USE Errado\nGO 3\nDELETE FROM dbo.T\nGO 2", 911);

        Assert.Equal(911, parou);
        Assert.Equal(new[] { "USE Errado" }, executados);
    }

    [Fact]
    public void PercorrerLotes_ErroComum_SegueComoNoSsms()
    {
        var (parou, executados) = Rodar("SELECT Errado\nGO 2\nSELECT 2", 208);

        Assert.Null(parou);
        Assert.Equal(new[] { "SELECT Errado", "SELECT Errado", "SELECT 2" }, executados);
    }

    [Fact]
    public void ComoArrumar_UseNoAzure_MandaEscolherOBancoNaLista()
    {
        Assert.Contains("lista Banco", ExplicadorErroSql.ComoArrumar(40508, "USE statement is not supported."));
    }
}
