using FerramentasDBA.Classes.Infraestrutura;
using FerramentasDBA.Classes.Models;
using Xunit;

namespace FerramentasDBA.Classes.Tests;

public class OutroServidorTests
{
    private static ConexaoSalvaDto Salva(ClassificacaoConexao classificacao = ClassificacaoConexao.Producao,
        TipoAutenticacao autenticacao = TipoAutenticacao.WindowsAuthentication) => new()
    {
        Nome = "x",
        ServerName = "SRV",
        InitialDatabase = "Vendas",
        UsuarioLogin = "sa",
        TipoAutenticacao = autenticacao,
        ConfiarCertificadoServidor = true,
        Classificacao = classificacao
    };

    private static readonly OutroServidor Completo = OutroServidor.Vazio with
    {
        Servidor = " SRV ", Banco = " Vendas ", Usuario = " sa ", Classificacao = ClassificacaoConexao.Producao
    };

    [Theory]
    [InlineData(ClassificacaoConexao.Producao, ClassificacaoConexao.Producao)]
    [InlineData(ClassificacaoConexao.NaoInformada, ClassificacaoConexao.NaoInformada)]
    [InlineData((ClassificacaoConexao)99, ClassificacaoConexao.NaoInformada)]
    public void DeSalva_TrazOAmbiente(ClassificacaoConexao gravada, ClassificacaoConexao esperada) =>
        Assert.Equal(
            new OutroServidor("SRV", "Vendas", "sa", esperada, TipoAutenticacao.WindowsAuthentication, true, true),
            OutroServidor.DeSalva(Salva(gravada)));

    [Fact]
    public void ComServidor_Diferente_DesfazOQueVeioDaConexaoSalva()
    {
        var mudado = OutroServidor.DeSalva(Salva()).ComServidor("SRV2");

        Assert.Equal(
            new OutroServidor("SRV2", "Vendas", "sa", ClassificacaoConexao.NaoInformada,
                TipoAutenticacao.SqlServerAuthentication, false, false),
            mudado);
    }

    [Fact]
    public void ComServidor_TextoIgual_NaoMudaNada()
    {
        var salvo = OutroServidor.DeSalva(Salva());

        Assert.Same(salvo, salvo.ComServidor("SRV"));
    }

    [Fact]
    public void MotivoParaRecusar_SemAmbiente_NaoCompara()
    {
        var motivo = (Completo with { Classificacao = ClassificacaoConexao.NaoInformada }).MotivoParaRecusar();

        Assert.Equal("Escolha o ambiente do outro servidor (Desenvolvimento, Homologação ou Produção).", motivo);
    }

    [Theory]
    [InlineData("", "b", "u")]
    [InlineData("s", " ", "u")]
    [InlineData("s", "b", "")]
    public void MotivoParaRecusar_SemCampo(string servidor, string banco, string usuario)
    {
        var motivo = (Completo with { Servidor = servidor, Banco = banco, Usuario = usuario }).MotivoParaRecusar();

        Assert.Equal("Preencha servidor, banco de dados e usuário do outro local.", motivo);
    }

    [Fact]
    public void Windows_AceitaSemUsuario_ENaoLevaSenha()
    {
        var windows = Completo with { Usuario = "", TipoAutenticacao = TipoAutenticacao.WindowsAuthentication };

        Assert.Null(windows.MotivoParaRecusar());
        Assert.Null(windows.ParaConexao("guardada").Senha);
        Assert.Null(windows.ParaConexao("guardada").UsuarioLogin);
    }

    [Fact]
    public void ParaConexao_LevaAClassificacaoESemEspacos()
    {
        var conexao = Completo.ParaConexao(" s3 ");

        Assert.True(conexao.EhProducao);
        Assert.Equal(("SRV", "Vendas", "sa", " s3 "),
            (conexao.ServerName, conexao.InitialDatabase, conexao.UsuarioLogin, conexao.Senha));
        Assert.False(conexao.ConfiarCertificadoServidor);
    }
}
