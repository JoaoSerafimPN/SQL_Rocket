using System.Text.Json;
using FerramentasDBA.Classes.Infraestrutura;
using FerramentasDBA.Classes.Models;
using Xunit;

namespace FerramentasDBA.Classes.Tests;

public class ClassificacaoConexaoTests
{
    [Fact]
    public void JsonAntigo_SemOCampo_AbreComoNaoInformadaComOsDadosIntactos()
    {
        const string json = """
            [{"Nome":"Loja","ServerName":"srv01","InitialDatabase":"Vendas","TipoAutenticacao":0,
              "UsuarioLogin":"app","SenhaProtegida":"abc=","ConfiarCertificadoServidor":true}]
            """;

        var conexao = Assert.Single(JsonSerializer.Deserialize<List<ConexaoSalvaDto>>(json)!);

        Assert.Equal(ClassificacaoConexao.NaoInformada, conexao.Classificacao);
        Assert.Equal("Loja", conexao.Nome);
        Assert.Equal("srv01", conexao.ServerName);
        Assert.Equal("Vendas", conexao.InitialDatabase);
        Assert.Equal("app", conexao.UsuarioLogin);
        Assert.Equal("abc=", conexao.SenhaProtegida);
        Assert.True(conexao.ConfiarCertificadoServidor);
    }

    [Fact]
    public void Producao_VaiEVoltaDoJsonComoNumero()
    {
        var json = JsonSerializer.Serialize(new ConexaoSalvaDto { Classificacao = ClassificacaoConexao.Producao });

        Assert.Contains("\"Classificacao\":3", json);
        Assert.Equal(ClassificacaoConexao.Producao, JsonSerializer.Deserialize<ConexaoSalvaDto>(json)!.Classificacao);
    }

    [Theory]
    [InlineData(ClassificacaoConexao.NaoInformada, false)]
    [InlineData(ClassificacaoConexao.Desenvolvimento, false)]
    [InlineData(ClassificacaoConexao.Homologacao, false)]
    [InlineData(ClassificacaoConexao.Producao, true)]
    public void EhProducao_SoEmProducao(ClassificacaoConexao classificacao, bool esperado)
    {
        Assert.Equal(esperado, new ConnectionSettings { Classificacao = classificacao }.EhProducao);
    }

    [Theory]
    [InlineData("Vendas", "Vendas")]
    [InlineData("Vendas", "  Vendas ")]
    public void NomeConfere_Aceita(string banco, string digitado)
    {
        Assert.True(ConfirmacaoBanco.NomeConfere(banco, digitado));
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData(null, "")]
    [InlineData("", "")]
    [InlineData("  ", "  ")]
    [InlineData("Vendas", null)]
    [InlineData("Vendas", "")]
    [InlineData("Vendas", "Venda")]
    [InlineData("Vendas", "vendas")]
    [InlineData("Vendas", "Vendas2")]
    public void NomeConfere_Recusa(string? banco, string? digitado)
    {
        Assert.False(ConfirmacaoBanco.NomeConfere(banco, digitado));
    }
}
