using FerramentasDBA.Classes.Consulta;
using FerramentasDBA.Classes.Infraestrutura;
using FerramentasDBA.Classes.Models;
using Xunit;

namespace FerramentasDBA.Classes.Tests;

public class ConsultaSemBancoTests
{
    // Porta 1 da própria máquina: não há servidor, e nenhum destes testes pode chegar a um.
    private static SessaoConsulta CriarSessao(string banco = "Vendas")
    {
        var conectar = new Conectar_SQL();
        conectar.ConfigurarConexao(new ConnectionSettings
        {
            ServerName = "tcp:127.0.0.1,1",
            InitialDatabase = banco,
            TipoAutenticacao = TipoAutenticacao.WindowsAuthentication,
            ConnectTimeoutSegundos = 1
        });
        return new SessaoConsulta(conectar);
    }

    private static async Task<SessaoConsulta> CriarSemBancoAsync()
    {
        var sessao = CriarSessao();
        Assert.True(await sessao.FicarSemBancoAsync());
        return sessao;
    }

    [Fact]
    public async Task FicarSemBanco_GuardaONomeEEsvaziaOBanco()
    {
        var sessao = CriarSessao();
        Assert.False(sessao.SemBanco);

        Assert.True(await sessao.FicarSemBancoAsync());

        Assert.True(sessao.SemBanco);
        Assert.Equal("Vendas", sessao.BancoPerdido);
        Assert.Equal(string.Empty, sessao.Banco);
    }

    [Fact]
    public async Task SemBanco_NadaVaiAoServidor_MesmoComBancoNoLogin()
    {
        var sessao = await CriarSemBancoAsync();
        var tabela = new ObjetoBancoDto { Schema = "dbo", Nome = "T", Tipo = "U" };
        Func<Task>[] acoes =
        {
            () => sessao.ExecutarAsync("SELECT 1", new OpcoesConsulta()),
            () => sessao.ObterPlanoEstimadoAsync("SELECT 1"),
            () => sessao.ListarObjetosAsync(),
            () => sessao.ListarColunasAsync(tabela)
        };

        foreach (var acao in acoes)
        {
            var erro = await Assert.ThrowsAsync<InvalidOperationException>(acao);
            Assert.Equal("Escolha um banco na lista. Nada foi executado.", erro.Message);
        }

        Assert.Equal(string.Empty, sessao.Banco);
    }

    [Fact]
    public async Task TrocarBanco_QueNaoAbre_ContinuaSemBanco()
    {
        var sessao = await CriarSemBancoAsync();

        await Assert.ThrowsAnyAsync<Exception>(() => sessao.TrocarBancoAsync("Outro"));

        Assert.True(sessao.SemBanco);
        Assert.Equal("Vendas", sessao.BancoPerdido);
        Assert.Equal(string.Empty, sessao.Banco);
    }
}
