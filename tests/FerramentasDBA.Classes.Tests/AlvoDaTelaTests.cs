using FerramentasDBA.Classes.Infraestrutura;
using FerramentasDBA.Classes.Models;
using FerramentasDBA.Classes.Modulos;
using Xunit;

namespace FerramentasDBA.Classes.Tests;

public class AlvoDaTelaTests
{
    private static readonly AlvoDaTela Carregado = new("srv", "Vendas", "ana");

    [Fact]
    public void MesmoAlvo_PodeGravar()
    {
        Assert.Null(AlvoDaTela.MotivoParaRecusar(Carregado, new("srv", "Vendas", "ana")));
        // Permissão de servidor: sem banco.
        Assert.Null(AlvoDaTela.MotivoParaRecusar(new("srv", null, "ana"), new("srv", null, "ana")));
    }

    [Fact]
    public void NadaCarregado_Recusa() =>
        Assert.NotNull(AlvoDaTela.MotivoParaRecusar(null, Carregado));

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void BancoEmBranco_Recusa(string banco)
    {
        Assert.NotNull(AlvoDaTela.MotivoParaRecusar(Carregado, Carregado with { Banco = banco }));
        Assert.NotNull(AlvoDaTela.MotivoParaRecusar(new("srv", banco), new("srv", banco)));
    }

    [Theory]
    [InlineData("srv", "Estoque", "ana")]
    [InlineData("srv", "Vendas", "bia")]
    [InlineData("outro", "Vendas", "ana")]
    [InlineData("srv", "vendas", "ana")]
    [InlineData("srv", "Vendas", "Ana")]
    [InlineData("srv", "Vendas", null)]
    [InlineData("srv", null, "ana")]
    public void SelecaoDiferente_Recusa(string servidor, string? banco, string? principal)
    {
        var motivo = AlvoDaTela.MotivoParaRecusar(Carregado, new(servidor, banco, principal));

        Assert.NotNull(motivo);
        Assert.Contains("Carregue de novo. Nada foi alterado.", motivo);
    }

    [Fact]
    public void Cabecalho_SemBancoNaoMostraALinhaDoBanco()
    {
        Assert.Equal("Servidor: srv\nBanco: Vendas", ConfirmacaoBanco.Cabecalho("srv", "Vendas"));
        Assert.Equal("Servidor: srv", ConfirmacaoBanco.Cabecalho("srv", null));
    }

    [Theory]
    [InlineData(false, false, "PASSARÁ A SER sysadmin")]
    [InlineData(true, false, "CONTINUARÁ sysadmin")]
    public void AvisoSysadmin_Papel(bool jaEra, bool jaTinha, string esperado)
    {
        var aviso = Modulo_Admin.AvisoSysadmin("ana", Papeis(true), Permissoes(null), jaEra, jaTinha);

        Assert.Contains(esperado, aviso);
        Assert.Contains("\"ana\"", aviso);
        Assert.DoesNotContain("CONTROL SERVER", aviso);
    }

    [Theory]
    [InlineData(false, "PASSARÁ A TER CONTROL SERVER")]
    [InlineData(true, "CONTINUARÁ com CONTROL SERVER")]
    public void AvisoSysadmin_ControlServer(bool jaTinha, string esperado)
    {
        var aviso = Modulo_Admin.AvisoSysadmin("ana", Papeis(false), Permissoes(true), false, jaTinha);

        Assert.Contains(esperado, aviso);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(null)]
    public void AvisoSysadmin_NadaMarcado_SemAviso(bool? controlServer) =>
        // Mesmo quem já era: desmarcar não pede destaque.
        Assert.Null(Modulo_Admin.AvisoSysadmin("ana", Papeis(false), Permissoes(controlServer), true, true));

    private static List<PapelDto> Papeis(bool sysadmin) =>
        new() { new() { Nome = "sysadmin", Membro = sysadmin }, new() { Nome = "dbcreator", Membro = true } };

    private static List<PermissaoDto> Permissoes(bool? controlServer) =>
        new() { new() { Nome = "CONTROL SERVER", Estado = controlServer }, new() { Nome = "SHUTDOWN", Estado = true } };
}
