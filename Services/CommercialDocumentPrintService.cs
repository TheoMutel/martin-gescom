using System.Drawing.Printing;
using GestionMsDos.Data;
using GestionMsDos.Domain;
using PDFtoImage;
using SkiaSharp;

namespace GestionMsDos.Services;

public static class CommercialDocumentPrintService
{
    private const int PrintDpi = 300;

    public static void Print(CommercialDocument document, IWin32Window owner)
    {
        var compactDelivery = document.Type == CommercialDocumentType.DeliveryNote
            ? ChooseDeliveryFormat(owner) : false;
        if (compactDelivery is null)
            return;
        var tempDirectory = Path.Combine(Path.GetTempPath(), "GestionMsDos");
        var tempFile = Path.Combine(tempDirectory, $"{Guid.NewGuid():N}.pdf");
        try
        {
            Directory.CreateDirectory(tempDirectory);
            if (compactDelivery.Value)
                CommercialDocumentPdfGenerator.SaveDeliveryCopies(document, tempFile, new DocumentOutputSettingsRepository().Get());
            else
                CommercialDocumentPdfGenerator.Save(document, tempFile);
            using var preview = new CommercialDocumentPreviewForm(tempFile, document);
            preview.ShowDialog(owner);
        }
        catch (Exception exception)
        {
            MessageBox.Show(owner,
                $"Impossible de préparer le document.\n{exception.Message}",
                "Erreur de document",
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
        }
        finally
        {
            if (File.Exists(tempFile))
            {
                try
                {
                    File.Delete(tempFile);
                }
                catch (IOException exception)
                {
                    MessageBox.Show(owner, $"Impossible de supprimer le fichier PDF temporaire :\n{exception.Message}",
                        "Nettoyage du document", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
                catch (UnauthorizedAccessException exception)
                {
                    MessageBox.Show(owner, $"Impossible de supprimer le fichier PDF temporaire :\n{exception.Message}",
                        "Nettoyage du document", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            }
        }
    }

    private static bool? ChooseDeliveryFormat(IWin32Window owner)
    {
        var choice = MessageBox.Show(owner,
            "Imprimer deux exemplaires du bon de livraison sur chaque feuille A4 ?\n\nOui : deux exemplaires par page.\nNon : format A4 habituel.",
            "Format du bon de livraison", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
        return choice switch
        {
            DialogResult.Yes => true,
            DialogResult.No => false,
            _ => null
        };
    }

    internal static void PrintPdf(string filePath, CommercialDocument document, IWin32Window owner)
    {
        using var pdfStream = File.OpenRead(filePath);
        var pageSizes = Conversion.GetPageSizes(pdfStream, leaveOpen: true);
        if (pageSizes.Count == 0)
        {
            throw new InvalidOperationException("Le document PDF ne contient aucune page.");
        }

        using var printDocument = new PrintDocument
        {
            DocumentName = document.IsCashSale ? "Vente comptant" : $"{document.Type} {document.Number}"
        };
        printDocument.DefaultPageSettings.Margins = new Margins(20, 20, 20, 20);
        printDocument.DefaultPageSettings.Landscape = pageSizes[0].Width > pageSizes[0].Height;
        var a4 = printDocument.PrinterSettings.IsValid
            ? printDocument.PrinterSettings.PaperSizes.Cast<PaperSize>()
                .FirstOrDefault(size => size.Kind == PaperKind.A4)
            : null;
        if (a4 is not null)
        {
            printDocument.DefaultPageSettings.PaperSize = a4;
        }
        printDocument.PrinterSettings.MinimumPage = 1;
        printDocument.PrinterSettings.MaximumPage = pageSizes.Count;
        printDocument.PrinterSettings.FromPage = 1;
        printDocument.PrinterSettings.ToPage = pageSizes.Count;

        var pageIndex = 0;
        var lastPage = pageSizes.Count - 1;
        printDocument.BeginPrint += (_, _) =>
        {
            var settings = printDocument.PrinterSettings;
            pageIndex = settings.PrintRange == PrintRange.SomePages ? settings.FromPage - 1 : 0;
            lastPage = settings.PrintRange == PrintRange.SomePages ? settings.ToPage - 1 : pageSizes.Count - 1;
        };
        printDocument.PrintPage += (_, e) =>
        {
            var graphics = e.Graphics
                ?? throw new InvalidOperationException("Le contexte d'impression n'est pas disponible.");
            pdfStream.Position = 0;
            using var renderedPage = Conversion.ToImages(
                    pdfStream,
                    [pageIndex],
                    leaveOpen: true,
                    options: new RenderOptions(Dpi: PrintDpi))
                .Single();
            using var png = renderedPage.Encode(SKEncodedImageFormat.Png, 100)
                ?? throw new InvalidOperationException("Impossible de convertir une page PDF en image.");
            using var imageStream = new MemoryStream(png.ToArray());
            using var image = Image.FromStream(imageStream);

            var bounds = RectangleF.Intersect(e.MarginBounds, e.PageSettings.PrintableArea);
            if (bounds.Width <= 0 || bounds.Height <= 0)
            {
                throw new InvalidOperationException("La zone imprimable est vide. Vérifiez le format du papier et les marges.");
            }
            var destination = FitPage(bounds, image.Width, image.Height);
            destination.Offset(-e.PageSettings.HardMarginX, -e.PageSettings.HardMarginY);
            graphics.DrawImage(image, destination);

            pageIndex++;
            e.HasMorePages = pageIndex <= lastPage;
        };

        using var dialog = new PrintDialog
        {
            Document = printDocument,
            UseEXDialog = true,
            AllowSomePages = pageSizes.Count > 1
        };
        if (dialog.ShowDialog(owner) == DialogResult.OK)
        {
            printDocument.Print();
        }
    }

    internal static RectangleF FitPage(RectangleF bounds, float width, float height)
    {
        var scale = Math.Min(bounds.Width / width, bounds.Height / height);
        var fittedWidth = width * scale;
        var fittedHeight = height * scale;
        return new RectangleF(
            bounds.Left + (bounds.Width - fittedWidth) / 2,
            bounds.Top + (bounds.Height - fittedHeight) / 2,
            fittedWidth,
            fittedHeight);
    }
}
