using FerramentasDBA.Classes.Infraestrutura;
using FerramentasDBA.Classes.Models;

namespace FerramentasDBA.UI.Controls;

/// <summary>
/// Pergunta feita antes de uma operação que apaga ou altera dados. Fora de
/// Produção é o Sim/Não de sempre; em Produção é preciso digitar o nome do banco.
/// </summary>
internal static class ConfirmacaoDestrutiva
{
    /// <summary>
    /// Sim/Não com o servidor e o banco no alto e "Não" como padrão, em qualquer
    /// ambiente. <paramref name="banco"/> nulo quer dizer ação no nível do servidor.
    /// Com <paramref name="destaque"/>, a janela tem barra vermelha e esse texto no
    /// título; Esc e X valem "Não".
    /// </summary>
    public static bool Perguntar(IWin32Window? dono, ConnectionSettings? conexao, string? banco, string mensagem,
        string titulo, string? destaque = null)
    {
        var texto = $"{ConfirmacaoBanco.Cabecalho(conexao?.ServerName, banco)}\n\n{mensagem}";
        if (destaque is null)
        {
            return MessageBox.Show(dono, texto, titulo, MessageBoxButtons.YesNo, MessageBoxIcon.Warning,
                MessageBoxDefaultButton.Button2) == DialogResult.Yes;
        }

        var pagina = new TaskDialogPage
        {
            Caption = titulo,
            Heading = destaque,
            Text = texto,
            Icon = TaskDialogIcon.ShieldErrorRedBar,
            Buttons = { TaskDialogButton.Yes, TaskDialogButton.No },
            DefaultButton = TaskDialogButton.No,
            AllowCancel = true
        };
        var escolhido = dono is null ? TaskDialog.ShowDialog(pagina) : TaskDialog.ShowDialog(dono, pagina);
        return escolhido == TaskDialogButton.Yes;
    }

    /// <summary>
    /// Devolve true só quando o usuário confirmar. <paramref name="banco"/> tem de
    /// ser o mesmo que será usado na execução. <paramref name="exigirNome"/> pede o nome
    /// do banco mesmo que a conexão não seja Produção (regra mais rígida do Comparador).
    /// </summary>
    public static bool Confirmar(IWin32Window? dono, ConnectionSettings? conexao, string? banco, string mensagem, string titulo,
        bool exigirNome = false)
    {
        if (!exigirNome && conexao?.EhProducao != true)
        {
            return Perguntar(dono, conexao, banco, mensagem, titulo);
        }

        if (string.IsNullOrWhiteSpace(banco))
        {
            MessageBox.Show(dono, "Escolha o banco de dados antes de continuar. Em Produção, é preciso confirmar o nome dele.",
                titulo, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return false;
        }

        var area = (dono is Control controle ? Screen.FromControl(controle) : Screen.PrimaryScreen!).WorkingArea.Size;
        int dpi;
        using (var tela = Graphics.FromHwnd(IntPtr.Zero))
        {
            dpi = (int)tela.DpiX;
        }

        var (janela, caixa) = CriarJanelaProducao(conexao?.ServerName, banco, mensagem, titulo, dpi, area);
        using (janela)
        {
            return janela.ShowDialog(dono) == DialogResult.OK && ConfirmacaoBanco.NomeConfere(banco, caixa.Text);
        }
    }

    /// <summary>
    /// A janela de Produção. A mensagem rola; a faixa no alto e, embaixo, a caixa e os
    /// botões ficam sempre à vista. <paramref name="dpi"/> e <paramref name="area"/> são
    /// os da tela em uso; vêm de fora para dar para simular outra escala ou tela menor.
    /// </summary>
    private static (Form Janela, TextBox Caixa) CriarJanelaProducao(
        string? servidor, string banco, string mensagem, string titulo, int dpi, Size area)
    {
        int Px(int n) => n * dpi / 96;

        var janela = new Form
        {
            Text = titulo,
            FormBorderStyle = FormBorderStyle.FixedDialog,
            StartPosition = FormStartPosition.CenterParent,
            MinimizeBox = false,
            MaximizeBox = false,
            ShowInTaskbar = false,
            AutoScaleMode = AutoScaleMode.None
        };
        // Fonte em pontos já segue a escala do Windows; o fator só difere de 1 ao simular outra.
        var escala = dpi / (float)janela.DeviceDpi;
        Font Fonte(float pontos, FontStyle estilo = FontStyle.Regular) => new("Segoe UI", pontos * escala, estilo);
        janela.Font = Fonte(9F);

        var largura = Px(460);
        var margem = Px(16);

        // UseMnemonic = false: senão um "&" no nome do servidor ou do banco some.
        Label Rotulo(string texto) => new()
        {
            Text = texto, AutoSize = true, MaximumSize = new Size(largura, 0), UseMnemonic = false,
            Margin = new Padding(0, 0, 0, Px(10))
        };

        FlowLayoutPanel Bloco(DockStyle lado, Padding borda, params Control[] filhos)
        {
            var bloco = new FlowLayoutPanel
            {
                Dock = lado, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = borda
            };
            bloco.Controls.AddRange(filhos);
            return bloco;
        }

        var faixa = new Label
        {
            Text = "PRODUÇÃO", Size = new Size(largura, Px(30)), BackColor = Color.FromArgb(200, 40, 40), ForeColor = Color.White,
            Font = Fonte(10F, FontStyle.Bold), TextAlign = ContentAlignment.MiddleCenter, Margin = new Padding(0, 0, 0, Px(10))
        };
        var nomeBanco = Rotulo(banco);
        nomeBanco.Font = Fonte(10F, FontStyle.Bold);
        var caixa = new TextBox { Width = largura, Margin = new Padding(0, 0, 0, Px(12)) };

        Button Botao(string texto, DialogResult resultado) =>
            new() { Text = texto, DialogResult = resultado, Size = new Size(Px(96), Px(30)) };
        var executar = Botao("Executar", DialogResult.OK);
        executar.Enabled = false;
        var cancelar = Botao("Cancelar", DialogResult.Cancel);
        var botoes = new FlowLayoutPanel
        {
            FlowDirection = FlowDirection.RightToLeft, MinimumSize = new Size(largura, 0), AutoSize = true, Margin = new Padding(0)
        };
        botoes.Controls.AddRange(new Control[] { cancelar, executar });

        caixa.TextChanged += (_, _) => executar.Enabled = ConfirmacaoBanco.NomeConfere(banco, caixa.Text);

        var topo = Bloco(DockStyle.Top, new Padding(margem, margem, margem, 0), faixa, Rotulo($"Servidor: {servidor}"));
        var rodape = Bloco(DockStyle.Bottom, new Padding(margem, 0, margem, margem),
            Rotulo("Para confirmar, digite o nome do banco de dados:"), nomeBanco, caixa, botoes);

        var texto = new TextBox
        {
            Multiline = true, ReadOnly = true, BorderStyle = BorderStyle.None, TabStop = false,
            Font = janela.Font, Width = largura, MaxLength = 0, Text = mensagem.ReplaceLineEndings("\r\n")
        };
        var meio = new Panel { Dock = DockStyle.Fill, Padding = new Padding(margem, 0, margem, Px(10)) };

        // Altura natural da mensagem, já com as quebras de linha da largura usada.
        var linhas = texto.GetLineFromCharIndex(texto.TextLength) + 1;
        var alturaTexto = linhas * TextRenderer.MeasureText("Ag", texto.Font).Height + Px(4);
        var largo = new Size(largura + 2 * margem, 0);
        var fixo = topo.GetPreferredSize(largo).Height + rodape.GetPreferredSize(largo).Height + meio.Padding.Vertical;
        // Os 48 são a barra de título e as bordas.
        var altura = Math.Min(fixo + alturaTexto, area.Height - Px(48));
        if (altura < fixo + alturaTexto)
        {
            texto.ScrollBars = ScrollBars.Vertical;
            texto.TabStop = true; // para rolar pelo teclado
        }

        texto.Dock = DockStyle.Fill;
        texto.TabIndex = 0;
        meio.Controls.Add(texto);

        janela.ClientSize = new Size(largo.Width, altura);
        // O preenchimento entra primeiro para o alto e o rodapé terem prioridade no espaço.
        janela.Controls.AddRange(new Control[] { meio, topo, rodape });
        // Ordem do Tab: caixa e botões antes de voltar à mensagem.
        rodape.TabIndex = 0;
        meio.TabIndex = 1;
        janela.AcceptButton = executar;
        janela.CancelButton = cancelar;
        janela.ActiveControl = caixa;

        return (janela, caixa);
    }
}
