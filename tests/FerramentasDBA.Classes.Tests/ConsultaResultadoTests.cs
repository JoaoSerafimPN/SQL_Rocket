using FerramentasDBA.Classes.Consulta;
using FerramentasDBA.Classes.Infraestrutura;
using FerramentasDBA.Classes.Models;
using Xunit;

namespace FerramentasDBA.Classes.Tests;

public class ConsultaResultadoTests
{
    [Fact]
    public void ParaTexto_MostraOsTiposComoOSsms()
    {
        Assert.Equal("NULL", FormatadorValor.ParaTexto(null));
        Assert.Equal("1", FormatadorValor.ParaTexto(true));
        Assert.Equal("1234.50", FormatadorValor.ParaTexto(1234.50m));
        Assert.Equal("0x0AFF", FormatadorValor.ParaTexto(new byte[] { 10, 255 }));
        Assert.Equal("0x0A...", FormatadorValor.ParaTexto(new byte[] { 10, 255 }, 1));
        Assert.Equal("2026-01-31", FormatadorValor.ParaTexto(new DateTime(2026, 1, 31)));
        Assert.Equal("2026-01-31 08:05:00.5", FormatadorValor.ParaTexto(new DateTime(2026, 1, 31, 8, 5, 0, 500)));
    }

    [Fact]
    public void ParaCsv_EscapaSeparadorAspasEQuebraDeLinha()
    {
        var conjunto = new ConjuntoResultadoDto();
        conjunto.Colunas.AddRange(new[] { "Id", "Nome;Completo" });
        conjunto.Linhas.Add(new object?[] { 1.5m, "a \"b\"\nc" });
        conjunto.Linhas.Add(new object?[] { null, "ok" });

        Assert.Equal("Id;\"Nome;Completo\"\r\n1,5;\"a \"\"b\"\"\nc\"\r\n;ok\r\n", FormatadorValor.ParaCsv(conjunto));
    }

    [Fact]
    public void MontarSelect_ListaColunasOrdenaPelaChaveEEscapaNomes()
    {
        var sql = SessaoConsulta.MontarSelect(
            new ObjetoBancoDto { Schema = "dbo", Nome = "Ta]bela" },
            new[]
            {
                new ColunaObjetoDto { Nome = "Id", EhChavePrimaria = true },
                new ColunaObjetoDto { Nome = "Nome" }
            });

        Assert.Equal("SELECT TOP (100)\n       [Id],\n       [Nome]\nFROM [dbo].[Ta]]bela]\nORDER BY [Id] DESC;\n", sql);
        Assert.Empty(AnalisadorBoasPraticas.Analisar(sql));
    }

    [Fact]
    public void RegistrarErro_GravaNaPastaEDevolveOCaminho()
    {
        var pasta = Path.Combine(Path.GetTempPath(), "sqlrocket-teste-" + Guid.NewGuid().ToString("N"));
        try
        {
            var caminho = PastaDados.RegistrarErro("falha de teste", pasta);

            Assert.NotNull(caminho);
            Assert.Contains("falha de teste", File.ReadAllText(caminho!));
        }
        finally
        {
            Directory.Delete(pasta, recursive: true);
        }
    }

    [Fact]
    public void RegistrarErro_SemPermissaoDevolveNull()
    {
        // Um arquivo no lugar da pasta: criar o diretório falha.
        var arquivo = Path.GetTempFileName();
        try
        {
            Assert.Null(PastaDados.RegistrarErro("x", arquivo));
        }
        finally
        {
            File.Delete(arquivo);
        }
    }
}
