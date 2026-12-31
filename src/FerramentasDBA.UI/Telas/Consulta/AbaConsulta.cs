using System.Text;
using FerramentasDBA.Classes.Consulta;
using FerramentasDBA.Classes.Infraestrutura;
using FerramentasDBA.Classes.Models;
using FerramentasDBA.Classes.Modulos;
using FerramentasDBA.UI.Controls;

namespace FerramentasDBA.UI.Telas.Consulta;

/// <summary>
/// Uma aba do editor de consultas: editor, objetos do banco, resultados e a
/// própria conexão (ver <see cref="SessaoConsulta"/>).
/// </summary>
internal sealed class AbaConsulta : UserControl
{
    private static readonly Color CorAccent = Color.FromArgb(47, 111, 237);
    private static readonly Color CorTextoSecundario = Color.FromArgb(100, 110, 130);
    private static readonly Color CorDica = Color.FromArgb(0, 110, 60);
    private static readonly Color CorErro = Color.FromArgb(200, 40, 40);
    private static readonly Font FonteBotao = new("Segoe UI", 9F, FontStyle.Bold);
    private static readonly Font FonteMensagens = new("Consolas", 9.5F);

    private readonly Conectar_SQL _conectar;
    private readonly SessaoConsulta _sessao;
    private readonly Modulo_PlanoExecucao _moduloPlano;
    private readonly Action<string> _abrirPlanoExterno;

    private readonly EditorSql _editor = new() { Dock = DockStyle.Fill };
    private readonly PainelObjetos _objetos;
    private readonly ComboBox _cmbBanco = new() { Width = 200, DropDownStyle = ComboBoxStyle.DropDownList, Margin = new Padding(0, 4, 12, 0) };
    private readonly Button _btnExecutar = CriarBotao("Executar (F5)", CorAccent, 110);
    private readonly Button _btnCancelar = CriarBotao("Cancelar", CorErro, 84);
    private readonly Button _btnPlano = CriarBotao("Plano estimado", null, 112);
    private readonly Button _btnAnalisar = CriarBotao("Boas práticas", null, 104);
    private readonly NumericUpDown _numLinhas = new() { Width = 80, Maximum = 1_000_000, Value = 1000, Increment = 500, ThousandsSeparator = true };
    private readonly CheckBox _chkSomenteLeitura = CriarOpcao("Somente leitura");
    private readonly CheckBox _chkTransacao = CriarOpcao("Executar em transação");
    private readonly CheckBox _chkPlanoReal = CriarOpcao("Incluir plano real");
    private readonly CheckBox _chkEstatisticas = CriarOpcao("Leituras e tempo");
    private readonly FlowLayoutPanel _pnlTransacao;
    private readonly Label _lblTransacao = new() { AutoSize = true, ForeColor = Color.White, Font = FonteBotao, Margin = new Padding(4, 9, 12, 0) };
    private readonly Label _lblSemBanco = new()
    {
        Dock = DockStyle.Top, Height = 40, BackColor = Color.FromArgb(200, 40, 40), ForeColor = Color.White, Font = FonteBotao,
        Padding = new Padding(8, 0, 8, 0), TextAlign = ContentAlignment.MiddleLeft, Visible = false
    };
    private readonly SplitContainer _divObjetos = new() { Dock = DockStyle.Fill, FixedPanel = FixedPanel.Panel1 };
    private readonly SplitContainer _divResultado = new() { Dock = DockStyle.Fill, Orientation = Orientation.Horizontal };
    private readonly TabControl _abasResultado = new() { Dock = DockStyle.Fill };
    private readonly TabPage _abaGrades = new("Resultados") { BackColor = Color.White };
    private readonly TabPage _abaMensagens = new("Mensagens") { BackColor = Color.White };
    private readonly TabPage _abaPraticas = new("Boas práticas") { BackColor = Color.White };
    private readonly TabPage _abaPlano = new("Plano de execução") { BackColor = Color.White };
    private readonly RichTextBox _txtMensagens = new()
    {
        Dock = DockStyle.Fill, ReadOnly = true, BorderStyle = BorderStyle.None, BackColor = Color.White, Font = FonteMensagens,
        DetectUrls = false, WordWrap = true
    };
    private readonly DataGridView _gradePraticas = CriarGradePraticas();
    private readonly Label _lblEstado = new()
    {
        Dock = DockStyle.Bottom, Height = 26, TextAlign = ContentAlignment.MiddleLeft, ForeColor = CorTextoSecundario, AutoEllipsis = true
    };
    private readonly ToolTip _dica = new();
    private readonly ContextMenuStrip _menuModelos = new();
    private readonly System.Windows.Forms.Timer _relogio = new() { Interval = 500 };

    // Colunas já buscadas para o autocompletar, por tabela.
    private readonly Dictionary<ObjetoBancoDto, IReadOnlyList<ColunaObjetoDto>> _colunas = new();
    private readonly CancellationTokenSource _ctsAba = new();

    private CancellationTokenSource? _ctsExecucao;
    private DateTime _inicioExecucao;
    private string _textoEstado = "Pronto.";
    private bool _preenchendoBancos;
    private bool _transacaoPerdida;
    private bool _recarregandoBancos;
    private bool _recarregarDeNovo;
    private bool _divisoesAjustadas;
    private int _linhaBase = 1;

    public AbaConsulta(Conectar_SQL conectar, Modulo_PlanoExecucao moduloPlano, Action<string> abrirPlanoExterno)
    {
        _conectar = conectar;
        _sessao = new SessaoConsulta(conectar);
        _moduloPlano = moduloPlano;
        _abrirPlanoExterno = abrirPlanoExterno;
        _objetos = new PainelObjetos(_sessao) { Dock = DockStyle.Fill };
        _pnlTransacao = MontarFaixaTransacao();
        BackColor = Color.White;

        _divResultado.Panel1.Controls.Add(_editor);
        _divResultado.Panel2.Controls.Add(_abasResultado);
        _divObjetos.Panel1.Controls.Add(_objetos);
        _divObjetos.Panel2.Controls.Add(_divResultado);

        _abasResultado.TabPages.AddRange(new[] { _abaGrades, _abaMensagens, _abaPraticas, _abaPlano });
        _abaMensagens.Controls.Add(_txtMensagens);
        _abaPraticas.Controls.Add(_gradePraticas);
        MostrarAviso(_abaGrades, "Escreva a consulta e pressione F5. Ctrl+Espaço mostra tabelas e colunas. Com um trecho selecionado, só ele é executado.");
        MostrarAviso(_abaPlano, "Use \"Plano estimado\" (não executa nada) ou marque \"Incluir plano real\".");

        // O Fill entra primeiro; os de borda, depois (mesma regra do resto do app).
        Controls.Add(_divObjetos);
        Controls.Add(_pnlTransacao);
        Controls.Add(_lblSemBanco);
        Controls.Add(MontarOpcoes());
        Controls.Add(MontarFerramentas());
        Controls.Add(_lblEstado);

        LigarEventos();
        AtualizarEstado();
    }

    /// <summary>O nome ou o indicador de alteração mudou.</summary>
    public event EventHandler? TituloMudou;

    /// <summary>A aba executou um script que cria, apaga, altera ou restaura bancos.</summary>
    public event EventHandler? BancosMudaram;

    public string? CaminhoArquivo { get; private set; }

    public bool Alterado { get; private set; }

    public bool Executando => _sessao.Executando;

    public bool TemTransacaoAberta => _sessao.TransacoesAbertas > 0;

    public void Focar() => _editor.Focar();

    /// <summary>Os nomes hoje na lista "Banco".</summary>
    public IReadOnlyList<string> Bancos => _cmbBanco.Items.Cast<string>().ToList();

    public async Task IniciarAsync(IReadOnlyList<string> bancos)
    {
        _preenchendoBancos = true;
        _cmbBanco.Items.Clear();
        _cmbBanco.Items.AddRange(bancos.ToArray<object>());
        _preenchendoBancos = false;

        await RecarregarBancosAsync();
        if (IsDisposed)
        {
            return;
        }

        await _objetos.CarregarAsync();
        if (!IsDisposed)
        {
            SelecionarBancoAtual();
            AtualizarEstado();
        }
    }

    /// <summary>
    /// Busca de novo os bancos do servidor. Uma busca por vez: o pedido que
    /// chega durante outra gera só mais uma ao fim.
    /// </summary>
    public async Task RecarregarBancosAsync()
    {
        if (_recarregandoBancos)
        {
            _recarregarDeNovo = true;
            return;
        }

        _recarregandoBancos = true;
        try
        {
            do
            {
                _recarregarDeNovo = false;
                await BuscarBancosAsync();
            }
            while (_recarregarDeNovo && !IsDisposed);
        }
        finally
        {
            _recarregandoBancos = false;
        }
    }

    private async Task BuscarBancosAsync()
    {
        try
        {
            var bancos = await _sessao.ListarBancosAsync(_ctsAba.Token);
            if (IsDisposed)
            {
                return;
            }

            // Só com a aba parada (nem executando, nem trocando de banco) o banco dela pode mudar.
            var banco = _sessao.Banco;
            if (_cmbBanco.Enabled && !Executando && await _sessao.BancoSumiuAsync(bancos, _ctsAba.Token) &&
                !IsDisposed && _cmbBanco.Enabled && !Executando && _sessao.Banco == banco)
            {
                var tinhaTransacao = TemTransacaoAberta;
                if (await _sessao.FicarSemBancoAsync() && !IsDisposed)
                {
                    _transacaoPerdida = tinhaTransacao;
                    SelecionarBancoAtual();
                    _ = _objetos.CarregarAsync();
                }
            }

            if (!IsDisposed)
            {
                PreencherBancos(bancos);
                AtualizarEstado();
            }
        }
        catch (Exception ex)
        {
            if (IsDisposed || _ctsAba.IsCancellationRequested)
            {
                return;
            }

            PastaDados.RegistrarErro($"Falha ao recarregar a lista de bancos: {ex}");
            if (!Executando)
            {
                _textoEstado = "Não foi possível atualizar a lista de bancos; ela pode estar desatualizada.";
                AtualizarEstado();
            }
        }
    }

    // Só troca os itens se a lista mudou: com o combo aberto, nada pisca à toa.
    private void PreencherBancos(IReadOnlyList<string> bancos)
    {
        var novos = bancos.ToList();

        // Sem VIEW ANY DATABASE o login não vê o próprio banco na lista.
        if (_sessao.Banco.Length > 0 && !novos.Contains(_sessao.Banco, StringComparer.OrdinalIgnoreCase))
        {
            novos.Add(_sessao.Banco);
        }

        if (Bancos.SequenceEqual(novos))
        {
            return;
        }

        _preenchendoBancos = true;
        _cmbBanco.BeginUpdate();
        _cmbBanco.Items.Clear();
        _cmbBanco.Items.AddRange(novos.ToArray<object>());
        _cmbBanco.EndUpdate();
        _preenchendoBancos = false;
        SelecionarBancoAtual();
    }

    /// <summary>Pergunta o que for preciso antes de fechar. Devolve false se o usuário desistir.</summary>
    public async Task<bool> PodeFecharAsync()
    {
        if (Executando)
        {
            MessageBox.Show(FindForm(), "Há uma consulta em execução nesta aba. Cancele ou espere terminar.", "SQL Rocket",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            return false;
        }

        if (TemTransacaoAberta)
        {
            var resposta = MessageBox.Show(FindForm(),
                $"{ConfirmacaoBanco.Cabecalho(_sessao.Servidor, _sessao.Banco)}\n\n" +
                "Esta aba tem uma transação aberta.\n\nSim = confirmar as alterações (COMMIT)\nNão = desfazer (ROLLBACK)",
                "SQL Rocket — transação aberta", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button3);
            if (resposta == DialogResult.Cancel || !await EncerrarTransacaoAsync(confirmar: resposta == DialogResult.Yes))
            {
                return false;
            }
        }

        if (Alterado && !string.IsNullOrWhiteSpace(_editor.Script))
        {
            var resposta = MessageBox.Show(FindForm(), "Salvar o script antes de fechar a aba?", "SQL Rocket",
                MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
            if (resposta == DialogResult.Cancel || (resposta == DialogResult.Yes && !Salvar()))
            {
                return false;
            }
        }

        return true;
    }

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);

        // Só dá para posicionar as divisões depois que a tela tem tamanho.
        if (!_divisoesAjustadas && _divObjetos.Width > 600 && _divResultado.Height > 260)
        {
            _divisoesAjustadas = true;
            _divObjetos.SplitterDistance = 230;
            _divResultado.SplitterDistance = _divResultado.Height * 45 / 100;
        }
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        switch (keyData)
        {
            case Keys.F5:
            case Keys.Control | Keys.E:
                _btnExecutar.PerformClick();
                return true;
            case Keys.Control | Keys.L:
                _btnPlano.PerformClick();
                return true;
            case Keys.Control | Keys.S:
                Salvar();
                return true;
            case Keys.Control | Keys.O:
                Abrir();
                return true;
            default:
                return base.ProcessCmdKey(ref msg, keyData);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _ctsAba.Cancel();
            _ctsExecucao?.Cancel();
            _relogio.Dispose();
            _dica.Dispose();
            _menuModelos.Dispose();
            _ = _sessao.DisposeAsync().AsTask();
        }

        base.Dispose(disposing);
    }

    // ----------------------------------------------------------------
    // Montagem
    // ----------------------------------------------------------------

    private FlowLayoutPanel MontarFerramentas()
    {
        var barra = CriarFaixa(Color.White);
        _btnCancelar.Enabled = false;
        _dica.SetToolTip(_btnPlano, "Mostra como o servidor faria a consulta, sem executar nada (Ctrl+L).");
        _dica.SetToolTip(_btnAnalisar, "Aponta problemas no script sem executar.");

        var btnModelos = CriarBotao("Modelos ▾", null, 92);
        foreach (var modelo in ModelosConsulta.Todos)
        {
            _menuModelos.Items.Add(modelo.Nome, null, (_, _) => _editor.AcrescentarNoFim(modelo.Texto));
        }

        btnModelos.Click += (_, _) => _menuModelos.Show(btnModelos, new Point(0, btnModelos.Height));

        var btnAbrir = CriarBotao("Abrir", null, 62);
        btnAbrir.Click += (_, _) => Abrir();
        var btnSalvar = CriarBotao("Salvar", null, 62);
        btnSalvar.Click += (_, _) => Salvar();
        var btnMaiusculas = CriarBotao("Aa → AA", null, 78);
        _dica.SetToolTip(btnMaiusculas, "Passa as palavras-chave para maiúsculas, sem mexer em nomes e textos.");
        btnMaiusculas.Click += (_, _) => _editor.Substituir(LeitorTSql.PalavrasChaveEmMaiusculas(_editor.Script));

        barra.Controls.AddRange(new Control[]
        {
            CriarRotulo("Banco"), _cmbBanco, _btnExecutar, _btnCancelar, _btnPlano, _btnAnalisar, btnModelos, btnAbrir, btnSalvar, btnMaiusculas
        });
        return barra;
    }

    private FlowLayoutPanel MontarOpcoes()
    {
        var barra = CriarFaixa(Color.White);
        _dica.SetToolTip(_numLinhas, "Linhas trazidas por resultado. 0 = todas.");
        _dica.SetToolTip(_chkSomenteLeitura, "Recusa o script se houver qualquer comando que altere dados ou objetos, inclusive EXEC.");
        _dica.SetToolTip(_chkTransacao, "Abre uma transação antes de executar. Depois você confere e escolhe confirmar ou desfazer.");
        _dica.SetToolTip(_chkPlanoReal, "Executa a consulta e mostra o plano que o servidor usou.");
        _dica.SetToolTip(_chkEstatisticas, "Mostra leituras em disco/memória e tempo na aba Mensagens (STATISTICS IO e TIME).");

        barra.Controls.AddRange(new Control[]
        {
            CriarRotulo("Máx. linhas"), _numLinhas, _chkSomenteLeitura, _chkTransacao, _chkPlanoReal, _chkEstatisticas
        });
        return barra;
    }

    private FlowLayoutPanel MontarFaixaTransacao()
    {
        var faixa = CriarFaixa(Color.FromArgb(214, 120, 20));
        faixa.Visible = false;
        var btnConfirmar = CriarBotao("Confirmar (COMMIT)", Color.FromArgb(30, 130, 70), 150);
        var btnDesfazer = CriarBotao("Desfazer (ROLLBACK)", CorErro, 156);
        btnConfirmar.Click += async (_, _) => await EncerrarTransacaoAsync(confirmar: true);
        btnDesfazer.Click += async (_, _) => await EncerrarTransacaoAsync(confirmar: false);
        faixa.Controls.AddRange(new Control[] { _lblTransacao, btnConfirmar, btnDesfazer });
        return faixa;
    }

    private void LigarEventos()
    {
        _btnExecutar.Click += async (_, _) => await ExecutarAsync(somentePlano: false);
        _btnPlano.Click += async (_, _) => await ExecutarAsync(somentePlano: true);
        _btnAnalisar.Click += (_, _) => Analisar(mostrarAba: true);
        _btnCancelar.Click += (_, _) =>
        {
            _btnCancelar.Enabled = false;
            _textoEstado = "Cancelando...";
            _ctsExecucao?.Cancel();
        };
        _cmbBanco.SelectedIndexChanged += async (_, _) => await TrocarBancoAsync();
        _cmbBanco.DropDown += async (_, _) => await RecarregarBancosAsync();
        _editor.CursorMudou += (_, _) => AtualizarEstado();
        _editor.TextoEditado += (_, _) =>
        {
            if (!Alterado)
            {
                Alterado = true;
                TituloMudou?.Invoke(this, EventArgs.Empty);
            }
        };
        _editor.BuscarSugestoes = BuscarSugestoesAsync;
        _objetos.ListaMudou += (_, _) => _colunas.Clear();
        _objetos.InserirTexto += (_, texto) => _editor.InserirNoCursor(texto);
        _objetos.AcrescentarScript += (_, texto) => _editor.AcrescentarNoFim(texto);
        _relogio.Tick += (_, _) => AtualizarEstado();
        _gradePraticas.CellDoubleClick += (_, e) =>
        {
            if (e.RowIndex >= 0 && _gradePraticas.Rows[e.RowIndex].Tag is int linha)
            {
                _editor.IrParaLinha(linha);
            }
        };
    }

    // ----------------------------------------------------------------
    // Execução
    // ----------------------------------------------------------------

    private string ObterScript()
    {
        var selecao = _editor.TextoSelecionado;
        if (string.IsNullOrWhiteSpace(selecao))
        {
            _linhaBase = 1;
            return _editor.Script;
        }

        _linhaBase = _editor.LinhaDaSelecao;
        return selecao;
    }

    private async Task ExecutarAsync(bool somentePlano)
    {
        if (Executando)
        {
            return;
        }

        if (_sessao.SemBanco)
        {
            MessageBox.Show(FindForm(), "Escolha um banco na lista Banco. Nada foi executado.", "SQL Rocket",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
            _cmbBanco.Focus();
            return;
        }

        var script = ObterScript();
        if (string.IsNullOrWhiteSpace(script))
        {
            return;
        }

        var avisos = Analisar(mostrarAba: false, script);
        if (!somentePlano && !PodeExecutar(script, avisos))
        {
            return;
        }

        var opcoes = new OpcoesConsulta
        {
            MaximoLinhas = (int)_numLinhas.Value,
            IncluirPlanoReal = _chkPlanoReal.Checked,
            IncluirEstatisticas = _chkEstatisticas.Checked,
            AbrirTransacao = _chkTransacao.Checked
        };

        using var cts = new CancellationTokenSource();
        _ctsExecucao = cts;
        _inicioExecucao = DateTime.Now;
        _textoEstado = "Executando...";
        AlternarExecucao(true);

        ResultadoConsultaDto? resultado = null;
        string? falha = null;
        try
        {
            resultado = somentePlano
                ? await _sessao.ObterPlanoEstimadoAsync(script, cts.Token)
                : await _sessao.ExecutarAsync(script, opcoes, cts.Token);
        }
        catch (Exception ex)
        {
            falha = ex.Message;
        }
        finally
        {
            _ctsExecucao = null;
        }

        if (IsDisposed)
        {
            return;
        }

        AlternarExecucao(false);
        if (resultado is null)
        {
            _textoEstado = "Falha ao executar.";
            LimparMensagens();
            EscreverMensagem(falha ?? "Falha desconhecida.", CorErro);
            _abasResultado.SelectedTab = _abaMensagens;
        }
        else
        {
            MostrarResultado(resultado, somentePlano);
        }

        // CREATE, ALTER e DROP mudam o que o painel e o autocompletar mostram.
        var mexeEmBancos = !somentePlano && AnalisadorBoasPraticas.MexeEmBancos(script);
        if (mexeEmBancos || (!somentePlano && AnalisadorBoasPraticas.MudaEstrutura(script)))
        {
            _ = _objetos.CarregarAsync();
        }

        SelecionarBancoAtual();
        AtualizarEstado();
        _editor.Focar();

        // Vale também com erro ou cancelamento: parte do script pode ter rodado.
        if (mexeEmBancos)
        {
            BancosMudaram?.Invoke(this, EventArgs.Empty);
        }
    }

    private async Task<(int Inicio, IReadOnlyList<SugestaoSql> Itens)?> BuscarSugestoesAsync(string script, int cursor)
    {
        var objetos = _objetos.Objetos;
        if (AutocompletarSql.Analisar(script, cursor, objetos) is not { } contexto)
        {
            return null;
        }

        foreach (var tabela in AutocompletarSql.TabelasNecessarias(contexto).Where(t => !_colunas.ContainsKey(t)).Take(10).ToList())
        {
            try
            {
                _colunas[tabela] = await _sessao.ListarColunasAsync(tabela, _ctsAba.Token);
            }
            catch (Exception)
            {
                // Quem está digitando não deve ser interrompido por uma falha
                // aqui: segue sem as colunas desta tabela.
                break;
            }
        }

        return (contexto.Inicio, AutocompletarSql.Sugerir(contexto, objetos,
            t => _colunas.TryGetValue(t, out var colunas) ? colunas : Array.Empty<ColunaObjetoDto>()));
    }

    private bool PodeExecutar(string script, List<AvisoBoaPraticaDto> avisos)
    {
        if (_chkSomenteLeitura.Checked)
        {
            var escrita = AnalisadorBoasPraticas.ListarComandosDeEscrita(script);
            if (escrita.Count > 0)
            {
                MessageBox.Show(FindForm(),
                    "\"Somente leitura\" está marcado e o script tem comandos que podem alterar o banco:\n\n" +
                    string.Join("\n", escrita.Take(10)) + "\n\nNada foi executado. Desmarque a opção para executar.",
                    "SQL Rocket — somente leitura", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return false;
            }
        }

        var criticos = avisos.Where(a => a.Severidade == SeveridadeBoaPratica.Critico).ToList();
        if (criticos.Count == 0)
        {
            return true;
        }

        // Em Produção, uma confirmação por banco atingido; nos outros ambientes,
        // uma pergunta só, com todos os bancos. Basta cancelar uma para nada rodar.
        var configuracao = _conectar.ConfiguracaoAtual;
        var sobreTransacao = (_chkTransacao.Checked
                ? "\n\nVai rodar em transação: você poderá desfazer depois."
                : "\n\nSem transação, isso NÃO poderá ser desfeito.") +
            "\n\nExecutar mesmo assim?";

        if (configuracao?.EhProducao != true)
        {
            var texto = AnalisadorBoasPraticas.DescreverBancos(criticos, _sessao.Banco, _linhaBase) +
                (criticos.Any(a => a.Bancos.Count > 1) ? $"\n\nSe o USE não trocar o banco, o comando roda em {_sessao.Banco}." : string.Empty) +
                sobreTransacao;
            if (!ConfirmacaoDestrutiva.Perguntar(FindForm(), configuracao, null, texto, "SQL Rocket — comando perigoso"))
            {
                _abasResultado.SelectedTab = _abaPraticas;
                return false;
            }

            return true;
        }

        if (criticos.FirstOrDefault(a => a.Bancos.Contains(string.Empty)) is { } semBanco)
        {
            _abasResultado.SelectedTab = _abaPraticas;
            MessageBox.Show(FindForm(),
                $"Linha {semBanco.Linha + _linhaBase - 1}: {semBanco.Problema}\n\n" +
                "Escreva o nome do banco no comando: em Produção, nada é executado sem saber qual banco será atingido.\n\n" +
                "Nada foi executado.",
                "SQL Rocket — comando perigoso", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return false;
        }

        foreach (var (banco, doBanco) in AnalisadorBoasPraticas.AgruparPorBanco(criticos, _sessao.Banco))
        {
            // Banco escrito no comando vem sozinho na lista; mais de um é por causa de USE.
            var temUse = banco == _sessao.Banco && doBanco.Any(a => a.Bancos.Count > 1);
            var mensagem =
                string.Join("\n", doBanco.Take(8).Select(a => $"Linha {a.Linha + _linhaBase - 1}: {a.Problema}")) +
                (doBanco.Count > 8 ? $"\n... e mais {doBanco.Count - 8}." : string.Empty) +
                (temUse ? "\n\nSe o USE não trocar o banco, o comando roda neste." : string.Empty) +
                sobreTransacao;

            if (!ConfirmacaoDestrutiva.Confirmar(FindForm(), configuracao, banco, mensagem, "SQL Rocket — comando perigoso"))
            {
                _abasResultado.SelectedTab = _abaPraticas;
                return false;
            }
        }

        return true;
    }

    private async Task<bool> EncerrarTransacaoAsync(bool confirmar)
    {
        if (Executando)
        {
            return false;
        }

        _inicioExecucao = DateTime.Now;
        _textoEstado = confirmar ? "Confirmando..." : "Desfazendo...";
        _pnlTransacao.Enabled = false;
        AlternarExecucao(true);
        _btnCancelar.Enabled = false;
        var ok = true;
        try
        {
            if (confirmar)
            {
                await _sessao.ConfirmarTransacaoAsync();
            }
            else
            {
                await _sessao.DesfazerTransacaoAsync();
            }

            _textoEstado = confirmar ? "Alterações confirmadas (COMMIT)." : "Alterações desfeitas (ROLLBACK).";
        }
        catch (Exception ex)
        {
            ok = false;
            _textoEstado = "Falha ao encerrar a transação.";
            if (!IsDisposed)
            {
                MessageBox.Show(FindForm(), ex.Message, "SQL Rocket", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        if (IsDisposed)
        {
            return ok;
        }

        _pnlTransacao.Enabled = true;
        AlternarExecucao(false);
        AtualizarEstado();
        return ok;
    }

    private async Task TrocarBancoAsync()
    {
        if (_preenchendoBancos || _cmbBanco.SelectedItem is not string banco)
        {
            return;
        }

        _cmbBanco.Enabled = false;
        _btnExecutar.Enabled = false;
        try
        {
            await _sessao.TrocarBancoAsync(banco);
            _transacaoPerdida = false;
            if (!IsDisposed)
            {
                await _objetos.CarregarAsync();
            }
        }
        catch (Exception ex)
        {
            if (!IsDisposed)
            {
                MessageBox.Show(FindForm(), $"Não foi possível usar o banco \"{banco}\".\n\n{ex.Message}", "SQL Rocket",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        if (!IsDisposed)
        {
            _cmbBanco.Enabled = true;
            _btnExecutar.Enabled = true;
            SelecionarBancoAtual();
            AtualizarEstado();
        }
    }

    // ----------------------------------------------------------------
    // Resultado
    // ----------------------------------------------------------------

    private void MostrarResultado(ResultadoConsultaDto resultado, bool somentePlano)
    {
        LimparMensagens();
        foreach (var mensagem in resultado.Mensagens)
        {
            EscreverMensagem(AjustarLinha(mensagem), mensagem.EhErro ? CorErro : Color.Black);
            if (mensagem.ComoArrumar is { } dica)
            {
                EscreverMensagem("   Como arrumar: " + dica + "\n", CorDica);
            }
        }

        if (resultado.Cancelado)
        {
            EscreverMensagem("Consulta cancelada.", CorErro);
        }

        foreach (var conjunto in resultado.Conjuntos.Where(c => c.Truncado))
        {
            EscreverMensagem($"Mostrando só as primeiras {conjunto.Linhas.Count:N0} linhas (opção Máx. linhas).", CorTextoSecundario);
        }

        var linhas = resultado.Conjuntos.Sum(c => c.Linhas.Count);
        _textoEstado = resultado.Cancelado ? "Cancelada" : resultado.TemErro ? "Concluída com erros" : "Concluída";
        _textoEstado += $" em {resultado.Duracao.TotalSeconds:N2} s";
        if (resultado.Conjuntos.Count > 0)
        {
            _textoEstado += $" — {linhas:N0} linha(s)" + (resultado.Conjuntos.Any(c => c.Truncado) ? " (limitado)" : string.Empty);
        }

        if (!resultado.Cancelado && !resultado.TemErro && resultado.Mensagens.Count == 0 && !somentePlano)
        {
            EscreverMensagem("Comandos concluídos com êxito.", Color.Black);
        }

        if (!somentePlano)
        {
            MostrarGrades(resultado.Conjuntos);
        }

        if (resultado.PlanosXml.Count > 0)
        {
            MostrarPlanos(resultado.PlanosXml);
        }

        // Leva o cursor ao primeiro erro, para já corrigir no lugar certo.
        if (resultado.Mensagens.FirstOrDefault(m => m.EhErro && m.Linha is not null) is { } primeiro)
        {
            _editor.IrParaLinha(primeiro.Linha!.Value + _linhaBase - 1);
        }

        _abasResultado.SelectedTab =
            resultado.TemErro || resultado.Cancelado ? _abaMensagens
            : somentePlano ? _abaPlano
            : resultado.Conjuntos.Count > 0 ? _abaGrades
            : _abaMensagens;
    }

    // Com um trecho selecionado, a linha 1 do trecho não é a linha 1 do editor.
    private string AjustarLinha(MensagemConsultaDto mensagem) =>
        mensagem.Linha is { } linha && _linhaBase > 1
            ? mensagem.Texto.Replace($", linha {linha}:", $", linha {linha + _linhaBase - 1}:", StringComparison.Ordinal)
            : mensagem.Texto;

    private void MostrarGrades(List<ConjuntoResultadoDto> conjuntos)
    {
        LimparPagina(_abaGrades);
        if (conjuntos.Count == 0)
        {
            MostrarAviso(_abaGrades, "A execução não devolveu linhas. Veja a aba Mensagens.");
            return;
        }

        if (conjuntos.Count == 1)
        {
            _abaGrades.Controls.Add(new GradeResultado(conjuntos[0]) { Dock = DockStyle.Fill });
            return;
        }

        // Várias grades: uma abaixo da outra, com rolagem.
        const int maximoGrades = 50;
        var rolagem = new Panel { Dock = DockStyle.Fill, AutoScroll = true };
        foreach (var conjunto in conjuntos.Take(maximoGrades).Reverse())
        {
            var altura = Math.Clamp(60 + (conjunto.Linhas.Count * 26), 110, 260);
            rolagem.Controls.Add(new Panel { Dock = DockStyle.Top, Height = 8 });
            rolagem.Controls.Add(new GradeResultado(conjunto) { Dock = DockStyle.Top, Height = altura });
        }

        _abaGrades.Controls.Add(rolagem);
        if (conjuntos.Count > maximoGrades)
        {
            EscreverMensagem($"O script devolveu {conjuntos.Count} resultados; estão à mostra os {maximoGrades} primeiros.", CorTextoSecundario);
        }
    }

    private void MostrarPlanos(List<string> planos)
    {
        LimparPagina(_abaPlano);

        List<(string Xml, PlanoStatementDto Plano)> itens;
        try
        {
            itens = planos.SelectMany(xml => _moduloPlano.AnalisarXmlBruto(xml).Select(p => (xml, p))).ToList();
        }
        catch (Exception ex)
        {
            MostrarAviso(_abaPlano, "Não foi possível ler o plano: " + ex.Message);
            return;
        }

        if (itens.Count == 0)
        {
            MostrarAviso(_abaPlano, "O servidor não devolveu plano para este script.");
            return;
        }

        var diagrama = new PlanoExecucaoDiagrama { Dock = DockStyle.Fill };
        var detalhes = new TextBox
        {
            Dock = DockStyle.Right, Width = 380, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, BackColor = Color.White,
            TabStop = false
        };
        var topo = CriarFaixa(Color.White);
        var combo = new ComboBox { Width = 460, DropDownStyle = ComboBoxStyle.DropDownList, Margin = new Padding(0, 4, 8, 0) };
        var btnAbrir = CriarBotao("Abrir no SSMS", null, 112);
        topo.Controls.Add(CriarRotulo("Comando"));
        topo.Controls.Add(combo);
        topo.Controls.Add(btnAbrir);

        _abaPlano.Controls.Add(diagrama);
        _abaPlano.Controls.Add(detalhes);
        _abaPlano.Controls.Add(topo);

        foreach (var (_, plano) in itens)
        {
            var texto = string.Join(' ', plano.StatementText.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
            combo.Items.Add(texto.Length > 90 ? texto[..90] + "..." : texto);
        }

        combo.SelectedIndexChanged += (_, _) =>
        {
            var plano = itens[combo.SelectedIndex].Plano;
            diagrama.CarregarOperador(plano.OperadorRaiz);
            detalhes.Text = DescreverPlano(plano);
        };
        btnAbrir.Click += (_, _) => _abrirPlanoExterno(itens[combo.SelectedIndex].Xml);

        // Abre no comando mais caro, que é o que interessa olhar primeiro.
        combo.SelectedIndex = itens.FindIndex(i => i.Plano.CustoSubTree == itens.Max(x => x.Plano.CustoSubTree));
    }

    private static string DescreverPlano(PlanoStatementDto plano)
    {
        var texto = new StringBuilder();
        texto.AppendLine($"Plano: {plano.DescricaoTipoPlano}");
        texto.AppendLine($"Custo estimado: {plano.CustoSubTree:N4}");
        texto.AppendLine($"Leituras completas (scan): {plano.QuantidadeScans}");
        if (plano.OperadorMaisCustoso is { } caro)
        {
            texto.AppendLine($"Mais custoso: {caro.Descricao} ({caro.DescricaoPercentualCusto})");
        }

        if (plano.TodosOsAvisos.Count > 0)
        {
            texto.AppendLine().AppendLine("ALERTAS DO SQL SERVER");
            foreach (var aviso in plano.TodosOsAvisos)
            {
                texto.AppendLine($"- {aviso.Descricao}");
            }
        }

        if (plano.IndicesFaltantes.Count > 0)
        {
            texto.AppendLine().AppendLine("ÍNDICES SUGERIDOS PELO SQL SERVER");
            texto.AppendLine("Avalie antes de criar: cada índice deixa INSERT, UPDATE e DELETE mais lentos.");
            foreach (var indice in plano.IndicesFaltantes)
            {
                texto.AppendLine().AppendLine($"Impacto estimado: {indice.Impacto:N0}%").AppendLine(indice.ScriptCriacao);
            }
        }

        return texto.ToString().ReplaceLineEndings("\r\n");
    }

    private List<AvisoBoaPraticaDto> Analisar(bool mostrarAba, string? script = null)
    {
        script ??= ObterScript();
        var avisos = AnalisadorBoasPraticas.Analisar(script);

        _gradePraticas.Rows.Clear();
        foreach (var aviso in avisos)
        {
            var linha = aviso.Linha + _linhaBase - 1;
            var i = _gradePraticas.Rows.Add(aviso.DescricaoSeveridade, linha, aviso.Problema, aviso.Recomendacao);
            _gradePraticas.Rows[i].Tag = linha;
            _gradePraticas.Rows[i].Cells[0].Style.ForeColor = aviso.Severidade switch
            {
                SeveridadeBoaPratica.Critico => CorErro,
                SeveridadeBoaPratica.Atencao => Color.FromArgb(180, 100, 10),
                _ => CorTextoSecundario
            };
        }

        _gradePraticas.ClearSelection();
        _abaPraticas.Text = avisos.Count == 0 ? "Boas práticas" : $"Boas práticas ({avisos.Count})";
        if (mostrarAba)
        {
            _abasResultado.SelectedTab = _abaPraticas;
            _textoEstado = avisos.Count == 0
                ? "Nenhum problema encontrado no texto do script."
                : $"{avisos.Count} ponto(s) encontrado(s). Duplo clique leva à linha.";
            AtualizarEstado();
        }

        return avisos;
    }

    // ----------------------------------------------------------------
    // Arquivo
    // ----------------------------------------------------------------

    private void Abrir()
    {
        if (Alterado && !string.IsNullOrWhiteSpace(_editor.Script) &&
            MessageBox.Show(FindForm(), "Abrir outro arquivo descarta o que não foi salvo nesta aba. Continuar?", "SQL Rocket",
                MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
        {
            return;
        }

        using var dialogo = new OpenFileDialog { Filter = "Scripts SQL|*.sql|Todos os arquivos|*.*" };
        if (dialogo.ShowDialog(FindForm()) != DialogResult.OK)
        {
            return;
        }

        try
        {
            _editor.Carregar(File.ReadAllText(dialogo.FileName));
            CaminhoArquivo = dialogo.FileName;
            Alterado = false;
            TituloMudou?.Invoke(this, EventArgs.Empty);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            MessageBox.Show(FindForm(), "Não foi possível abrir o arquivo.\n\n" + ex.Message, "SQL Rocket",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private bool Salvar()
    {
        var caminho = CaminhoArquivo;
        if (caminho is null)
        {
            using var dialogo = new SaveFileDialog { Filter = "Scripts SQL|*.sql", DefaultExt = "sql", FileName = "consulta.sql" };
            if (dialogo.ShowDialog(FindForm()) != DialogResult.OK)
            {
                return false;
            }

            caminho = dialogo.FileName;
        }

        try
        {
            // UTF-8 com BOM: é o que faz o SSMS abrir os acentos certos.
            File.WriteAllText(caminho, _editor.Script.ReplaceLineEndings("\r\n"), new UTF8Encoding(true));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            MessageBox.Show(FindForm(), "Não foi possível salvar o arquivo.\n\n" + ex.Message, "SQL Rocket",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
            return false;
        }

        CaminhoArquivo = caminho;
        Alterado = false;
        TituloMudou?.Invoke(this, EventArgs.Empty);
        return true;
    }

    // ----------------------------------------------------------------
    // Apoio visual
    // ----------------------------------------------------------------

    private void AlternarExecucao(bool executando)
    {
        _btnExecutar.Enabled = !executando;
        _btnPlano.Enabled = !executando;
        _btnCancelar.Enabled = executando;
        _cmbBanco.Enabled = !executando;
        _relogio.Enabled = executando;
        AtualizarEstado();
    }

    private void AtualizarEstado()
    {
        var (linha, coluna) = _editor.PosicaoCursor;
        var tempo = _relogio.Enabled ? $" {(DateTime.Now - _inicioExecucao).TotalSeconds:N0} s" : string.Empty;
        _lblEstado.Text = $"{_textoEstado}{tempo}    |    {_sessao.Servidor}  ·  {(_sessao.SemBanco ? "sem banco" : _sessao.Banco.Length == 0 ? "banco padrão" : _sessao.Banco)}" +
                          $"{(_sessao.Spid is { } spid ? $"  ·  sessão {spid}" : string.Empty)}    |    Lin {linha}, Col {coluna}";

        _lblSemBanco.Visible = _sessao.SemBanco;
        _lblSemBanco.Text = $"O banco {_sessao.BancoPerdido} não existe mais ou não está acessível. " +
                            "Escolha outro na lista Banco; nada será executado até lá." +
                            (_transacaoPerdida ? " A transação aberta foi desfeita pelo servidor." : string.Empty);
        _pnlTransacao.Visible = TemTransacaoAberta;
        _lblTransacao.Text = "Transação aberta: as alterações ainda não valem para os outros usuários e podem estar bloqueando tabelas.";
    }

    private void SelecionarBancoAtual()
    {
        _preenchendoBancos = true;
        try
        {
            var atual = _cmbBanco.Items.Cast<string>()
                .FirstOrDefault(b => b.Equals(_sessao.Banco, StringComparison.OrdinalIgnoreCase));
            if (atual is null && _sessao.Banco.Length > 0)
            {
                _cmbBanco.Items.Add(_sessao.Banco);
                atual = _sessao.Banco;
            }

            var mudou = !Equals(_cmbBanco.SelectedItem, atual);
            _cmbBanco.SelectedItem = atual;

            // O script pode ter trocado de banco com USE.
            if (mudou && _cmbBanco.Tag is string anterior && anterior != atual)
            {
                _ = _objetos.CarregarAsync();
            }

            _cmbBanco.Tag = atual;
        }
        finally
        {
            _preenchendoBancos = false;
        }
    }

    private void LimparMensagens() => _txtMensagens.Clear();

    private void EscreverMensagem(string texto, Color cor)
    {
        _txtMensagens.Select(_txtMensagens.TextLength, 0);
        _txtMensagens.SelectionColor = cor;
        _txtMensagens.AppendText(texto + "\n");
    }

    private static void LimparPagina(TabPage pagina)
    {
        foreach (var controle in pagina.Controls.Cast<Control>().ToList())
        {
            controle.Dispose();
        }
    }

    private static void MostrarAviso(TabPage pagina, string texto) => pagina.Controls.Add(new Label
    {
        Dock = DockStyle.Fill, Text = texto, ForeColor = CorTextoSecundario, TextAlign = ContentAlignment.MiddleCenter
    });

    private static FlowLayoutPanel CriarFaixa(Color cor) => new()
    {
        Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, BackColor = cor, Padding = new Padding(4, 3, 4, 3)
    };

    private static Label CriarRotulo(string texto) => new()
    {
        Text = texto, AutoSize = true, ForeColor = CorTextoSecundario, Margin = new Padding(4, 8, 4, 0)
    };

    private static CheckBox CriarOpcao(string texto) => new() { Text = texto, AutoSize = true, Margin = new Padding(12, 5, 0, 0) };

    private static Button CriarBotao(string texto, Color? fundo, int largura)
    {
        var botao = new Button
        {
            Text = texto, Width = largura, Height = 30, FlatStyle = FlatStyle.Flat, Font = FonteBotao, Cursor = Cursors.Hand,
            BackColor = fundo ?? Color.FromArgb(235, 239, 246), ForeColor = fundo is null ? Color.FromArgb(30, 41, 59) : Color.White,
            Margin = new Padding(0, 2, 6, 2)
        };
        botao.FlatAppearance.BorderSize = 0;

        // Um botão Flat colorido continua com a mesma cor quando desligado.
        var corLigado = botao.BackColor;
        botao.EnabledChanged += (_, _) => botao.BackColor = botao.Enabled ? corLigado : Color.FromArgb(235, 239, 246);
        return botao;
    }

    private static DataGridView CriarGradePraticas()
    {
        var grade = new DataGridView
        {
            Dock = DockStyle.Fill, ReadOnly = true, AllowUserToAddRows = false, AllowUserToDeleteRows = false, RowHeadersVisible = false,
            BackgroundColor = Color.White, BorderStyle = BorderStyle.None, SelectionMode = DataGridViewSelectionMode.FullRowSelect,
            AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.AllCells, GridColor = Color.FromArgb(225, 230, 238)
        };
        grade.DefaultCellStyle.WrapMode = DataGridViewTriState.True;
        grade.DefaultCellStyle.SelectionBackColor = Color.FromArgb(222, 233, 252);
        grade.DefaultCellStyle.SelectionForeColor = Color.Black;
        grade.Columns.Add("Severidade", "Severidade");
        grade.Columns.Add("Linha", "Linha");
        grade.Columns.Add("Problema", "Problema");
        grade.Columns.Add("Recomendacao", "O que fazer");
        grade.Columns[0].Width = 90;
        grade.Columns[1].Width = 55;
        grade.Columns[2].AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
        grade.Columns[2].FillWeight = 40;
        grade.Columns[3].AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
        grade.Columns[3].FillWeight = 60;
        return grade;
    }
}
