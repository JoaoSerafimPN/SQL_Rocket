using System.Runtime.InteropServices;
using System.Text;

namespace FerramentasDBA.UI.Controls;

/// <summary>
/// Evita dica solta por cima do programa depois que o que a abriu saiu da tela.
/// A dica de célula (do mouse ou do teclado) e a do diagrama do plano não se
/// fecham sozinhas quando a página é trocada.
/// </summary>
internal static class DicasAbertas
{
    private const int TTM_POP = 0x041C; // WM_USER + 28: fecha a dica aberta.

    private delegate bool Janela(IntPtr janela, IntPtr parametro);

    [DllImport("user32.dll")]
    private static extern bool EnumThreadWindows(uint thread, Janela acao, IntPtr parametro);

    [DllImport("kernel32.dll")]
    private static extern uint GetCurrentThreadId();

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(IntPtr janela, StringBuilder nome, int tamanho);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr janela);

    [DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr janela, int mensagem, IntPtr w, IntPtr l);

    /// <summary>Fecha todas as dicas visíveis do programa. Chamar na thread da tela.</summary>
    public static void FecharTodas() =>
        EnumThreadWindows(GetCurrentThreadId(), (janela, _) =>
        {
            var classe = new StringBuilder(100);
            GetClassName(janela, classe, classe.Capacity);
            // No WinForms a classe é "WindowsForms10.tooltips_class32...".
            if (classe.ToString().Contains("tooltips_class32", StringComparison.Ordinal) && IsWindowVisible(janela))
            {
                SendMessage(janela, TTM_POP, IntPtr.Zero, IntPtr.Zero);
            }

            return true;
        }, IntPtr.Zero);

    /// <summary>Liga ou desliga as dicas de célula de todas as grades da página.</summary>
    public static void Ligar(Control pagina, bool ligadas)
    {
        if (pagina is DataGridView grade)
        {
            grade.ShowCellToolTips = ligadas;
        }

        foreach (Control filho in pagina.Controls)
        {
            Ligar(filho, ligadas);
        }
    }
}
