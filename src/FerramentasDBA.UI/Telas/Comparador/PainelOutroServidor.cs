using FerramentasDBA.Classes.Infraestrutura;
using FerramentasDBA.Classes.Models;

namespace FerramentasDBA.UI.Telas.Comparador;

/// <summary>
/// Campos do "outro servidor", usados pelos dois Comparadores. As regras estão em
/// <see cref="OutroServidor"/> e <see cref="AmbienteDoComparador"/>.
/// </summary>
internal sealed class PainelOutroServidor : UserControl
{
    private const int Largura = 620;

    private readonly List<ConexaoSalvaDto> _salvas =
        ConexoesSalvas.Listar().OrderBy(c => c.Nome, StringComparer.CurrentCultureIgnoreCase).ToList();

    private readonly ComboBox _cmbSalva = new() { DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly TextBox _txtServidor = new() { PlaceholderText = @"Ex.: SERVIDOR\INSTANCIA" };
    private readonly TextBox _txtBanco = new();
    private readonly ComboBox _cmbAmbiente = new() { DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly TextBox _txtUsuario = new();
    private readonly TextBox _txtSenha = new() { UseSystemPasswordChar = true };

    private readonly Label _lblDestaque = new()
    {
        AutoSize = true,
        MinimumSize = new Size(Largura - 10, 0),
        MaximumSize = new Size(Largura - 10, 0),
        Padding = new Padding(8, 4, 8, 4),
        Margin = new Padding(0, 2, 0, 0),
        Font = new Font("Segoe UI", 9F, FontStyle.Bold),
        UseMnemonic = false, // senão um "&" no nome do servidor some
        Visible = false
    };

    private OutroServidor _dados = OutroServidor.Vazio;
    private AmbienteDoComparador? _ambiente;
    private bool _preenchendo;

    /// <summary>Qualquer campo mudou.</summary>
    public event EventHandler? Mudou;

    public PainelOutroServidor()
    {
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;

        var tabela = new TableLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            MinimumSize = new Size(Largura, 0),
            MaximumSize = new Size(Largura, 0),
            ColumnCount = 3,
            RowCount = 5,
            Margin = new Padding(0)
        };
        for (var coluna = 0; coluna < 3; coluna++)
        {
            tabela.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F / 3));
        }
        for (var linha = 0; linha < 5; linha++)
        {
            tabela.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        }

        void Campo(string titulo, Control controle, int coluna, int linha)
        {
            tabela.Controls.Add(new Label
            {
                Text = titulo,
                AutoSize = true,
                Margin = new Padding(0, 0, 0, 2),
                Font = new Font("Segoe UI", 9F, FontStyle.Bold),
                ForeColor = Color.FromArgb(24, 40, 72)
            }, coluna, linha);
            controle.Anchor = AnchorStyles.Left | AnchorStyles.Right;
            controle.Margin = new Padding(0, 0, 10, 4);
            tabela.Controls.Add(controle, coluna, linha + 1);
        }

        Campo("Conexão salva", _cmbSalva, 0, 0);
        Campo("Servidor", _txtServidor, 1, 0);
        Campo("Banco de Dados", _txtBanco, 2, 0);
        Campo("Ambiente", _cmbAmbiente, 0, 2);
        Campo("Usuário", _txtUsuario, 1, 2);
        Campo("Senha", _txtSenha, 2, 2);
        tabela.Controls.Add(_lblDestaque, 0, 4);
        tabela.SetColumnSpan(_lblDestaque, 3);
        Controls.Add(tabela);

        _cmbSalva.Items.Add("(digitar os dados)");
        _cmbSalva.Items.AddRange(_salvas.Select(c => (object)c.Nome).ToArray());
        _cmbSalva.SelectedIndex = 0;
        // A ordem dos itens é a do enum ClassificacaoConexao, como no login.
        _cmbAmbiente.Items.AddRange(new object[] { "(escolha)", "Desenvolvimento", "Homologação", "Produção" });
        _cmbAmbiente.SelectedIndex = 0;

        _cmbSalva.SelectedIndexChanged += (_, _) => Alterar(EscolherConexaoSalva);
        _txtServidor.TextChanged += (_, _) => Alterar(MudarServidor);
        _txtBanco.TextChanged += (_, _) => Alterar(() => _dados = _dados with { Banco = _txtBanco.Text });
        _txtUsuario.TextChanged += (_, _) => Alterar(() => _dados = _dados with { Usuario = _txtUsuario.Text });
        _cmbAmbiente.SelectedIndexChanged += (_, _) =>
            Alterar(() => _dados = _dados with { Classificacao = (ClassificacaoConexao)_cmbAmbiente.SelectedIndex });
        _txtSenha.TextChanged += (_, _) => Alterar(() => { });
    }

    /// <summary>
    /// A conexão com o que está na tela. Se faltar algo, mostra o motivo, leva o foco
    /// ao campo e devolve nulo.
    /// </summary>
    public Conectar_SQL? MontarConexao(out string banco)
    {
        banco = _dados.Banco.Trim();
        var motivo = _dados.MotivoParaRecusar();
        if (motivo is not null)
        {
            MessageBox.Show(FindForm(), motivo, "SQL Rocket", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            Control falta = string.IsNullOrWhiteSpace(_dados.Servidor) ? _txtServidor
                : banco.Length == 0 ? _txtBanco
                : _txtUsuario.Enabled && string.IsNullOrWhiteSpace(_dados.Usuario) ? _txtUsuario
                : _cmbAmbiente;
            falta.Focus();
            return null;
        }

        var conexao = new Conectar_SQL();
        conexao.ConfigurarConexao(_dados.ParaConexao(_txtSenha.Text));
        return conexao;
    }

    /// <summary>Acrescenta ao destaque o que se soube ao comparar. Nulo tira o aviso.</summary>
    public void MostrarAviso(AmbienteDoComparador? ambiente)
    {
        _ambiente = ambiente;
        AtualizarDestaque();
    }

    private void Alterar(Action mudanca)
    {
        if (_preenchendo)
        {
            return;
        }

        _preenchendo = true;
        try
        {
            mudanca();
        }
        finally
        {
            _preenchendo = false;
        }

        MostrarAviso(null);
        Mudou?.Invoke(this, EventArgs.Empty);
    }

    private void EscolherConexaoSalva()
    {
        var salva = _cmbSalva.SelectedIndex > 0 ? _salvas[_cmbSalva.SelectedIndex - 1] : null;
        _dados = salva is null ? OutroServidor.Vazio : OutroServidor.DeSalva(salva);
        // Sempre substituída: a senha de um servidor nunca fica para o outro.
        _txtSenha.Text = ConexoesSalvas.RevelarSenha(salva?.SenhaProtegida) ?? string.Empty;
        Preencher();
    }

    private void MudarServidor()
    {
        var veioDeSalva = _dados.DeConexaoSalva;
        _dados = _dados.ComServidor(_txtServidor.Text);
        if (veioDeSalva && !_dados.DeConexaoSalva)
        {
            _txtSenha.Clear();
            _cmbSalva.SelectedIndex = 0;
        }

        Preencher();
    }

    private void Preencher()
    {
        // Só quando difere: reatribuir o texto levaria o cursor para o começo.
        if (_txtServidor.Text != _dados.Servidor) _txtServidor.Text = _dados.Servidor;
        _txtBanco.Text = _dados.Banco;
        _txtUsuario.Text = _dados.Usuario;
        _cmbAmbiente.SelectedIndex = (int)_dados.Classificacao;
        _txtUsuario.Enabled = _txtSenha.Enabled = _dados.TipoAutenticacao != TipoAutenticacao.WindowsAuthentication;
    }

    private void AtualizarDestaque()
    {
        var linhas = new List<string>();
        var destinoProducao = _dados.Classificacao == ClassificacaoConexao.Producao;
        if (destinoProducao)
        {
            linhas.Add($"DESTINO EM PRODUÇÃO — servidor {_dados.Servidor.Trim()}");
        }

        if (_ambiente?.Aviso is { } aviso)
        {
            linhas.Add(aviso);
        }

        var vermelho = destinoProducao || _ambiente?.Principal == ClassificacaoConexao.Producao;
        _lblDestaque.BackColor = vermelho ? Color.FromArgb(200, 40, 40) : Color.FromArgb(255, 236, 204);
        _lblDestaque.ForeColor = vermelho ? Color.White : Color.FromArgb(140, 80, 0);
        _lblDestaque.Text = string.Join("\n", linhas);
        _lblDestaque.Visible = linhas.Count > 0;
    }
}
