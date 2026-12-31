using FerramentasDBA.Classes.Infraestrutura;
using FerramentasDBA.Classes.Modulos;

namespace FerramentasDBA.UI.Telas.Consulta;

/// <summary>
/// Tela "Consulta": editor de T-SQL com várias abas, cada uma com a sua
/// conexão. O Menu_Raiz guarda uma única instância e a mostra de novo ao
/// voltar para cá, para ninguém perder o texto por ter aberto outra tela.
/// </summary>
internal sealed class TelaConsulta : UserControl
{
    private readonly Conectar_SQL _conectar;
    private readonly Modulo_Admin _moduloAdmin;
    private readonly Modulo_PlanoExecucao _moduloPlano;
    private readonly Action<string> _abrirPlanoExterno;
    private readonly TabControl _abas = new() { Dock = DockStyle.Fill };
    private List<string>? _bancos;
    private int _numero;
    private bool _fechando;

    public TelaConsulta(Conectar_SQL conectar, Modulo_Admin moduloAdmin, Modulo_PlanoExecucao moduloPlano, Action<string> abrirPlanoExterno)
    {
        _conectar = conectar;
        _moduloAdmin = moduloAdmin;
        _moduloPlano = moduloPlano;
        _abrirPlanoExterno = abrirPlanoExterno;
        BackColor = Color.White;

        var topo = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 34, BackColor = Color.White };
        var lnkNova = CriarLink("+ Nova consulta (Ctrl+N)");
        var lnkFechar = CriarLink("Fechar aba (Ctrl+F4)");
        lnkNova.LinkClicked += async (_, _) => await NovaAbaAsync();
        lnkFechar.LinkClicked += async (_, _) => await FecharAbaAsync();
        topo.Controls.Add(lnkNova);
        topo.Controls.Add(lnkFechar);

        Controls.Add(_abas);
        Controls.Add(topo);

        Load += async (_, _) =>
        {
            if (_abas.TabCount == 0)
            {
                await NovaAbaAsync();
            }
        };
    }

    private IEnumerable<AbaConsulta> Consultas => _abas.TabPages.Cast<TabPage>().Select(p => (AbaConsulta)p.Tag!);

    /// <summary>Texto do que impede sair sem perguntar, ou null se não há nada pendente.</summary>
    public string? DescreverPendencias()
    {
        var pendencias = new List<string>();
        var executando = Consultas.Count(c => c.Executando);
        var transacoes = Consultas.Count(c => c.TemTransacaoAberta);
        var naoSalvos = Consultas.Count(c => c.Alterado);
        if (executando > 0)
        {
            pendencias.Add($"{executando} consulta(s) em execução");
        }

        if (transacoes > 0)
        {
            pendencias.Add($"{transacoes} transação(ões) aberta(s), que serão desfeitas (ROLLBACK)");
        }

        if (naoSalvos > 0)
        {
            pendencias.Add($"{naoSalvos} script(s) não salvo(s)");
        }

        return pendencias.Count == 0 ? null : "- " + string.Join("\n- ", pendencias);
    }

    public bool TemTransacaoAberta => Consultas.Any(c => c.TemTransacaoAberta);

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        switch (keyData)
        {
            case Keys.Control | Keys.N:
                _ = NovaAbaAsync();
                return true;
            case Keys.Control | Keys.F4:
                _ = FecharAbaAsync();
                return true;
            default:
                return base.ProcessCmdKey(ref msg, keyData);
        }
    }

    private async Task NovaAbaAsync()
    {
        var consulta = new AbaConsulta(_conectar, _moduloPlano, _abrirPlanoExterno) { Dock = DockStyle.Fill };
        var nome = $"Consulta {++_numero}";
        var pagina = new TabPage(nome) { Tag = consulta, BackColor = Color.White };
        pagina.Controls.Add(consulta);
        consulta.TituloMudou += (_, _) =>
            pagina.Text = (consulta.CaminhoArquivo is { } arquivo ? Path.GetFileName(arquivo) : nome) + (consulta.Alterado ? " *" : string.Empty);
        _abas.TabPages.Add(pagina);
        _abas.SelectedTab = pagina;
        consulta.Focar();

        if (_bancos is null)
        {
            try
            {
                _bancos = await _moduloAdmin.ObterBancosDadosAsync();
            }
            catch (Exception)
            {
                // Sem permissão para listar os bancos: a aba ainda funciona no
                // banco da conexão, que ela mesma acrescenta à lista. Se o
                // problema for a conexão, o painel de objetos mostra o motivo.
            }
        }

        if (!consulta.IsDisposed)
        {
            await consulta.IniciarAsync(_bancos ?? new List<string>());
        }
    }

    private async Task FecharAbaAsync()
    {
        if (_fechando || _abas.SelectedTab is not { Tag: AbaConsulta consulta } pagina)
        {
            return;
        }

        _fechando = true;
        try
        {
            if (await consulta.PodeFecharAsync())
            {
                _abas.TabPages.Remove(pagina);
                pagina.Dispose();
                if (_abas.TabCount == 0)
                {
                    await NovaAbaAsync();
                }
            }
        }
        finally
        {
            _fechando = false;
        }
    }

    private static LinkLabel CriarLink(string texto) => new()
    {
        Text = texto, AutoSize = true, LinkColor = Color.FromArgb(47, 111, 237), LinkBehavior = LinkBehavior.HoverUnderline,
        Margin = new Padding(6, 8, 12, 0)
    };
}
