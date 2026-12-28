using GestionMsDos.Domain;
using PDFtoImage;
using SkiaSharp;

namespace GestionMsDos.Services;

internal sealed class CommercialDocumentPreviewForm : Form
{
    private readonly string _filePath;
    private readonly CommercialDocument _document;
    private readonly int _pageCount;
    private readonly PictureBox _picture = new();
    private readonly Label _pageLabel = new();
    private readonly Button _previous = new();
    private readonly Button _next = new();
    private int _pageIndex;

    public CommercialDocumentPreviewForm(string filePath, CommercialDocument document)
    {
        _filePath = filePath;
        _document = document;
        using (var stream = File.OpenRead(filePath))
        {
            _pageCount = Conversion.GetPageSizes(stream).Count;
        }
        if (_pageCount == 0)
        {
            throw new InvalidOperationException("Le document PDF ne contient aucune page.");
        }

        Text = "Aperçu du document";
        StartPosition = FormStartPosition.CenterParent;
        Size = new Size(950, 850);
        MinimumSize = new Size(600, 450);

        var toolbar = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 48,
            WrapContents = false,
            Padding = new Padding(6)
        };
        ConfigureButton(_previous, "Précédent", (_, _) => ShowPage(_pageIndex - 1));
        ConfigureButton(_next, "Suivant", (_, _) => ShowPage(_pageIndex + 1));
        _pageLabel.AutoSize = true;
        _pageLabel.Padding = new Padding(5, 9, 5, 0);
        var save = new Button();
        ConfigureButton(save, "Enregistrer en PDF", SavePdf);
        var print = new Button();
        ConfigureButton(print, "Imprimer", PrintPdf);
        var close = new Button();
        ConfigureButton(close, "Fermer", (_, _) => Close());
        toolbar.Controls.AddRange([_previous, _pageLabel, _next, save, print, close]);

        _picture.Dock = DockStyle.Fill;
        _picture.BackColor = Color.DimGray;
        _picture.SizeMode = PictureBoxSizeMode.Zoom;
        Controls.Add(_picture);
        Controls.Add(toolbar);
        ShowPage(0);
    }

    private static void ConfigureButton(Button button, string text, EventHandler click)
    {
        button.Text = text;
        button.AutoSize = true;
        button.Height = 30;
        button.Click += click;
    }

    private void ShowPage(int index)
    {
        if (index < 0 || index >= _pageCount)
        {
            return;
        }

        try
        {
            using var stream = File.OpenRead(_filePath);
            using var page = Conversion.ToImages(
                stream, [index], options: new RenderOptions(Dpi: 144)).Single();
            using var png = page.Encode(SKEncodedImageFormat.Png, 100)
                ?? throw new InvalidOperationException("Impossible de convertir la page PDF en image.");
            using var imageStream = new MemoryStream(png.ToArray());
            using var image = Image.FromStream(imageStream);
            var oldImage = _picture.Image;
            _picture.Image = new Bitmap(image);
            oldImage?.Dispose();
            _pageIndex = index;
            _pageLabel.Text = $"Page {index + 1} / {_pageCount}";
            _previous.Enabled = index > 0;
            _next.Enabled = index + 1 < _pageCount;
        }
        catch (Exception exception)
        {
            MessageBox.Show(this, $"Impossible d'afficher la page.\n{exception.Message}",
                "Erreur d'aperçu", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void SavePdf(object? sender, EventArgs e)
    {
        var name = string.Concat(_document.Number.Select(character =>
            Path.GetInvalidFileNameChars().Contains(character) ? '_' : character));
        using var dialog = new SaveFileDialog
        {
            Title = "Enregistrer le document en PDF",
            FileName = $"{(_document.IsCashSale ? "vente comptant" : string.IsNullOrWhiteSpace(name) ? "document" : name)}.pdf",
            Filter = "Document PDF (*.pdf)|*.pdf",
            DefaultExt = "pdf",
            AddExtension = true,
            OverwritePrompt = true
        };
        if (dialog.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }
        try
        {
            File.Copy(_filePath, dialog.FileName, overwrite: true);
        }
        catch (Exception exception)
        {
            MessageBox.Show(this, $"Impossible d'enregistrer le PDF.\n{exception.Message}",
                "Erreur d'enregistrement", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void PrintPdf(object? sender, EventArgs e)
    {
        try
        {
            CommercialDocumentPrintService.PrintPdf(_filePath, _document, this);
        }
        catch (Exception exception)
        {
            MessageBox.Show(this, $"Impossible d'imprimer le document.\n{exception.Message}",
                "Erreur d'impression", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _picture.Image?.Dispose();
        }
        base.Dispose(disposing);
    }
}
