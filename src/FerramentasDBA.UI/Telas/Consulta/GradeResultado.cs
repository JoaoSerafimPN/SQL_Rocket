using System.Text;
using FerramentasDBA.Classes.Consulta;
using FerramentasDBA.Classes.Models;

namespace FerramentasDBA.UI.Telas.Consulta;

/// <summary>
/// Grade de um resultado. Usa o modo virtual do DataGridView: os valores são
/// lidos da memória só quando a célula aparece, então milhares de linhas não
/// travam a tela.
/// </summary>
internal sealed class GradeResultado : DataGridView
{
    private static readonly Color CorNulo = Color.FromArgb(150, 160, 175);
    private const int MaximoBytesNaCelula = 64;

    private readonly ConjuntoResultadoDto _conjunto;

    public GradeResultado(ConjuntoResultadoDto conjunto)
    {
        _conjunto = conjunto;

        DoubleBuffered = true;
        VirtualMode = true;
        ReadOnly = true;
        AllowUserToAddRows = false;
        AllowUserToDeleteRows = false;
        AllowUserToResizeRows = false;
        AllowUserToOrderColumns = true;
        BackgroundColor = Color.White;
        BorderStyle = BorderStyle.None;
        GridColor = Color.FromArgb(225, 230, 238);
        SelectionMode = DataGridViewSelectionMode.CellSelect;
        DefaultCellStyle.SelectionBackColor = Color.FromArgb(200, 218, 250);
        DefaultCellStyle.SelectionForeColor = Color.Black;
        ClipboardCopyMode = DataGridViewClipboardCopyMode.EnableWithoutHeaderText;
        RowHeadersWidth = 60;
        RowHeadersWidthSizeMode = DataGridViewRowHeadersWidthSizeMode.DisableResizing;
        ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.AutoSize;

        for (var i = 0; i < conjunto.Colunas.Count; i++)
        {
            Columns.Add(new DataGridViewTextBoxColumn
            {
                HeaderText = conjunto.Colunas[i],
                SortMode = DataGridViewColumnSortMode.NotSortable,
                Width = CalcularLargura(i),
                // A soma dos pesos tem teto de 65.535: com o padrão (100),
                // mais de 655 colunas lançaria exceção.
                FillWeight = 1
            });
        }

        RowCount = conjunto.Linhas.Count;

        var menu = new ContextMenuStrip();
        menu.Items.Add("Copiar", null, (_, _) => Copiar(comCabecalho: false));
        menu.Items.Add("Copiar com cabeçalho", null, (_, _) => Copiar(comCabecalho: true));
        menu.Items.Add("Selecionar tudo", null, (_, _) => SelectAll());
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Exportar para CSV (Excel)...", null, (_, _) => ExportarCsv());
        ContextMenuStrip = menu;
    }

    protected override void OnCellValueNeeded(DataGridViewCellValueEventArgs e)
    {
        if (e.RowIndex < _conjunto.Linhas.Count)
        {
            e.Value = FormatadorValor.ParaTexto(_conjunto.Linhas[e.RowIndex][e.ColumnIndex], MaximoBytesNaCelula);
        }
    }

    protected override void OnCellFormatting(DataGridViewCellFormattingEventArgs e)
    {
        base.OnCellFormatting(e);
        if (e.RowIndex >= 0 && e.RowIndex < _conjunto.Linhas.Count && e.CellStyle is not null &&
            _conjunto.Linhas[e.RowIndex][e.ColumnIndex] is null)
        {
            e.CellStyle.ForeColor = CorNulo;
        }
    }

    protected override void OnRowPostPaint(DataGridViewRowPostPaintEventArgs e)
    {
        base.OnRowPostPaint(e);
        TextRenderer.DrawText(e.Graphics, (e.RowIndex + 1).ToString(), Font,
            new Rectangle(e.RowBounds.Left, e.RowBounds.Top, RowHeadersWidth - 6, e.RowBounds.Height), CorNulo,
            TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            ContextMenuStrip?.Dispose();
        }

        base.Dispose(disposing);
    }

    public void ExportarCsv()
    {
        using var dialogo = new SaveFileDialog
        {
            Filter = "CSV (separado por ponto e vírgula)|*.csv", DefaultExt = "csv", FileName = "resultado.csv"
        };
        if (dialogo.ShowDialog(FindForm()) != DialogResult.OK)
        {
            return;
        }

        try
        {
            // Com BOM, para o Excel reconhecer os acentos.
            File.WriteAllText(dialogo.FileName, FormatadorValor.ParaCsv(_conjunto), new UTF8Encoding(true));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            MessageBox.Show(FindForm(), "Não foi possível salvar o arquivo.\n\n" + ex.Message, "SQL Rocket",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }

        if (_conjunto.Truncado)
        {
            MessageBox.Show(FindForm(),
                $"Foram exportadas as {_conjunto.Linhas.Count:N0} linhas mostradas, mas a consulta tem mais.\n\n" +
                "Aumente \"Máx. linhas\" (0 = todas) e execute de novo para exportar tudo.",
                "SQL Rocket", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
    }

    private void Copiar(bool comCabecalho)
    {
        ClipboardCopyMode = comCabecalho
            ? DataGridViewClipboardCopyMode.EnableAlwaysIncludeHeaderText
            : DataGridViewClipboardCopyMode.EnableWithoutHeaderText;
        try
        {
            if (GetClipboardContent() is { } conteudo)
            {
                Clipboard.SetDataObject(conteudo);
            }
        }
        finally
        {
            ClipboardCopyMode = DataGridViewClipboardCopyMode.EnableWithoutHeaderText;
        }
    }

    private int CalcularLargura(int coluna)
    {
        var largura = TextRenderer.MeasureText(_conjunto.Colunas[coluna], Font).Width + 24;
        foreach (var linha in _conjunto.Linhas.Take(30))
        {
            var texto = FormatadorValor.ParaTexto(linha[coluna], MaximoBytesNaCelula);
            largura = Math.Max(largura, TextRenderer.MeasureText(texto.Length > 80 ? texto[..80] : texto, Font).Width + 14);
        }

        return Math.Clamp(largura, 60, 380);
    }
}
