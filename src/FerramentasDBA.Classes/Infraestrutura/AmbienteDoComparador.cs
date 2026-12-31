using FerramentasDBA.Classes.Models;

namespace FerramentasDBA.Classes.Infraestrutura;

/// <summary>
/// Ambiente dos dois lados do Comparador. Quando o mesmo servidor tem duas marcas,
/// vale a regra mais rígida. <paramref name="MesmoServidor"/> nulo quer dizer
/// "não deu para saber", e é tratado como se pudesse ser o mesmo.
/// </summary>
public sealed record AmbienteDoComparador(
    ClassificacaoConexao Principal, ClassificacaoConexao Destino, bool? MesmoServidor)
{
    /// <summary>Compara o nome que cada SQL Server dá a si mesmo (<c>SERVERPROPERTY('ServerName')</c>).</summary>
    public static bool? Mesmo(string? a, string? b) =>
        string.IsNullOrWhiteSpace(a) || string.IsNullOrWhiteSpace(b)
            ? null
            : string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    /// <summary>A confirmação deve pedir o nome do banco para alterar este lado?</summary>
    public bool ExigeNome(bool alteraDestino)
    {
        var (alterado, outro) = alteraDestino ? (Destino, Principal) : (Principal, Destino);
        return alterado is ClassificacaoConexao.Producao or ClassificacaoConexao.NaoInformada
            || (MesmoServidor != false && outro == ClassificacaoConexao.Producao);
    }

    /// <summary>Nulo quando as marcas são iguais ou o servidor é outro.</summary>
    public string? Aviso
    {
        get
        {
            if (Principal == Destino || MesmoServidor == false)
            {
                return null;
            }

            var producao = Principal == ClassificacaoConexao.Producao || Destino == ClassificacaoConexao.Producao;
            var inicio = MesmoServidor == true
                ? "O outro servidor é o mesmo da conexão principal"
                : "Não deu para conferir se o outro servidor é o mesmo da conexão principal";
            var fim = !producao ? "Confira qual está certo."
                : MesmoServidor == true ? "Vale a regra de Produção nos dois sentidos."
                : "Por segurança, vale a regra de Produção nos dois sentidos.";
            return $"{inicio}, e os ambientes são diferentes ({Nome(Principal)} e {Nome(Destino)}). {fim}";
        }
    }

    private static string Nome(ClassificacaoConexao classificacao) => classificacao switch
    {
        ClassificacaoConexao.Desenvolvimento => "Desenvolvimento",
        ClassificacaoConexao.Homologacao => "Homologação",
        ClassificacaoConexao.Producao => "Produção",
        _ => "não informado"
    };
}
