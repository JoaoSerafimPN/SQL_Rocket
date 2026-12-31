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
        Assert.True(SessaoConsulta.UseFalhou(erro, lote, "master"));
    }

    [Theory]
    [InlineData(208, "USE Vendas; SELECT Id FROM dbo.NaoExiste")]
    [InlineData(911, "BACKUP DATABASE Vendsa TO DISK = 'v.bak'")]
    [InlineData(916, "SELECT Id FROM Outro.dbo.T")]
    [InlineData(911, "SELECT 'USE Vendas' -- USE Vendas")]
    public void UseFalhou_OutroErroOuSemUse_NaoPara(int erro, string lote)
    {
        Assert.False(SessaoConsulta.UseFalhou(erro, lote, "Vendas"));
    }

    [Theory]
    [InlineData(942, "USE Vendas")]
    [InlineData(927, "USE Vendas")]
    [InlineData(102, "USE Vendas\nSELECT * FROM")]
    [InlineData(924, "USE [Vendas 2]")]
    [InlineData(976, "USE A; USE Vendas")]
    public void UseFalhou_QualquerErroSemTrocaDeBanco_Para(int erro, string lote)
    {
        Assert.True(SessaoConsulta.UseFalhou(erro, lote, "Teste"));
    }

    [Theory]
    [InlineData("USE Vendas; SELECT Id FROM dbo.NaoExiste", "Vendas")]
    [InlineData("use [vendas]; SELECT Id FROM dbo.NaoExiste", "Vendas")]
    [InlineData("USE \"VENDAS\"; SELECT Id FROM dbo.NaoExiste", "Vendas")]
    [InlineData("USE [a]]b]; SELECT Id FROM dbo.NaoExiste", "a]b")]
    [InlineData("USE A; USE B; SELECT Id FROM dbo.NaoExiste", "B")]
    [InlineData("SELECT Id FROM dbo.NaoExiste OPTION (USE HINT('DISABLE_OPTIMIZER_ROWGOAL'))", "Teste")]
    [InlineData("SELECT Id FROM dbo.NaoExiste OPTION (USE PLAN N'x')", "Teste")]
    [InlineData("SELECT Id FROM dbo.NaoExiste", "Teste")]
    public void UseFalhou_BancoTrocadoOuSemUse_Segue(string lote, string bancoAtual)
    {
        Assert.False(SessaoConsulta.UseFalhou(208, lote, bancoAtual));
    }

    [Fact]
    public void UseFalhou_UseHintComErro911_NaoPara()
    {
        Assert.False(SessaoConsulta.UseFalhou(911, "BACKUP DATABASE X TO DISK = 'x' OPTION (USE HINT('a'))", "Teste"));
    }

    // Roda o script sem servidor: o lote que contém "Errado" devolve o erro.
    private static (int? Erro, List<string> Executados) Rodar(string script, int erro)
    {
        var executados = new List<string>();
        var parou = SessaoConsulta.PercorrerLotes(LeitorTSql.SepararLotes(script), lote =>
        {
            executados.Add(lote.Texto.Trim());
            return lote.Texto.Contains("Errado") ? new[] { erro } : Array.Empty<int>();
        }, () => "Teste");
        return (parou, executados);
    }

    [Theory]
    [InlineData(911)]
    [InlineData(916)]
    [InlineData(40508)]
    [InlineData(942)]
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

    [Theory]
    [InlineData("SET SHOWPLAN_XML OFF\nGO\nDELETE FROM dbo.T")]
    [InlineData("set showplan_xml on")]
    [InlineData("SELECT 1\nGO\nSET /* x */ SHOWPLAN_XML OFF")]
    [InlineData("SET SHOWPLAN_ALL OFF\nGO\nDELETE FROM dbo.T")]
    [InlineData("set showplan_text off")]
    public void PlanoEstimado_ScriptComShowplanXml_Recusa(string script)
    {
        Assert.True(SessaoConsulta.MexeNoShowplan(script));
    }

    [Theory]
    [InlineData("SELECT 1 -- SET SHOWPLAN_XML OFF")]
    [InlineData("/* SHOWPLAN_XML */ SELECT 'SET SHOWPLAN_XML OFF'")]
    [InlineData("SELECT [SHOWPLAN_XML] FROM dbo.T")]
    public void PlanoEstimado_PalavraEmComentarioTextoOuNome_Aceita(string script)
    {
        Assert.False(SessaoConsulta.MexeNoShowplan(script));
    }

    [Fact]
    public void ComoArrumar_UseNoAzure_MandaEscolherOBancoNaLista()
    {
        Assert.Contains("lista Banco", ExplicadorErroSql.ComoArrumar(40508, "USE statement is not supported."));
    }
}
