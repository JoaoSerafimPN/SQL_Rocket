using FerramentasDBA.Classes.Infraestrutura;
using FerramentasDBA.Classes.Models;

namespace FerramentasDBA.UI.Controls;

/// <summary>
/// Pergunta feita antes de uma operação que apaga ou altera dados. Fora de
/// Produção é o Sim/Não de sempre; em Produção é preciso digitar o nome do banco.
/// </summary>
internal static class ConfirmacaoDestrutiva
{
    private const int Largura = 460;

    /// <summary>
    /// Devolve true só quando o usuário confirmar. <paramref name="banco"/> tem de
    /// ser o mesmo que será usado na execução.
    /// </summary>
    public static bool Confirmar(IWin32Window? dono, ConnectionSettings? conexao, string? banco, string mensagem, string titulo)
    {
        if (conexao?.EhProducao != true)
        {
            return MessageBox.Show(dono, mensagem, titulo, MessageBoxButtons.YesNo, MessageBoxIcon.Warning,
                MessageBoxDefaultButton.Button2) == DialogResult.Yes;
        }

        if (string.IsNullOrWhiteSpace(banco))
        {
            MessageBox.Show(dono, "Escolha o banco de dados antes de continuar. Em Produção, é preciso confirmar o nome dele.",
                titulo, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return false;
        }

        using var janela = new Form
        {
            Text = titulo,
            FormBorderStyle = FormBorderStyle.FixedDialog,
            StartPosition = FormStartPosition.CenterParent,
            MinimizeBox = false,
            MaximizeBox = false,
            ShowInTaskbar = false,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Font = new Font("Segoe UI", 9F)
        };

        var painel = new FlowLayoutPanel
        {
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Padding = new Padding(16)
        };

        // UseMnemonic = false: senão um "&" no nome do servidor ou do banco some.
        Label Rotulo(string texto) => new()
        {
            Text = texto, AutoSize = true, MaximumSize = new Size(Largura, 0), UseMnemonic = false,
            Margin = new Padding(0, 0, 0, 10)
        };

        var faixa = new Label
        {
            Text = "PRODUÇÃO", Size = new Size(Largura, 30), BackColor = Color.FromArgb(200, 40, 40), ForeColor = Color.White,
            Font = new Font("Segoe UI", 10F, FontStyle.Bold), TextAlign = ContentAlignment.MiddleCenter, Margin = new Padding(0, 0, 0, 10)
        };
        var nomeBanco = Rotulo(banco);
        nomeBanco.Font = new Font("Segoe UI", 10F, FontStyle.Bold);
        var caixa = new TextBox { Width = Largura, Margin = new Padding(0, 0, 0, 12) };

        var executar = new Button { Text = "Executar", DialogResult = DialogResult.OK, Enabled = false, Size = new Size(96, 30) };
        var cancelar = new Button { Text = "Cancelar", DialogResult = DialogResult.Cancel, Size = new Size(96, 30) };
        var botoes = new FlowLayoutPanel
        {
            FlowDirection = FlowDirection.RightToLeft, MinimumSize = new Size(Largura, 0), AutoSize = true, Margin = new Padding(0)
        };
        botoes.Controls.AddRange(new Control[] { cancelar, executar });

        caixa.TextChanged += (_, _) => executar.Enabled = ConfirmacaoBanco.NomeConfere(banco, caixa.Text);

        painel.Controls.AddRange(new Control[]
        {
            faixa, Rotulo($"Servidor: {conexao.ServerName}"), Rotulo(mensagem),
            Rotulo("Para confirmar, digite o nome do banco de dados:"), nomeBanco, caixa, botoes
        });
        janela.Controls.Add(painel);
        janela.AcceptButton = executar;
        janela.CancelButton = cancelar;
        janela.ActiveControl = caixa;

        return janela.ShowDialog(dono) == DialogResult.OK && ConfirmacaoBanco.NomeConfere(banco, caixa.Text);
    }
}
