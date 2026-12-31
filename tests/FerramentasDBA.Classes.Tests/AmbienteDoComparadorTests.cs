using FerramentasDBA.Classes.Infraestrutura;
using FerramentasDBA.Classes.Models;
using FerramentasDBA.Classes.Modulos;
using Xunit;

namespace FerramentasDBA.Classes.Tests;

public class AmbienteDoComparadorTests
{
    private const ClassificacaoConexao D = ClassificacaoConexao.Desenvolvimento;
    private const ClassificacaoConexao H = ClassificacaoConexao.Homologacao;
    private const ClassificacaoConexao P = ClassificacaoConexao.Producao;
    private const ClassificacaoConexao N = ClassificacaoConexao.NaoInformada;

    [Theory]
    // principal, destino, mesmo, pede ao alterar o destino, pede ao alterar a origem
    [InlineData(H, P, true, true, true)]
    [InlineData(P, H, true, true, true)]
    [InlineData(H, P, null, true, true)]
    [InlineData(P, H, null, true, true)]
    [InlineData(H, P, false, true, false)]
    [InlineData(P, H, false, false, true)]
    [InlineData(H, D, true, false, false)]
    [InlineData(H, H, true, false, false)]
    [InlineData(H, N, false, true, false)]
    [InlineData(N, H, false, false, true)]
    public void ExigeNome(ClassificacaoConexao principal, ClassificacaoConexao destino, bool? mesmo,
        bool noDestino, bool naOrigem)
    {
        var ambiente = new AmbienteDoComparador(principal, destino, mesmo);

        Assert.Equal(noDestino, ambiente.ExigeNome(alteraDestino: true));
        Assert.Equal(naOrigem, ambiente.ExigeNome(alteraDestino: false));
    }

    [Theory]
    [InlineData(H, P, true, "O outro servidor é o mesmo da conexão principal, e os ambientes são diferentes (Homologação e Produção). Vale a regra de Produção nos dois sentidos.")]
    [InlineData(H, P, null, "Não deu para conferir se o outro servidor é o mesmo da conexão principal, e os ambientes são diferentes (Homologação e Produção). Por segurança, vale a regra de Produção nos dois sentidos.")]
    [InlineData(H, D, true, "O outro servidor é o mesmo da conexão principal, e os ambientes são diferentes (Homologação e Desenvolvimento). Confira qual está certo.")]
    [InlineData(H, P, false, null)]
    [InlineData(P, P, true, null)]
    [InlineData(H, H, null, null)]
    public void Aviso(ClassificacaoConexao principal, ClassificacaoConexao destino, bool? mesmo, string? esperado) =>
        Assert.Equal(esperado, new AmbienteDoComparador(principal, destino, mesmo).Aviso);

    [Theory]
    [InlineData("SRV", "srv", true)]
    [InlineData("SRV", @"SRV\A", false)]
    [InlineData(null, "SRV", null)]
    [InlineData("SRV", "", null)]
    public void Mesmo(string? a, string? b, bool? esperado) =>
        Assert.Equal(esperado, AmbienteDoComparador.Mesmo(a, b));

    [Fact]
    public async Task LerAmbiente_MesmoObjeto_NaoConsultaOServidor()
    {
        // Sem configuração: qualquer tentativa de abrir conexão lançaria.
        var conexao = new Conectar_SQL();

        var ambiente = await new Modulo_Comparador().LerAmbienteAsync(conexao, conexao);

        Assert.True(ambiente.MesmoServidor);
    }
}
