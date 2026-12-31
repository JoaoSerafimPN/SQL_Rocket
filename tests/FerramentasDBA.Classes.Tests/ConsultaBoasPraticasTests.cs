using FerramentasDBA.Classes.Consulta;
using FerramentasDBA.Classes.Models;
using Xunit;

namespace FerramentasDBA.Classes.Tests;

public class ConsultaBoasPraticasTests
{
    private static List<string> Codigos(string sql) =>
        AnalisadorBoasPraticas.Analisar(sql).Select(a => a.Codigo).ToList();

    private static bool TemCritico(string sql) =>
        AnalisadorBoasPraticas.Analisar(sql).Any(a => a.Severidade == SeveridadeBoaPratica.Critico);

    [Theory]
    [InlineData("DELETE FROM dbo.Pedido")]
    [InlineData("DELETE dbo.Pedido;")]
    [InlineData("delete from dbo.Pedido\nselect Id from dbo.Pedido where Id = 1")]
    [InlineData("UPDATE dbo.Pedido SET Valor = 0")]
    [InlineData("UPDATE dbo.Pedido SET Valor = (SELECT MAX(V) FROM dbo.X WHERE Id = 1)")]
    [InlineData("UPDATE dbo.Pedido SET Valor = 0 -- WHERE Id = 1")]
    [InlineData("UPDATE dbo.Pedido SET Obs = 'WHERE'")]
    [InlineData("UPDATE dbo.Pedido SET V = CASE WHEN A = 1 THEN 2 ELSE 3 END")]
    [InlineData("IF EXISTS (SELECT 1 FROM dbo.A WHERE B = 1) DELETE FROM dbo.Pedido")]
    [InlineData("IF 1 = 1 BEGIN DELETE FROM dbo.Pedido END")]
    [InlineData("SELECT 1 DELETE FROM dbo.Pedido")]
    [InlineData("WITH c AS (SELECT Id FROM dbo.P WHERE Id = 1) DELETE FROM c")]
    [InlineData("DELETE p FROM dbo.Pedido p INNER JOIN dbo.Cliente c ON c.Id = p.ClienteId")]
    [InlineData("CREATE PROCEDURE dbo.P AS DELETE FROM dbo.Pedido")]
    [InlineData("TRUNCATE TABLE dbo.Pedido")]
    [InlineData("DROP TABLE dbo.Pedido")]
    [InlineData("DROP TABLE IF EXISTS dbo.Pedido")]
    [InlineData("DROP DATABASE Vendas")]
    [InlineData("ALTER TABLE dbo.Pedido DROP COLUMN Valor")]
    [InlineData("ALTER TABLE dbo.Pedido ADD X int DROP TABLE dbo.Pedido")]
    public void Critico_ComandoQuePodeDestruirDados(string sql)
    {
        Assert.True(TemCritico(sql));
    }

    [Theory]
    [InlineData("SET NOCOUNT ON\nDELETE FROM dbo.Pedido", 2)]
    [InlineData("SET NOCOUNT ON\nUPDATE dbo.Pedido SET V = 0", 2)]
    [InlineData("GRANT VIEW SERVER STATE TO app\nDELETE FROM dbo.Pedido", 2)]
    [InlineData("REVOKE CONNECT FROM app\nDELETE FROM dbo.Pedido", 2)]
    [InlineData("GRANT SELECT ON dbo.P TO app WITH GRANT OPTION\n\nDELETE FROM dbo.Pedido", 3)]
    [InlineData("SELECT (1\nGO\nDELETE FROM dbo.Pedido", 3)]
    [InlineData("SELECT CASE WHEN 1 = 1\nGO\n\nDELETE FROM dbo.Pedido", 4)]
    public void Critico_NaoSePerdeDepoisDeOnGrantOuGo(string sql, int linha)
    {
        var aviso = Assert.Single(AnalisadorBoasPraticas.Analisar(sql), a => a.Severidade == SeveridadeBoaPratica.Critico);
        Assert.Equal(linha, aviso.Linha);
    }

    [Fact]
    public void ListarComandosDeEscrita_VeODeleteDepoisDeSetNocountOn()
    {
        Assert.Equal(new[] { "DELETE (linha 2)" },
            AnalisadorBoasPraticas.ListarComandosDeEscrita("SET NOCOUNT ON\nDELETE FROM dbo.Pedido"));
    }

    [Fact]
    public void Analisar_GoAcimaDoLimite_NaoLanca()
    {
        Assert.True(TemCritico("DELETE FROM dbo.Pedido\nGO 999999"));
    }

    [Theory]
    [InlineData("CREATE TABLE dbo.F (P int REFERENCES dbo.P (Id) ON DELETE SET NULL ON UPDATE NO ACTION)")]
    [InlineData("REVOKE GRANT OPTION FOR SELECT ON dbo.P FROM app CASCADE")]
    [InlineData("DELETE FROM dbo.Pedido WHERE Id = 1")]
    [InlineData("DELETE TOP (100) FROM dbo.Pedido WHERE Data < '20200101'")]
    [InlineData("UPDATE p SET Valor = 0 FROM dbo.Pedido AS p WHERE p.Id = 1")]
    [InlineData("DELETE FROM #temp")]
    [InlineData("DELETE @tabela")]
    [InlineData("DROP TABLE #temp")]
    [InlineData("DROP TABLE IF EXISTS #temp")]
    [InlineData("UPDATE STATISTICS dbo.Pedido")]
    [InlineData("ALTER TABLE dbo.F ADD CONSTRAINT FK_F FOREIGN KEY (P) REFERENCES dbo.P (Id) ON DELETE CASCADE ON UPDATE CASCADE")]
    [InlineData("ALTER TABLE dbo.F DROP CONSTRAINT FK_F")]
    [InlineData("GRANT SELECT, INSERT, UPDATE, DELETE ON dbo.Pedido TO app")]
    [InlineData("CREATE TRIGGER dbo.TR ON dbo.P AFTER INSERT, UPDATE, DELETE AS SELECT 1")]
    [InlineData("MERGE dbo.A AS a USING dbo.B AS b ON a.Id = b.Id WHEN MATCHED THEN UPDATE SET a.V = b.V WHEN NOT MATCHED BY SOURCE THEN DELETE;")]
    [InlineData("SELECT 'DELETE FROM dbo.Pedido'")]
    [InlineData("/* DROP TABLE dbo.Pedido */ SELECT 1")]
    [InlineData("SELECT [DELETE] FROM dbo.Log WHERE Id = 1")]
    [InlineData("UPDATE dbo.P SET V = CASE WHEN A = 1 THEN 2 ELSE 3 END WHERE Id = 1")]
    public void Critico_NaoAcusaComandoSeguro(string sql)
    {
        Assert.False(TemCritico(sql));
    }

    [Theory]
    [InlineData("SELECT * FROM dbo.P WHERE Id = 1", "BP03")]
    [InlineData("SELECT p.* FROM dbo.P AS p WHERE Id = 1", "BP03")]
    [InlineData("SELECT TOP 10 * FROM dbo.P ORDER BY Id", "BP03")]
    [InlineData("SELECT TOP (10) * FROM dbo.P ORDER BY Id", "BP03")]
    [InlineData("SELECT TOP (10) Id FROM dbo.P", "BP04")]
    [InlineData("SELECT Id FROM dbo.P", "BP05")]
    [InlineData("SELECT Id, Nome FROM dbo.P WHERE Id > 1 ORDER BY 2", "BP06")]
    [InlineData("SELECT Id FROM dbo.P WHERE YEAR(Data) = 2026", "BP07")]
    [InlineData("SELECT Id FROM dbo.P WHERE CONVERT(date, Data) = @d", "BP07")]
    [InlineData("SELECT Id FROM dbo.P WHERE 'X' = UPPER(Nome)", "BP07")]
    [InlineData("SELECT Id FROM dbo.P WHERE LEFT(Nome, 3) = 'abc'", "BP07")]
    [InlineData("SELECT Id FROM dbo.P WHERE Nome LIKE '%abc'", "BP08")]
    [InlineData("SELECT Id FROM dbo.P WHERE Nome = NULL", "BP09")]
    [InlineData("SELECT Id FROM dbo.P WHERE Id NOT IN (SELECT Id FROM dbo.X WHERE A = 1)", "BP10")]
    [InlineData("SELECT Id FROM dbo.P WITH (NOLOCK) WHERE Id = 1", "BP11")]
    [InlineData("SELECT Id FROM Pedido WHERE Id = 1", "BP12")]
    [InlineData("SELECT a.Id FROM dbo.A a, dbo.B b WHERE a.Id = b.Id", "BP13")]
    [InlineData("INSERT INTO dbo.P VALUES (1, 2)", "BP14")]
    [InlineData("EXEC ('SELECT * FROM ' + @t)", "BP15")]
    [InlineData("DECLARE c CURSOR FOR SELECT Id FROM dbo.P WHERE Id = 1", "BP16")]
    [InlineData("SELECT Id FROM dbo.A WHERE Id = 1 UNION SELECT Id FROM dbo.B WHERE Id = 1", "BP17")]
    [InlineData("BEGIN TRAN UPDATE dbo.P SET A = 1 WHERE Id = 1", "BP18")]
    public void Regra_Acusa(string sql, string codigo)
    {
        Assert.Contains(codigo, Codigos(sql));
    }

    [Theory]
    [InlineData("SELECT COUNT(*) FROM dbo.P")]
    [InlineData("SELECT A * B AS Total FROM dbo.P WHERE Id = 1")]
    [InlineData("SELECT Id FROM dbo.P AS p WHERE EXISTS (SELECT * FROM dbo.X AS x WHERE x.Id = p.Id)")]
    [InlineData("SELECT Id FROM dbo.P WHERE Data >= CONVERT(date, @d) AND Data < DATEADD(DAY, 1, @d)")]
    [InlineData("SELECT Id FROM dbo.P WHERE Id IN (1, 2) AND Id NOT IN (3, 4)")]
    [InlineData("SELECT Id FROM dbo.P WHERE Nome LIKE 'abc%' AND Obs IS NOT NULL")]
    [InlineData("UPDATE dbo.P SET Obs = NULL WHERE Id = 1")]
    [InlineData("WITH c AS (SELECT Id FROM dbo.P WHERE Id = 1), d AS (SELECT Id FROM c WHERE Id = 1) SELECT Id FROM d WHERE Id = 1")]
    [InlineData("SELECT Id FROM dbo.A WHERE Id = 1 UNION ALL SELECT Id FROM dbo.B WHERE Id = 1")]
    [InlineData("INSERT INTO dbo.P (A, B) SELECT A, B FROM dbo.X WHERE Id = 1")]
    [InlineData("SELECT a.Id FROM dbo.A AS a LEFT JOIN dbo.B AS b ON a.Id = b.Id AND b.T = 1 WHERE a.Id = 1")]
    [InlineData("BEGIN TRAN; UPDATE dbo.P SET A = 1 WHERE Id = 1; COMMIT;")]
    public void ScriptBom_NaoGeraAviso(string sql)
    {
        Assert.Empty(Codigos(sql));
    }

    private static List<AvisoBoaPraticaDto> Criticos(string sql) =>
        AnalisadorBoasPraticas.Analisar(sql)
            .Where(a => a.Severidade == SeveridadeBoaPratica.Critico)
            .ToList();

    // Os bancos de cada aviso crítico, separados por vírgula; "(aba)" é o da aba.
    private static List<string> BancosCriticos(string sql) =>
        Criticos(sql).Select(a => string.Join(",", a.Bancos.Select(b => b ?? "(aba)"))).ToList();

    [Theory]
    [InlineData("DELETE FROM Vendas.dbo.Pedido", "Vendas")]
    [InlineData("DELETE Vendas..Pedido", "Vendas")]
    [InlineData("DELETE TOP (10) FROM Vendas.dbo.Pedido", "Vendas")]
    [InlineData("UPDATE [Ven]]das].dbo.Pedido SET V = 0", "Ven]das")]
    [InlineData("UPDATE Srv.Vendas.dbo.Pedido SET V = 0", "Vendas")]
    [InlineData("TRUNCATE TABLE \"Vendas\".dbo.Pedido", "Vendas")]
    [InlineData("DROP TABLE IF EXISTS Vendas.dbo.Pedido", "Vendas")]
    [InlineData("DROP INDEX IX ON Vendas.dbo.Pedido", "Vendas")]
    [InlineData("DROP DATABASE [Vendas]", "Vendas")]
    [InlineData("ALTER TABLE Vendas.dbo.Pedido DROP COLUMN Valor", "Vendas")]
    [InlineData("USE Teste; DELETE FROM Vendas.dbo.Pedido", "Vendas")]
    public void Critico_InformaOBancoAtingido(string sql, string banco)
    {
        Assert.Equal(banco, Assert.Single(BancosCriticos(sql)));
    }

    [Theory]
    [InlineData("DELETE FROM dbo.Pedido")]
    [InlineData("TRUNCATE TABLE Pedido")]
    [InlineData("DROP INDEX dbo.Pedido.IX")]
    [InlineData("DELETE FROM dbo.Pedido; USE Vendas")]
    [InlineData("UPDATE p SET V = 0 FROM Vendas.dbo.Pedido p")]
    public void Critico_SemBancoNoComando_FicaODaAba(string sql)
    {
        Assert.Equal("(aba)", Assert.Single(BancosCriticos(sql)));
    }

    [Theory]
    [InlineData("USE Vendas; DELETE FROM dbo.Pedido", "(aba),Vendas")]
    [InlineData("USE [Vendas]\nGO\nTRUNCATE TABLE dbo.Pedido", "(aba),Vendas")]
    [InlineData("USE A\nGO\nUSE B\nGO\nDELETE FROM dbo.T", "(aba),A,B")]
    [InlineData("USE Teste; USE Vendas; DELETE FROM dbo.Pedido", "(aba),Teste,Vendas")]
    [InlineData("USE A; USE [A]; DELETE FROM dbo.T", "(aba),A")]
    [InlineData("USE Vendas; DELETE FROM dbo.Pedido; USE Teste", "(aba),Vendas")]
    [InlineData("USE Vendas; DBCC SHRINKFILE (Vendas_log, 1)", "(aba),Vendas")]
    [InlineData("USE Vendas; DBCC SHRINKDATABASE (0)", "(aba),Vendas")]
    [InlineData("USE Vendas; ALTER DATABASE CURRENT COLLATE Latin1_General_CI_AS", "(aba),Vendas")]
    [InlineData("USE Vendas; DROP TABLE dbo.A", "(aba),Vendas")]
    public void Critico_ComUse_InformaODaAbaEOdeCadaUse(string sql, string bancos)
    {
        Assert.Equal(bancos, Assert.Single(BancosCriticos(sql)));
    }

    [Theory]
    [InlineData("DELETE FROM dbo.T", "Teste", "Teste", "Linha 1 (Teste): ")]
    [InlineData("DROP TABLE Vendas.dbo.T", "Teste", "Vendas", "Linha 1 (Vendas): ")]
    [InlineData("DROP TABLE Vendas.dbo.X;\nDELETE FROM dbo.T", "Teste", "Vendas, Teste", "Linha 2 (Teste): ")]
    [InlineData("USE Vendas; DELETE FROM dbo.T", "Teste", "Teste, Vendas", "Linha 1 (Teste ou Vendas): ")]
    [InlineData("DBCC SHRINKDATABASE(@b)", "Teste", "não identificado", "Linha 1 (não identificado): ")]
    public void DescreverBancos_DizOsBancosEODeCadaLinha(string sql, string bancoDaAba, string bancos, string linha)
    {
        var texto = AnalisadorBoasPraticas.DescreverBancos(Criticos(sql), bancoDaAba);

        Assert.StartsWith($"Bancos atingidos: {bancos}\n", texto);
        Assert.Contains(linha, texto);
    }

    [Fact]
    public void DescreverBancos_SomaALinhaDaSelecao_ELimitaAOito()
    {
        var sql = string.Concat(Enumerable.Repeat("DELETE FROM dbo.T;\n", 10));

        var texto = AnalisadorBoasPraticas.DescreverBancos(Criticos(sql), "Teste", linhaBase: 5);

        Assert.Contains("Linha 5 (Teste)", texto);
        Assert.DoesNotContain("Linha 13 ", texto);
        Assert.EndsWith("... e mais 2.", texto);
    }

    [Theory]
    [InlineData("USE Vendas; DELETE FROM dbo.T", "Teste", "Teste,Vendas")]
    [InlineData("USE Vendas; DELETE FROM dbo.T", "Vendas", "Vendas")]
    [InlineData("USE Vendas; DELETE FROM dbo.T", "vendas", "vendas,Vendas")]
    [InlineData("USE A\nGO\nDELETE FROM dbo.T\nGO\nUSE B\nGO\nTRUNCATE TABLE dbo.T", "A", "A,B")]
    [InlineData("USE Teste; DELETE FROM Vendas.dbo.T", "Master", "Vendas")]
    public void AgruparPorBanco_UmaPerguntaPorNome(string sql, string bancoDaAba, string esperado)
    {
        var grupos = AnalisadorBoasPraticas.AgruparPorBanco(Criticos(sql), bancoDaAba);

        Assert.Equal(esperado, string.Join(",", grupos.Select(g => g.Banco)));
    }

    [Theory]
    [InlineData("DROP DATABASE Vendas, Estoque")]
    [InlineData("DROP DATABASE IF EXISTS Vendas, [Estoque]")]
    [InlineData("DROP TABLE Vendas.dbo.A, Vendas.dbo.B, Estoque.dbo.C")]
    public void Drop_DeVariosBancos_UmAvisoPorBanco(string sql)
    {
        Assert.Equal(new[] { "Vendas", "Estoque" }, BancosCriticos(sql));
    }

    [Theory]
    [InlineData("DROP TABLE #t, dbo.Pedido")]
    [InlineData("DROP TABLE dbo.Pedido, #t")]
    [InlineData("DROP TABLE IF EXISTS #a, #b, dbo.Pedido")]
    public void Drop_TemporariaJuntoComComum_UmAviso(string sql)
    {
        Assert.Equal("(aba)", Assert.Single(BancosCriticos(sql)));
    }

    [Fact]
    public void Drop_SoDeTemporarias_NaoAcusa()
    {
        Assert.False(TemCritico("DROP TABLE #a, #b"));
    }

    [Theory]
    [InlineData("RESTORE DATABASE Vendas FROM DISK = 'v.bak' WITH REPLACE", "Vendas")]
    [InlineData("RESTORE LOG [Vendas] FROM DISK = 'v.trn'", "Vendas")]
    [InlineData("DBCC SHRINKDATABASE (N'Vendas')", "Vendas")]
    [InlineData("ALTER DATABASE Vendas COLLATE Latin1_General_CI_AS", "Vendas")]
    [InlineData("ALTER TABLE Vendas.dbo.P ALTER COLUMN Nome varchar(10) COLLATE Latin1_General_CI_AS", "Vendas")]
    public void Critico_RestoreShrinkECollation(string sql, string banco)
    {
        Assert.Equal(banco, Assert.Single(BancosCriticos(sql)));
    }

    [Theory]
    [InlineData("RESTORE DATABASE @banco FROM DISK = 'x'")]
    [InlineData("USE Vendas; RESTORE LOG @banco FROM DISK = 'x'")]
    [InlineData("DBCC SHRINKDATABASE (@banco)")]
    [InlineData("DBCC SHRINKDATABASE (5)")]
    [InlineData("USE Vendas; DBCC SHRINKDATABASE (5, 10)")]
    public void Critico_BancoEmVariavelOuNumero_NaoIdentificado(string sql)
    {
        Assert.Equal(string.Empty, Assert.Single(BancosCriticos(sql)));
    }

    [Fact]
    public void Critico_ShrinkDoBancoZero_FicaNoBancoEmUso()
    {
        Assert.Equal("(aba)", Assert.Single(BancosCriticos("DBCC SHRINKDATABASE (0)")));
    }

    [Theory]
    [InlineData("RESTORE HEADERONLY FROM DISK = 'v.bak'")]
    [InlineData("RESTORE FILELISTONLY FROM DISK = 'v.bak'")]
    [InlineData("RESTORE LABELONLY FROM DISK = 'v.bak'")]
    [InlineData("RESTORE VERIFYONLY FROM DISK = 'v.bak'")]
    [InlineData("DBCC CHECKDB (N'Vendas')")]
    [InlineData("DBCC SQLPERF (LOGSPACE)")]
    [InlineData("ALTER DATABASE Vendas SET RECOVERY SIMPLE")]
    [InlineData("ALTER TABLE dbo.P ALTER COLUMN Nome varchar(20)")]
    [InlineData("ALTER TABLE dbo.P ADD Obs varchar(10) COLLATE Latin1_General_CI_AS")]
    [InlineData("CREATE TABLE dbo.P (Nome varchar(10) COLLATE Latin1_General_CI_AS)")]
    [InlineData("SELECT Id FROM dbo.P WHERE Nome COLLATE Latin1_General_CI_AS = 'a'")]
    public void Critico_NaoAcusaParecidos(string sql)
    {
        Assert.False(TemCritico(sql));
    }

    [Fact]
    public void Analisar_InformaALinhaEColocaOCriticoPrimeiro()
    {
        var avisos = AnalisadorBoasPraticas.Analisar("SELECT *\nFROM dbo.P\nWHERE Id = 1;\n\nDELETE FROM dbo.P;");

        Assert.Equal("BP01", avisos[0].Codigo);
        Assert.Equal(5, avisos[0].Linha);
        Assert.Equal(1, avisos.Single(a => a.Codigo == "BP03").Linha);
    }

    [Fact]
    public void ModelosProntos_SeguemAsPropriasRegras()
    {
        foreach (var modelo in ModelosConsulta.Todos)
        {
            var avisos = AnalisadorBoasPraticas.Analisar(modelo.Texto);
            Assert.True(avisos.Count == 0, $"{modelo.Nome}: {string.Join(", ", avisos.Select(a => a.Codigo))}");
        }
    }

    [Theory]
    [InlineData("SELECT Id FROM dbo.P", 0)]
    [InlineData("DECLARE @a int = 1; WITH c AS (SELECT 1 AS x) SELECT x FROM c", 0)]
    [InlineData("SELECT Id INTO #t FROM dbo.P", 0)]
    [InlineData("SELECT Id INTO dbo.Copia FROM dbo.P", 1)]
    [InlineData("UPDATE dbo.P SET A = 1 WHERE Id = 1", 1)]
    [InlineData("SELECT 1; DELETE FROM dbo.P WHERE Id = 1", 1)]
    [InlineData("EXEC dbo.Fechamento", 1)]
    [InlineData("BACKUP DATABASE X TO DISK = 'x'", 1)]
    [InlineData("BEGIN DROP TABLE dbo.P END", 1)]
    public void ListarComandosDeEscrita_SeparaLeituraDeEscrita(string sql, int quantidade)
    {
        Assert.Equal(quantidade, AnalisadorBoasPraticas.ListarComandosDeEscrita(sql).Count);
    }

    [Theory]
    [InlineData("SELECT Id FROM dbo.P;", true)]
    [InlineData("SELECT Id FROM dbo.P WHERE Id IN (SELECT Id FROM dbo.X)", true)]
    [InlineData("WITH c AS (SELECT 1 AS x) SELECT x FROM c", true)]
    [InlineData("SELECT 1 UNION ALL SELECT 2", true)]
    [InlineData("SELECT 1 SELECT 2", false)]
    [InlineData("SELECT 1; UPDATE dbo.P SET A = 1 WHERE Id = 1", false)]
    [InlineData("SELECT Id INTO #t FROM dbo.P", false)]
    [InlineData("dbo.Procedimento", false)]
    [InlineData("EXEC dbo.Procedimento", false)]
    public void EhApenasUmSelect_SoQuandoNadaMaisPrecisaRodar(string sql, bool esperado)
    {
        Assert.Equal(esperado, AnalisadorBoasPraticas.EhApenasUmSelect(sql));
    }

    [Theory]
    [InlineData("CREATE DATABASE Vendas", true)]
    [InlineData("drop database if exists [Vendas];", true)]
    [InlineData("ALTER DATABASE Vendas SET SINGLE_USER WITH ROLLBACK IMMEDIATE", true)]
    [InlineData("RESTORE DATABASE Vendas FROM DISK = 'v.bak'", true)]
    [InlineData("RESTORE LOG Vendas FROM DISK = 'v.trn'", true)]
    [InlineData("SELECT 1\nGO\nDROP DATABASE Vendas", true)]
    [InlineData("IF DB_ID('Vendas') IS NOT NULL DROP DATABASE Vendas", true)]
    [InlineData("CREATE TABLE dbo.T (Id int)", false)]
    [InlineData("RESTORE FILELISTONLY FROM DISK = 'v.bak'", false)]
    [InlineData("BACKUP DATABASE Vendas TO DISK = 'v.bak'", false)]
    [InlineData("-- DROP DATABASE Vendas\nSELECT 'DROP DATABASE Vendas'", false)]
    public void MexeEmBancos_SoQuandoUmBancoInteiroMuda(string sql, bool esperado)
    {
        Assert.Equal(esperado, AnalisadorBoasPraticas.MexeEmBancos(sql));
    }
}
