namespace FerramentasDBA.Classes.Infraestrutura;

/// <summary>
/// Pasta do usuário onde o programa pode gravar. Instalado em "Arquivos de
/// Programas", o usuário comum não tem permissão de escrita ao lado do .exe.
/// </summary>
public static class PastaDados
{
    public static string Raiz => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SQL Rocket");

    public static string Logs => Path.Combine(Raiz, "logs");

    /// <summary>
    /// Acrescenta um erro ao log do mês. Devolve o caminho do arquivo, ou null
    /// se não foi possível gravar (nunca lança: é chamado ao tratar outro erro).
    /// </summary>
    public static string? RegistrarErro(string detalhe, string? pasta = null)
    {
        try
        {
            pasta ??= Logs;
            Directory.CreateDirectory(pasta);
            var caminho = Path.Combine(pasta, $"erros-{DateTime.Now:yyyy-MM}.log");
            File.AppendAllText(caminho,
                $"===== {DateTime.Now:yyyy-MM-dd HH:mm:ss} ====={Environment.NewLine}{detalhe}{Environment.NewLine}{Environment.NewLine}");
            return caminho;
        }
        catch
        {
            return null;
        }
    }
}
