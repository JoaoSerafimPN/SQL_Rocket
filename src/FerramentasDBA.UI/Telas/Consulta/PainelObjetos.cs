using FerramentasDBA.Classes.Consulta;
using FerramentasDBA.Classes.Models;

namespace FerramentasDBA.UI.Telas.Consulta;

/// <summary>Árvore com as tabelas, views, procedures e funções do banco atual.</summary>
internal sealed class PainelObjetos : UserControl
{
    private static readonly (string Titulo, string[] Tipos)[] Grupos =
    {
        ("Tabelas", new[] { "U" }),
        ("Views", new[] { "V" }),
        ("Procedures", new[] { "P" }),
        ("Funções", new[] { "FN", "IF", "TF" })
    };

    private readonly SessaoConsulta _sessao;
    private readonly TreeView _arvore;
    private readonly TextBox _filtro;
    private readonly Label _estado;
    private readonly System.Windows.Forms.Timer _timerFiltro = new() { Interval = 250 };
    private readonly ContextMenuStrip _menu = new();
    private readonly CancellationTokenSource _cts = new();
    private List<ObjetoBancoDto> _objetos = new();
    private int _carga;

    public PainelObjetos(SessaoConsulta sessao)
    {
        _sessao = sessao;
        BackColor = Color.White;

        _filtro = new TextBox { Dock = DockStyle.Top, PlaceholderText = "Filtrar objetos..." };
        _estado = new Label
        {
            Dock = DockStyle.Bottom, Height = 36, ForeColor = Color.FromArgb(100, 110, 130), Padding = new Padding(2, 4, 2, 0)
        };
        _arvore = new TreeView
        {
            Dock = DockStyle.Fill, BorderStyle = BorderStyle.None, HideSelection = false, ShowNodeToolTips = true
        };

        Controls.Add(_arvore);
        Controls.Add(_filtro);
        Controls.Add(_estado);

        var itemSelect = _menu.Items.Add("Gerar SELECT com as colunas", null, async (_, _) => await GerarSelectAsync());
        _menu.Items.Add("Inserir nome no editor", null, (_, _) => InserirNome());
        _menu.Items.Add(new ToolStripSeparator());
        _menu.Items.Add("Atualizar lista", null, async (_, _) => await CarregarAsync());
        _menu.Opening += (_, _) => itemSelect.Enabled = ObjetoSelecionado is { Tipo: "U" or "V" };

        _arvore.ContextMenuStrip = _menu;
        _arvore.NodeMouseClick += (_, e) => _arvore.SelectedNode = e.Node;
        _arvore.NodeMouseDoubleClick += (_, e) =>
        {
            if (e.Node.Tag is ColunaObjetoDto || (e.Node.Tag is ObjetoBancoDto o && o.Tipo is not ("U" or "V")))
            {
                InserirNome();
            }
        };
        _arvore.BeforeExpand += async (_, e) =>
        {
            if (e.Node is { Tag: ObjetoBancoDto objeto } no && no.Nodes.Count == 1 && no.Nodes[0].Tag is null)
            {
                await CarregarColunasAsync(no, objeto);
            }
        };

        _filtro.TextChanged += (_, _) =>
        {
            _timerFiltro.Stop();
            _timerFiltro.Start();
        };
        _timerFiltro.Tick += (_, _) =>
        {
            _timerFiltro.Stop();
            Montar();
        };
    }

    public event EventHandler<string>? InserirTexto;

    public event EventHandler<string>? AcrescentarScript;

    /// <summary>Objetos do banco atual, também usados pelo autocompletar.</summary>
    public IReadOnlyList<ObjetoBancoDto> Objetos => _objetos;

    /// <summary>A lista foi recarregada: colunas guardadas antes podem estar velhas.</summary>
    public event EventHandler? ListaMudou;

    private ObjetoBancoDto? ObjetoSelecionado => _arvore.SelectedNode?.Tag as ObjetoBancoDto;

    public async Task CarregarAsync()
    {
        // Trocas rápidas de banco: só a última carga pode preencher a árvore.
        var carga = ++_carga;
        if (_sessao.SemBanco)
        {
            _objetos = new List<ObjetoBancoDto>();
            Montar();
            ListaMudou?.Invoke(this, EventArgs.Empty);
            _estado.Text = "Escolha um banco.";
            return;
        }

        _estado.Text = "Carregando objetos...";
        try
        {
            var objetos = await _sessao.ListarObjetosAsync(_cts.Token);
            if (IsDisposed || carga != _carga)
            {
                return;
            }

            _objetos = objetos;
            Montar();
            ListaMudou?.Invoke(this, EventArgs.Empty);
        }
        catch (Exception ex)
        {
            if (!IsDisposed && carga == _carga)
            {
                _objetos = new List<ObjetoBancoDto>();
                Montar();
                _estado.Text = "Não foi possível listar os objetos: " + ex.Message;
            }
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _cts.Cancel();
            _timerFiltro.Dispose();
            _menu.Dispose();
        }

        base.Dispose(disposing);
    }

    private void Montar()
    {
        var filtro = _filtro.Text.Trim();
        var visiveis = filtro.Length == 0
            ? _objetos
            : _objetos.Where(o => o.NomeExibicao.Contains(filtro, StringComparison.OrdinalIgnoreCase)).ToList();

        _arvore.BeginUpdate();
        try
        {
            _arvore.Nodes.Clear();
            foreach (var (titulo, tipos) in Grupos)
            {
                var itens = visiveis.Where(o => tipos.Contains(o.Tipo)).ToList();
                var grupo = new TreeNode($"{titulo} ({itens.Count})");
                foreach (var objeto in itens)
                {
                    var no = new TreeNode(objeto.NomeExibicao) { Tag = objeto };
                    if (objeto.Tipo is "U" or "V")
                    {
                        no.Nodes.Add("Carregando...");
                    }

                    grupo.Nodes.Add(no);
                }

                _arvore.Nodes.Add(grupo);
                if (titulo == "Tabelas" || (filtro.Length > 0 && itens.Count > 0))
                {
                    grupo.Expand();
                }
            }
        }
        finally
        {
            _arvore.EndUpdate();
        }

        if (_arvore.Nodes.Count > 0)
        {
            _arvore.Nodes[0].EnsureVisible();
        }

        _estado.Text = "Botão direito na tabela: gerar SELECT.";
    }

    private async Task CarregarColunasAsync(TreeNode no, ObjetoBancoDto objeto)
    {
        try
        {
            var colunas = await _sessao.ListarColunasAsync(objeto, _cts.Token);
            if (IsDisposed)
            {
                return;
            }

            _arvore.BeginUpdate();
            no.Nodes.Clear();
            foreach (var coluna in colunas)
            {
                no.Nodes.Add(new TreeNode(
                    $"{coluna.Nome}  ({(coluna.EhChavePrimaria ? "PK, " : string.Empty)}{coluna.Tipo}{(coluna.AceitaNulo ? ", NULL" : string.Empty)})")
                {
                    Tag = coluna
                });
            }

            _arvore.EndUpdate();
        }
        catch (Exception ex)
        {
            if (!IsDisposed)
            {
                no.Nodes[0].Text = "Falha: " + ex.Message;
            }
        }
    }

    private async Task GerarSelectAsync()
    {
        if (ObjetoSelecionado is not { Tipo: "U" or "V" } objeto)
        {
            return;
        }

        try
        {
            var colunas = await _sessao.ListarColunasAsync(objeto, _cts.Token);
            if (!IsDisposed)
            {
                AcrescentarScript?.Invoke(this, SessaoConsulta.MontarSelect(objeto, colunas));
            }
        }
        catch (Exception ex)
        {
            if (!IsDisposed)
            {
                _estado.Text = "Não foi possível ler as colunas: " + ex.Message;
            }
        }
    }

    private void InserirNome()
    {
        switch (_arvore.SelectedNode?.Tag)
        {
            case ObjetoBancoDto objeto:
                InserirTexto?.Invoke(this, SessaoConsulta.NomeDelimitado(objeto));
                break;
            case ColunaObjetoDto coluna:
                InserirTexto?.Invoke(this, SessaoConsulta.Delimitar(coluna.Nome));
                break;
        }
    }
}
