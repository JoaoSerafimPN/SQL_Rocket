using FerramentasDBA.Classes.Models;

namespace FerramentasDBA.Classes.Infraestrutura;

/// <summary>
/// O que a pessoa informou sobre o "outro servidor" do Comparador, e as regras do formulário.
/// </summary>
/// <remarks>
/// A senha fica de fora de propósito: o texto automático de um <c>record</c> mostra
/// todos os campos, e ele pode acabar numa mensagem ou num log.
/// </remarks>
public sealed record OutroServidor(
    string Servidor,
    string Banco,
    string Usuario,
    ClassificacaoConexao Classificacao,
    TipoAutenticacao TipoAutenticacao,
    bool ConfiarCertificado,
    bool DeConexaoSalva)
{
    /// <summary>Formulário em branco: autenticação do SQL Server, certificado validado e sem ambiente.</summary>
    public static OutroServidor Vazio { get; } = new(
        string.Empty, string.Empty, string.Empty, ClassificacaoConexao.NaoInformada,
        TipoAutenticacao.SqlServerAuthentication, ConfiarCertificado: false, DeConexaoSalva: false);

    /// <summary>Os dados de uma conexão salva. Ambiente desconhecido vira "não informada", como no login.</summary>
    public static OutroServidor DeSalva(ConexaoSalvaDto salva) => new(
        salva.ServerName,
        salva.InitialDatabase ?? string.Empty,
        salva.UsuarioLogin ?? string.Empty,
        Enum.IsDefined(salva.Classificacao) ? salva.Classificacao : ClassificacaoConexao.NaoInformada,
        salva.TipoAutenticacao,
        salva.ConfiarCertificadoServidor,
        DeConexaoSalva: true);

    /// <summary>
    /// Mudar o servidor desfaz o ambiente e tudo o que veio da conexão salva: certificado
    /// e autenticação voltam ao padrão. A senha guardada é apagada pela tela.
    /// </summary>
    public OutroServidor ComServidor(string servidor) => servidor == Servidor
        ? this
        : this with
        {
            Servidor = servidor,
            Classificacao = ClassificacaoConexao.NaoInformada,
            TipoAutenticacao = TipoAutenticacao.SqlServerAuthentication,
            ConfiarCertificado = false,
            DeConexaoSalva = false
        };

    /// <summary>Nulo quando dá para comparar.</summary>
    public string? MotivoParaRecusar()
    {
        if (string.IsNullOrWhiteSpace(Servidor) || string.IsNullOrWhiteSpace(Banco)
            || (TipoAutenticacao == TipoAutenticacao.SqlServerAuthentication && string.IsNullOrWhiteSpace(Usuario)))
        {
            return "Preencha servidor, banco de dados e usuário do outro local.";
        }

        return Classificacao == ClassificacaoConexao.NaoInformada
            ? "Escolha o ambiente do outro servidor (Desenvolvimento, Homologação ou Produção)."
            : null;
    }

    public ConnectionSettings ParaConexao(string? senha)
    {
        var windows = TipoAutenticacao == TipoAutenticacao.WindowsAuthentication;
        return new ConnectionSettings
        {
            ServerName = Servidor.Trim(),
            InitialDatabase = Banco.Trim(),
            TipoAutenticacao = TipoAutenticacao,
            UsuarioLogin = windows ? null : Usuario.Trim(),
            Senha = windows ? null : senha,
            ConfiarCertificadoServidor = ConfiarCertificado,
            Classificacao = Classificacao
        };
    }
}
