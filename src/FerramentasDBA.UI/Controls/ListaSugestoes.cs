using FerramentasDBA.Classes.Consulta;

namespace FerramentasDBA.UI.Controls;

/// <summary>Lista do autocompletar. O teclado continua no editor, que a comanda.</summary>
internal sealed class ListaSugestoes : ListBox
{
    private const int MaximoVisivel = 10;

    private static readonly Font FonteItem = new("Segoe UI", 9.5F);
    private static readonly Color CorSelecao = Color.FromArgb(222, 233, 252);
    private static readonly Color CorDetalhe = Color.FromArgb(120, 130, 150);

    public ListaSugestoes()
    {
        DrawMode = DrawMode.OwnerDrawFixed;
        ItemHeight = 22;
        Width = 440;
        IntegralHeight = false;
        BorderStyle = BorderStyle.FixedSingle;
        TabStop = false;
        Cursor = Cursors.Hand;
    }

    public event EventHandler? Escolhido;

    public SugestaoSql? Selecionada => SelectedItem as SugestaoSql;

    public int AlturaIdeal => (Math.Min(Items.Count, MaximoVisivel) * ItemHeight) + 4;

    public void Preencher(IReadOnlyList<SugestaoSql> sugestoes)
    {
        BeginUpdate();
        Items.Clear();
        Items.AddRange(sugestoes.ToArray<object>());
        SelectedIndex = sugestoes.Count > 0 ? 0 : -1;
        EndUpdate();
    }

    public void Mover(int passos) => SelectedIndex = Math.Clamp(SelectedIndex + passos, 0, Items.Count - 1);

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button == MouseButtons.Left && IndexFromPoint(e.Location) >= 0)
        {
            Escolhido?.Invoke(this, EventArgs.Empty);
        }
    }

    protected override void OnDrawItem(DrawItemEventArgs e)
    {
        if (e.Index < 0 || e.Index >= Items.Count || Items[e.Index] is not SugestaoSql sugestao)
        {
            return;
        }

        using var fundo = new SolidBrush(e.Index == SelectedIndex ? CorSelecao : Color.White);
        e.Graphics.FillRectangle(fundo, e.Bounds);

        var (letra, cor) = sugestao.Tipo switch
        {
            TipoSugestao.Coluna => ("C", Color.FromArgb(30, 130, 70)),
            TipoSugestao.Tabela => ("T", Color.FromArgb(47, 111, 237)),
            TipoSugestao.View => ("V", Color.FromArgb(47, 111, 237)),
            TipoSugestao.Procedure => ("P", Color.FromArgb(180, 100, 10)),
            TipoSugestao.Funcao => ("F", Color.FromArgb(180, 0, 140)),
            TipoSugestao.Apelido => ("A", Color.FromArgb(30, 130, 70)),
            TipoSugestao.Schema => ("S", CorDetalhe),
            _ => ("•", CorDetalhe)
        };

        const TextFormatFlags formato = TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix;
        var area = e.Bounds;
        var metade = area.Left + 26 + ((area.Width - 26) * 55 / 100);
        TextRenderer.DrawText(e.Graphics, letra, FonteItem, new Rectangle(area.Left + 4, area.Top, 20, area.Height), cor, formato);
        TextRenderer.DrawText(e.Graphics, sugestao.Texto, FonteItem,
            Rectangle.FromLTRB(area.Left + 26, area.Top, metade, area.Bottom), Color.Black, formato);
        TextRenderer.DrawText(e.Graphics, sugestao.Detalhe, FonteItem,
            Rectangle.FromLTRB(metade + 4, area.Top, area.Right - 4, area.Bottom), CorDetalhe, formato | TextFormatFlags.Right);
    }
}
