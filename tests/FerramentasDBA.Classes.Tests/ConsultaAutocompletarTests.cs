using FerramentasDBA.Classes.Consulta;
using FerramentasDBA.Classes.Models;
using Xunit;

namespace FerramentasDBA.Classes.Tests;

public class ConsultaAutocompletarTests
{
    private static readonly ObjetoBancoDto[] Objetos =
    {
        new() { Schema = "dbo", Nome = "Cliente", Tipo = "U" },
        new() { Schema = "dbo", Nome = "Pedido", Tipo = "U" },
        new() { Schema = "vendas", Nome = "Item Pedido", Tipo = "U" },
        new() { Schema = "dbo", Nome = "FecharMes", Tipo = "P" }
    };

    // "|" marca o cursor.
    private static List<string> Sugerir(string sql)
    {
        var cursor = sql.IndexOf('|');
        var contexto = AutocompletarSql.Analisar(sql.Remove(cursor, 1), cursor, Objetos);
        return contexto is null
            ? new List<string>()
            : AutocompletarSql.Sugerir(contexto, Objetos, o => o.Nome switch
            {
                "Cliente" => new[] { Coluna("Id"), Coluna("Nome"), Coluna("Cidade") },
                "Pedido" => new[] { Coluna("Numero"), Coluna("ClienteId"), Coluna("Order") },
                _ => Array.Empty<ColunaObjetoDto>()
            }).Select(s => s.Texto).ToList();
    }

    private static ColunaObjetoDto Coluna(string nome) => new() { Nome = nome, Tipo = "int" };

    [Theory]
    [InlineData("SELECT * FROM Ped|", "dbo.Pedido")]
    [InlineData("SELECT * FROM |", "dbo.Cliente")]
    [InlineData("SELECT * FROM dbo.Ped|", "Pedido")]
    [InlineData("SELECT * FROM dbo.Cliente c JOIN Ped|", "dbo.Pedido")]
    [InlineData("SELECT * FROM dbo.Cliente, Ped|", "dbo.Pedido")]
    [InlineData("SELECT * FROM Item|", "vendas.[Item Pedido]")]
    [InlineData("EXEC Fec|", "dbo.FecharMes")]
    [InlineData("SELECT No| FROM dbo.Cliente", "Nome")]
    [InlineData("SELECT c.| FROM dbo.Cliente AS c", "Id")]
    [InlineData("SELECT c.Ci| FROM dbo.Cliente c", "Cidade")]
    [InlineData("SELECT Id FROM Cliente WHERE No|", "Nome")]
    [InlineData("SELECT c.Id FROM dbo.Cliente c JOIN dbo.Pedido p ON p.Cl|", "ClienteId")]
    [InlineData("SELECT p.Ord| FROM dbo.Pedido p", "[Order]")]
    [InlineData("SELECT [No| FROM dbo.Cliente", "Nome")]
    [InlineData("UPDATE dbo.Cliente SET Ci|", "Cidade")]
    [InlineData("sel|", "SELECT")]
    public void PrimeiraSugestao_EhAEsperada(string sql, string esperado)
    {
        Assert.Equal(esperado, Sugerir(sql)[0]);
    }

    [Theory]
    [InlineData("SELECT 'No|' FROM dbo.Cliente")]
    [InlineData("-- sel|")]
    [InlineData("-- sel |")]
    [InlineData("/* sel| */")]
    [InlineData("SELECT 12|")]
    public void NaoSugere_DentroDeTextoComentarioOuNumero(string sql)
    {
        Assert.Empty(Sugerir(sql));
    }

    [Theory]
    [InlineData("SELECT Numero FROM dbo.Pedido; SELECT | FROM dbo.Cliente")]
    [InlineData("SELECT Numero FROM dbo.Pedido\nGO\nSELECT | FROM dbo.Cliente")]
    [InlineData("SELECT Numero FROM dbo.Pedido\nSELECT | FROM dbo.Cliente")]
    [InlineData("SELECT | FROM dbo.Cliente\nSELECT Numero FROM dbo.Pedido")]
    public void Colunas_SaoSoAsDoComandoAtual(string sql)
    {
        var sugestoes = Sugerir(sql);

        Assert.Contains("Nome", sugestoes);
        Assert.DoesNotContain("Numero", sugestoes);
    }

    [Theory]
    [InlineData("SELECT Id FROM dbo.Pedido cl|")]
    [InlineData("SELECT Id FROM dbo.Pedido AS cl|")]
    [InlineData("SELECT Id cl| FROM dbo.Cliente")]
    public void NoLugarDoApelido_NaoSugereTabelaNemColuna(string sql)
    {
        Assert.DoesNotContain(Sugerir(sql), s => s.Contains("Cliente") || s.Contains("Cidade"));
    }

    [Fact]
    public void DepoisDaTabela_AindaSugerePalavraChave()
    {
        Assert.Contains("WHERE", Sugerir("SELECT Id FROM dbo.Pedido wh|"));
    }

    [Fact]
    public void DepoisDoFrom_NaoSugereProcedureNemPalavraChave()
    {
        var sugestoes = Sugerir("SELECT * FROM |");

        Assert.DoesNotContain("dbo.FecharMes", sugestoes);
        Assert.DoesNotContain("SELECT", sugestoes);
    }

    [Fact]
    public void Analisar_TrocaSoAPalavraDigitada()
    {
        var contexto = AutocompletarSql.Analisar("SELECT c.No", 11, Objetos);

        Assert.NotNull(contexto);
        Assert.Equal(9, contexto!.Inicio);
        Assert.Equal("No", contexto.Prefixo);
    }
}
