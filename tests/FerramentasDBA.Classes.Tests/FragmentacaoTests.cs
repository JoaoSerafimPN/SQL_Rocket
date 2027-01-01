using FerramentasDBA.Classes.Infraestrutura;
using FerramentasDBA.Classes.Models;
using FerramentasDBA.Classes.Modulos;
using Xunit;

namespace FerramentasDBA.Classes.Tests;

public class FragmentacaoTests
{
    private static IndiceFragmentacaoDto Linha(string tabela, string indice, double fragmentacao) =>
        new() { NomeTabela = tabela, NomeIndice = indice, PercentualFragmentacao = fragmentacao };

    [Fact]
    public void AgruparPorIndice_UmaLinhaPorIndiceComAMaiorFragmentacao()
    {
        var linhas = Modulo_Indices.AgruparPorIndice(new[]
        {
            Linha("dbo.T", "IX_Col", 10), Linha("dbo.T", "IX_Col", 45), Linha("dbo.T", "IX_Col", 0),
            Linha("dbo.T", "IX_Xml", 20)
        });

        Assert.Equal(
            new[] { ("IX_Col", 45d), ("IX_Xml", 20d) },
            linhas.Select(l => (l.NomeIndice, l.PercentualFragmentacao)));
    }

    /// <summary>Mesmo nome de índice em tabelas, esquemas ou grafias diferentes não se mistura.</summary>
    [Fact]
    public void AgruparPorIndice_NaoMisturaIndicesDiferentes()
    {
        var linhas = Modulo_Indices.AgruparPorIndice(new[]
        {
            Linha("dbo.T", "IX_Data", 50), Linha("dbo.U", "IX_Data", 40),
            Linha("auditoria.T", "IX_Data", 30), Linha("dbo.T", "ix_data", 20)
        });

        Assert.Equal(4, linhas.Count);
    }

    /// <summary>
    /// Sem conexão configurada toda tentativa falha antes de sair do processo,
    /// e cada uma é relatada: dá para contar as execuções.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task LoteDeIndices_ExecutaUmaVezPorIndice(bool rebuild)
    {
        var modulo = new Modulo_Indices(new Conectar_SQL());
        var mensagens = new Mensagens();
        // Uma linha acima de 30% e outra entre 5% e 30%: o índice é um só, e vale a maior.
        var lista = new[]
        {
            Linha("dbo.T", "IX_A", rebuild ? 80 : 25), Linha("dbo.T", "IX_A", 10),
            Linha("dbo.T", "IX_A", rebuild ? 60 : 8)
        };

        await Assert.ThrowsAsync<InvalidOperationException>(() => rebuild
            ? modulo.ReconstruirTodosAcimaDoLimiarAsync(lista, mensagens: mensagens)
            : modulo.ReorganizarTodosNoLimiarAsync(lista, mensagens: mensagens));

        Assert.Single(mensagens.Linhas, m => m.StartsWith("FALHA ao"));
    }

    /// <summary>Com a maior acima de 30%, o índice não é também reorganizado pela linha menor.</summary>
    [Fact]
    public async Task Reorganize_NaoPegaIndiceCujaMaiorFragmentacaoPassaDe30()
    {
        var modulo = new Modulo_Indices(new Conectar_SQL());
        var mensagens = new Mensagens();

        await modulo.ReorganizarTodosNoLimiarAsync(
            new[] { Linha("dbo.T", "IX_A", 80), Linha("dbo.T", "IX_A", 10) }, mensagens: mensagens);

        Assert.StartsWith("Nenhum índice", Assert.Single(mensagens.Linhas));
    }

    // Progress<T> entrega fora de ordem e depois; aqui a entrega é na hora.
    private sealed class Mensagens : IProgress<string>
    {
        public List<string> Linhas { get; } = new();

        public void Report(string value) => Linhas.Add(value);
    }
}
