namespace FerramentasDBA.Classes.Models;

/// <summary>
/// Ambiente do servidor conectado, escolhido pelo usuário na tela de login.
///
/// Gravado como número no arquivo de conexões: não reordene os valores. O zero é
/// "não informada" para que conexões salvas antes deste campo não virem
/// Desenvolvimento sem ninguém ter escolhido.
/// </summary>
public enum ClassificacaoConexao
{
    NaoInformada = 0,
    Desenvolvimento = 1,
    Homologacao = 2,
    Producao = 3
}
