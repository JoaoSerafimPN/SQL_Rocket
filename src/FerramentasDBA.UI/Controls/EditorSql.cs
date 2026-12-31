using System.ComponentModel;
using System.Runtime.InteropServices;
using FerramentasDBA.Classes.Consulta;

namespace FerramentasDBA.UI.Controls;

/// <summary>
/// Caixa de texto para T-SQL com números de linha, palavras coloridas e
/// desfazer/refazer. Só edita texto: não conhece conexão nem execução.
/// </summary>
public sealed class EditorSql : Panel
{
    private const int LimiteParaColorir = 300_000;
    private const int MaximoDesfazer = 300;

    private static readonly Font FonteCodigo = new("Consolas", 11F);
    private static readonly Color CorTexto = Color.FromArgb(30, 41, 59);
    private static readonly Color CorChave = Color.FromArgb(0, 70, 200);
    private static readonly Color CorFuncao = Color.FromArgb(180, 0, 140);
    private static readonly Color CorString = Color.FromArgb(180, 40, 30);
    private static readonly Color CorComentario = Color.FromArgb(0, 120, 60);

    private readonly CaixaTexto _texto;
    private readonly Regua _regua;
    private readonly System.Windows.Forms.Timer _timerColorir = new() { Interval = 150 };

    // O desfazer nativo do RichTextBox também desfaz mudança de COR, então
    // cada Ctrl+Z só tiraria o colorido. Por isso há um histórico próprio.
    private readonly List<(string Texto, int Cursor)> _desfazer = new();
    private readonly List<(string Texto, int Cursor)> _refazer = new();
    private (string Texto, int Cursor) _ultimo = (string.Empty, 0);
    private DateTime _ultimaEdicao = DateTime.MinValue;
    private bool _alterandoPorCodigo;

    private readonly ListaSugestoes _lista = new() { Visible = false };
    private int _inicioPalavra;
    private int _pedidoSugestao;
    private char? _teclaDigitada;

    public EditorSql()
    {
        BackColor = Color.White;
        BorderStyle = BorderStyle.FixedSingle;

        _texto = new CaixaTexto
        {
            Dock = DockStyle.Fill,
            Font = FonteCodigo,
            ForeColor = CorTexto,
            BackColor = Color.White,
            BorderStyle = BorderStyle.None,
            AcceptsTab = true,
            WordWrap = false,
            DetectUrls = false,
            HideSelection = false,
            ScrollBars = RichTextBoxScrollBars.Both,
            MaxLength = int.MaxValue
        };
        _regua = new Regua(_texto) { Dock = DockStyle.Left, Width = 48 };

        Controls.Add(_lista);
        Controls.Add(_texto);
        Controls.Add(_regua);

        _texto.TextChanged += (_, _) => AoMudarTexto();
        _texto.VScroll += (_, _) =>
        {
            FecharSugestoes();
            AgendarColorir();
        };
        _texto.KeyPress += (_, e) => _teclaDigitada = e.KeyChar;
        _texto.MouseDown += (_, _) => FecharSugestoes();
        _texto.LostFocus += (_, _) =>
        {
            if (!_lista.Focused)
            {
                FecharSugestoes();
            }
        };
        _lista.Escolhido += (_, _) => AceitarSugestao();
        _texto.Resize += (_, _) => AgendarColorir();
        _texto.SelectionChanged += (_, _) =>
        {
            if (!_alterandoPorCodigo)
            {
                _regua.Invalidate();
                CursorMudou?.Invoke(this, EventArgs.Empty);
            }
        };
        _texto.AoTeclar = TratarTecla;
        _timerColorir.Tick += (_, _) =>
        {
            // Recolorir mexe na seleção: com o botão do mouse pressionado isso
            // interromperia quem está selecionando texto.
            if (MouseButtons == MouseButtons.None)
            {
                _timerColorir.Stop();
                ColorirAreaVisivel();
            }
        };
    }

    public event EventHandler? CursorMudou;

    /// <summary>
    /// Fornece as sugestões para o texto e a posição do cursor. Devolve null
    /// quando não há o que sugerir ali.
    /// </summary>
    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Func<string, int, Task<(int Inicio, IReadOnlyList<SugestaoSql> Itens)?>>? BuscarSugestoes { get; set; }

    /// <summary>O usuário (ou <see cref="Substituir"/>) mudou o texto.</summary>
    public event EventHandler? TextoEditado;

    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string Script => _texto.Text;

    public string TextoSelecionado => _texto.SelectedText;

    public int LinhaDaSelecao => _texto.GetLineFromCharIndex(_texto.SelectionStart) + 1;

    public (int Linha, int Coluna) PosicaoCursor
    {
        get
        {
            var linha = _texto.GetLineFromCharIndex(_texto.SelectionStart);
            return (linha + 1, _texto.SelectionStart - _texto.GetFirstCharIndexFromLine(linha) + 1);
        }
    }

    /// <summary>Carrega um texto novo e esquece o histórico de desfazer.</summary>
    public void Carregar(string texto)
    {
        DefinirTexto(NormalizarQuebras(texto), 0);
        _desfazer.Clear();
        _refazer.Clear();
    }

    /// <summary>Troca o texto inteiro, podendo ser desfeito com Ctrl+Z.</summary>
    public void Substituir(string texto)
    {
        GuardarParaDesfazer(forcar: true);
        DefinirTexto(NormalizarQuebras(texto), Math.Min(_texto.SelectionStart, texto.Length));
        TextoEditado?.Invoke(this, EventArgs.Empty);
    }

    public void InserirNoCursor(string texto)
    {
        _ultimaEdicao = DateTime.MinValue;
        _texto.SelectedText = NormalizarQuebras(texto);
        _texto.Focus();
    }

    public void AcrescentarNoFim(string texto)
    {
        _texto.Select(_texto.TextLength, 0);
        var separador = _texto.TextLength == 0 ? string.Empty : _texto.Text.EndsWith('\n') ? "\n" : "\n\n";
        InserirNoCursor(separador + texto);
    }

    public void IrParaLinha(int linha)
    {
        var indice = Math.Clamp(linha - 1, 0, Math.Max(0, _texto.GetLineFromCharIndex(_texto.TextLength)));
        var inicio = _texto.GetFirstCharIndexFromLine(indice);
        if (inicio >= 0)
        {
            // Só o cursor, sem selecionar: o F5 executa apenas o trecho
            // selecionado, e uma linha solta poderia ser um DELETE cujo
            // WHERE está na linha de baixo.
            _texto.Select(inicio, 0);
            _texto.ScrollToCaret();
        }

        _texto.Focus();
    }

    public void Focar() => _texto.Focus();

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _timerColorir.Dispose();
        }

        base.Dispose(disposing);
    }

    private static string NormalizarQuebras(string texto) => texto.Replace("\r\n", "\n").Replace('\r', '\n');

    // ----------------------------------------------------------------
    // Edição
    // ----------------------------------------------------------------

    private void AoMudarTexto()
    {
        AgendarColorir();
        _regua.AjustarLargura();
        if (_alterandoPorCodigo)
        {
            return;
        }

        GuardarParaDesfazer(forcar: false);
        _refazer.Clear();
        _ultimo = (_texto.Text, _texto.SelectionStart);
        TextoEditado?.Invoke(this, EventArgs.Empty);

        // Só digitação abre a lista; colar ou inserir por botão, não.
        var tecla = _teclaDigitada;
        _teclaDigitada = null;
        if (tecla is { } c && (char.IsLetterOrDigit(c) || c is '.' or '_' or '[' || (c == '\b' && _lista.Visible)))
        {
            _ = MostrarSugestoesAsync(pedido: false);
        }
        else
        {
            FecharSugestoes();
        }
    }

    // ----------------------------------------------------------------
    // Sugestões
    // ----------------------------------------------------------------

    private async Task MostrarSugestoesAsync(bool pedido)
    {
        if (BuscarSugestoes is null)
        {
            return;
        }

        // A busca das colunas pode ir ao servidor: se a pessoa continuou
        // digitando, só vale a resposta do último pedido.
        var numero = ++_pedidoSugestao;
        var cursor = _texto.SelectionStart;
        var resposta = await BuscarSugestoes(_texto.Text, cursor);
        if (IsDisposed || numero != _pedidoSugestao || cursor != _texto.SelectionStart || !_texto.Focused)
        {
            return;
        }

        var digitado = resposta is { } r ? _texto.Text[r.Inicio..cursor] : string.Empty;
        var depoisDePonto = resposta is { } p && p.Inicio > 0 && _texto.Text[p.Inicio - 1] == '.';
        if (resposta is not { Itens.Count: > 0 } sugestoes || (!pedido && digitado.Length < 2 && !depoisDePonto) ||
            (!pedido && sugestoes.Itens.Count == 1 && sugestoes.Itens[0].Texto.Equals(digitado, StringComparison.OrdinalIgnoreCase)))
        {
            FecharSugestoes();
            return;
        }

        _inicioPalavra = sugestoes.Inicio;
        _lista.Preencher(sugestoes.Itens);

        var posicao = _texto.GetPositionFromCharIndex(sugestoes.Inicio);
        var abaixo = posicao.Y + FonteCodigo.Height + 4;
        var espacoAbaixo = ClientSize.Height - abaixo;
        var altura = Math.Min(_lista.AlturaIdeal, Math.Max(80, Math.Max(espacoAbaixo, posicao.Y - 4)));
        var topo = espacoAbaixo >= altura || espacoAbaixo >= posicao.Y ? abaixo : posicao.Y - altura - 2;
        var esquerda = Math.Clamp(_texto.Left + posicao.X, 0, Math.Max(0, ClientSize.Width - _lista.Width - 20));
        _lista.SetBounds(esquerda, Math.Max(0, topo), _lista.Width, altura);
        _lista.Visible = true;
        _lista.BringToFront();
    }

    private void FecharSugestoes()
    {
        _pedidoSugestao++;
        _lista.Visible = false;
    }

    private void AceitarSugestao()
    {
        if (_lista.Selecionada is not { } sugestao || _texto.SelectionStart < _inicioPalavra)
        {
            FecharSugestoes();
            return;
        }

        FecharSugestoes();
        _ultimaEdicao = DateTime.MinValue;
        _texto.Select(_inicioPalavra, _texto.SelectionStart - _inicioPalavra);
        _texto.SelectedText = sugestao.Texto;
        _texto.Focus();
    }

    // Teclas que, com a lista aberta, são da lista e não do texto.
    private bool TratarTeclaDaLista(Keys tecla)
    {
        switch (tecla)
        {
            case Keys.Up:
                _lista.Mover(-1);
                return true;
            case Keys.Down:
                _lista.Mover(1);
                return true;
            case Keys.PageUp:
                _lista.Mover(-8);
                return true;
            case Keys.PageDown:
                _lista.Mover(8);
                return true;
            case Keys.Escape:
                FecharSugestoes();
                return true;
            case Keys.Tab:
                AceitarSugestao();
                return true;
            case Keys.Enter:
                // A palavra já está completa: o Enter é para mudar de linha.
                if (_lista.Selecionada is { } s && _texto.Text[_inicioPalavra..Math.Max(_inicioPalavra, _texto.SelectionStart)]
                        .Equals(s.Texto, StringComparison.OrdinalIgnoreCase))
                {
                    FecharSugestoes();
                    return false;
                }

                AceitarSugestao();
                return true;
            case Keys.Left or Keys.Right or Keys.Home or Keys.End:
                FecharSugestoes();
                return false;
            default:
                return false;
        }
    }

    // Digitação seguida vira um passo só; pausa de 1 segundo começa outro.
    private void GuardarParaDesfazer(bool forcar)
    {
        var agora = DateTime.UtcNow;
        if (forcar || (agora - _ultimaEdicao).TotalSeconds > 1)
        {
            _desfazer.Add(_ultimo);
            if (_desfazer.Count > MaximoDesfazer)
            {
                _desfazer.RemoveAt(0);
            }
        }

        _ultimaEdicao = forcar ? DateTime.MinValue : agora;
    }

    private void MoverHistorico(List<(string Texto, int Cursor)> origem, List<(string Texto, int Cursor)> destino)
    {
        if (origem.Count == 0)
        {
            return;
        }

        destino.Add((_texto.Text, _texto.SelectionStart));
        var (texto, cursor) = origem[^1];
        origem.RemoveAt(origem.Count - 1);
        DefinirTexto(texto, cursor);
        _ultimaEdicao = DateTime.MinValue;
        TextoEditado?.Invoke(this, EventArgs.Empty);
    }

    private void DefinirTexto(string texto, int cursor)
    {
        FecharSugestoes();
        _alterandoPorCodigo = true;
        try
        {
            _texto.Text = texto;
            _texto.Select(Math.Clamp(cursor, 0, _texto.TextLength), 0);
            _texto.ScrollToCaret();
            _ultimo = (_texto.Text, _texto.SelectionStart);
        }
        finally
        {
            _alterandoPorCodigo = false;
        }

        AgendarColorir();
        _regua.Invalidate();
        CursorMudou?.Invoke(this, EventArgs.Empty);
    }

    private bool TratarTecla(Keys tecla)
    {
        _teclaDigitada = null;
        if (_lista.Visible && TratarTeclaDaLista(tecla))
        {
            return true;
        }

        switch (tecla)
        {
            case Keys.Control | Keys.Space:
                _ = MostrarSugestoesAsync(pedido: true);
                return true;

            case Keys.Control | Keys.Z:
                MoverHistorico(_desfazer, _refazer);
                return true;

            case Keys.Control | Keys.Y:
            case Keys.Control | Keys.Shift | Keys.Z:
                MoverHistorico(_refazer, _desfazer);
                return true;

            case Keys.Control | Keys.V:
            case Keys.Shift | Keys.Insert:
                // Cola só o texto: do contrário viriam fontes e cores da origem.
                if (Clipboard.ContainsText())
                {
                    InserirNoCursor(Clipboard.GetText());
                }

                return true;

            case Keys.Tab when _texto.SelectionLength == 0:
                _texto.SelectedText = "    ";
                return true;

            // Alinhamento, negrito etc. do RichTextBox não fazem sentido aqui.
            case Keys.Control | Keys.R:
            case Keys.Control | Keys.J:
            case Keys.Control | Keys.I:
                return true;

            default:
                return false;
        }
    }

    // ----------------------------------------------------------------
    // Cores
    // ----------------------------------------------------------------

    private void AgendarColorir()
    {
        if (_alterandoPorCodigo && !_texto.IsHandleCreated)
        {
            return;
        }

        _timerColorir.Stop();
        _timerColorir.Start();
        _regua.Invalidate();
    }

    // Só a parte visível: colorir um script grande inteiro travaria a digitação.
    private void ColorirAreaVisivel()
    {
        if (!_texto.IsHandleCreated || _texto.TextLength is 0 or > LimiteParaColorir)
        {
            return;
        }

        var inicio = _texto.GetFirstCharIndexFromLine(
            _texto.GetLineFromCharIndex(_texto.GetCharIndexFromPosition(new Point(0, 0))));
        var ultimaLinha = _texto.GetLineFromCharIndex(_texto.GetCharIndexFromPosition(new Point(0, _texto.ClientSize.Height)));
        var fim = _texto.GetFirstCharIndexFromLine(ultimaLinha + 1);
        if (fim < 0)
        {
            fim = _texto.TextLength;
        }

        var selecao = (_texto.SelectionStart, _texto.SelectionLength);
        var rolagem = new Point();
        _alterandoPorCodigo = true;
        SendMessage(_texto.Handle, WmSetRedraw, IntPtr.Zero, IntPtr.Zero);
        SendMessage(_texto.Handle, EmGetScrollPos, IntPtr.Zero, ref rolagem);
        try
        {
            _texto.Select(inicio, fim - inicio);
            _texto.SelectionColor = CorTexto;

            foreach (var token in LeitorTSql.LerTokens(_texto.Text))
            {
                if (token.Fim <= inicio)
                {
                    continue;
                }

                if (token.Inicio >= fim)
                {
                    break;
                }

                if (CorDoToken(token) is { } cor)
                {
                    var de = Math.Max(token.Inicio, inicio);
                    _texto.Select(de, Math.Min(token.Fim, fim) - de);
                    _texto.SelectionColor = cor;
                }
            }
        }
        finally
        {
            _texto.Select(selecao.SelectionStart, selecao.SelectionLength);
            SendMessage(_texto.Handle, EmSetScrollPos, IntPtr.Zero, ref rolagem);
            SendMessage(_texto.Handle, WmSetRedraw, new IntPtr(1), IntPtr.Zero);
            _alterandoPorCodigo = false;
            _texto.Invalidate();
            _regua.Invalidate();
        }
    }

    private static Color? CorDoToken(TokenSql token) => token.Tipo switch
    {
        TipoTokenSql.Comentario => CorComentario,
        TipoTokenSql.Texto => CorString,
        TipoTokenSql.Palavra when PalavrasTSql.EhPalavraChave(token.Valor) => CorChave,
        TipoTokenSql.Palavra when PalavrasTSql.EhFuncao(token.Valor) => CorFuncao,
        _ => null
    };

    private const int WmSetRedraw = 0x000B;
    private const int EmGetScrollPos = 0x0400 + 221;
    private const int EmSetScrollPos = 0x0400 + 222;

    [DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr janela, int mensagem, IntPtr w, IntPtr l);

    [DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr janela, int mensagem, IntPtr w, ref Point l);

    private sealed class CaixaTexto : RichTextBox
    {
        public Func<Keys, bool>? AoTeclar;

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData) =>
            AoTeclar?.Invoke(keyData) == true || base.ProcessCmdKey(ref msg, keyData);
    }

    /// <summary>Faixa à esquerda com os números das linhas visíveis.</summary>
    private sealed class Regua : Control
    {
        private static readonly Color CorFundo = Color.FromArgb(244, 246, 250);
        private static readonly Color CorNumero = Color.FromArgb(140, 150, 170);
        private static readonly Color CorNumeroAtual = Color.FromArgb(47, 111, 237);

        private readonly RichTextBox _texto;

        public Regua(RichTextBox texto)
        {
            _texto = texto;
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint, true);
        }

        public void AjustarLargura()
        {
            var digitos = Math.Max(3, (_texto.GetLineFromCharIndex(_texto.TextLength) + 1).ToString().Length);
            var largura = TextRenderer.MeasureText(new string('9', digitos), FonteCodigo).Width + 8;
            if (Width != largura)
            {
                Width = largura;
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(CorFundo);
            var atual = _texto.GetLineFromCharIndex(_texto.SelectionStart);
            var linha = _texto.GetLineFromCharIndex(_texto.GetCharIndexFromPosition(new Point(0, 0)));

            for (; ; linha++)
            {
                var indice = _texto.GetFirstCharIndexFromLine(linha);
                if (indice < 0)
                {
                    break;
                }

                var y = _texto.GetPositionFromCharIndex(indice).Y;
                if (y > Height)
                {
                    break;
                }

                TextRenderer.DrawText(e.Graphics, (linha + 1).ToString(), FonteCodigo,
                    new Rectangle(0, y, Width - 6, FonteCodigo.Height), linha == atual ? CorNumeroAtual : CorNumero,
                    TextFormatFlags.Right | TextFormatFlags.NoPadding);

                if (_texto.TextLength == 0)
                {
                    break;
                }
            }
        }
    }
}
