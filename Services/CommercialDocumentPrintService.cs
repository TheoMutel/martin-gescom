using System.Drawing.Printing;
using System.Globalization;
using GestionMsDos.Data;
using GestionMsDos.Domain;

namespace GestionMsDos.Services;

public static class CommercialDocumentPrintService
{
    private static readonly CultureInfo FrenchCulture = CultureInfo.GetCultureInfo("fr-FR");

    public static void Print(CommercialDocument document, IWin32Window owner)
    {
        var outputSettings = new DocumentOutputSettingsRepository().Get();
        using var printDocument = new PrintDocument();
        printDocument.DocumentName = $"{document.Type} {document.Number}";
        printDocument.DefaultPageSettings.Margins = new Margins(50, 50, 45, 50);
        var rowIndex = 0;
        using var regular = new Font(outputSettings.FontFamily, (float)outputSettings.FontSize);
        using var bold = new Font(outputSettings.FontFamily, (float)outputSettings.FontSize, FontStyle.Bold);
        using var small = new Font(outputSettings.FontFamily, Math.Max(7, (float)outputSettings.FontSize - 1));

        printDocument.PrintPage += (_, e) =>
        {
            var graphics = e.Graphics ?? throw new InvalidOperationException("Le contexte d'impression n'est pas disponible.");
            var bounds = e.MarginBounds;
            var x = bounds.Left;
            var y = (float)bounds.Top;
            var width = bounds.Width;
            var title = GetTitle(document);
            graphics.DrawString(title, bold, Brushes.Black, x, y);
            y += bold.GetHeight(graphics) + 10;
            if (document.Type == CommercialDocumentType.Invoice)
            {
                graphics.DrawString($"Date : {document.Date.ToString("d", FrenchCulture)}",
                    regular, Brushes.Black, x, y);
            }
            else
            {
                graphics.DrawString($"N° {document.Number}    Date : {document.Date.ToString("d", FrenchCulture)}",
                    regular, Brushes.Black, x, y);
            }
            y += regular.GetHeight(graphics) + 6;
            graphics.DrawString($"Client : {document.Client.Code} - {document.Client.Name}",
                regular, Brushes.Black, x, y);
            y += regular.GetHeight(graphics) + 4;
            if (!string.IsNullOrWhiteSpace(document.Client.Address))
            {
                graphics.DrawString(document.Client.Address, regular, Brushes.Black, x, y);
                y += regular.GetHeight(graphics) + 3;
            }
            var postalCity = $"{document.Client.PostalCode} {document.Client.City}".Trim();
            if (!string.IsNullOrWhiteSpace(postalCity))
            {
                graphics.DrawString(postalCity, regular, Brushes.Black, x, y);
                y += regular.GetHeight(graphics) + 3;
            }
            if (document.DeliveryNoteNumbers.Count > 0)
            {
                graphics.DrawString($"Bons de livraison : {string.Join(", ", document.DeliveryNoteNumbers)}",
                    small, Brushes.Black, x, y);
                y += small.GetHeight(graphics) + 5;
            }

            y += 8;
            var showPrices = document.Type != CommercialDocumentType.DeliveryNote || document.Client.ShowPrices;
            var codeWidth = width * 0.18f;
            var quantityWidth = width * 0.11f;
            var priceWidth = showPrices ? width * 0.16f : 0;
            var totalWidth = showPrices ? width * 0.17f : 0;
            var descriptionWidth = width - codeWidth - quantityWidth - priceWidth - totalWidth;
            using var headerBrush = new SolidBrush(Color.FromArgb(230, 238, 232));
            var headerHeight = Math.Max(regular.GetHeight(graphics) + 8, 24);
            graphics.FillRectangle(headerBrush, x, y, width, headerHeight);
            graphics.DrawRectangle(Pens.Black, x, y, width, headerHeight);
            graphics.DrawString("Code", bold, Brushes.Black, x + 3, y + 3);
            graphics.DrawString("Désignation", bold, Brushes.Black, x + codeWidth + 3, y + 3);
            graphics.DrawString("Qté", bold, Brushes.Black, x + codeWidth + descriptionWidth + 3, y + 3);
            if (showPrices)
            {
                graphics.DrawString("Prix HT", bold, Brushes.Black, x + codeWidth + descriptionWidth + quantityWidth + 3, y + 3);
                graphics.DrawString("Total HT", bold, Brushes.Black,
                    x + codeWidth + descriptionWidth + quantityWidth + priceWidth + 3, y + 3);
            }
            y += headerHeight;

            var rowHeight = Math.Max(regular.GetHeight(graphics) + 8, 25);
            var rows = document.Lines.Count + (document.BillingFeeHt > 0 ? 1 : 0);
            while (rowIndex < rows && y + rowHeight < bounds.Bottom - rowHeight * 3)
            {
                var isFee = rowIndex == document.Lines.Count;
                var line = isFee ? null : document.Lines[rowIndex];
                var code = isFee ? "FRAIS" : line!.ArticleCode;
                var designation = isFee ? "Frais de facturation" : line!.Designation;
                var quantity = isFee ? "1" : line!.Quantity.ToString("0.###", FrenchCulture);
                var unitPrice = isFee ? document.BillingFeeHt : line!.UnitPriceHt;
                var totalHt = isFee ? document.BillingFeeHt : line!.TotalHt;
                graphics.DrawRectangle(Pens.LightGray, x, y, width, rowHeight);
                graphics.DrawString(code, regular, Brushes.Black,
                    new RectangleF(x + 3, y + 3, codeWidth - 6, rowHeight - 4), StringFormat.GenericDefault);
                graphics.DrawString(designation, regular, Brushes.Black,
                    new RectangleF(x + codeWidth + 3, y + 3, descriptionWidth - 6, rowHeight - 4), StringFormat.GenericDefault);
                using var rightAligned = new StringFormat { Alignment = StringAlignment.Far };
                graphics.DrawString(quantity, regular, Brushes.Black,
                    new RectangleF(x + codeWidth + descriptionWidth + 3, y + 3, quantityWidth - 6, rowHeight - 4),
                    rightAligned);
                if (showPrices)
                {
                    graphics.DrawString(FormatMoney(unitPrice * document.AmountSign), regular, Brushes.Black,
                        new RectangleF(x + codeWidth + descriptionWidth + quantityWidth + 3, y + 3, priceWidth - 6, rowHeight - 4),
                        rightAligned);
                    graphics.DrawString(FormatMoney(totalHt * document.AmountSign), regular, Brushes.Black,
                        new RectangleF(x + codeWidth + descriptionWidth + quantityWidth + priceWidth + 3, y + 3, totalWidth - 6, rowHeight - 4),
                        rightAligned);
                }
                y += rowHeight;
                rowIndex++;
            }

            if (rowIndex < rows)
            {
                e.HasMorePages = true;
                return;
            }

            if (showPrices)
            {
                var totalY = Math.Min(y + 14, bounds.Bottom - bold.GetHeight(graphics) * 3);
                graphics.DrawString($"Total HT : {FormatMoney(document.TotalHt)}", regular, Brushes.Black, x, totalY);
                graphics.DrawString($"TVA : {FormatMoney(document.TotalVat)}", regular, Brushes.Black, x, totalY + regular.GetHeight(graphics) + 4);
                graphics.DrawString($"TOTAL TTC : {FormatMoney(document.TotalTtc)}", bold, Brushes.Black,
                    x, totalY + (regular.GetHeight(graphics) + 4) * 2);
            }
            if (!string.IsNullOrWhiteSpace(document.PaymentTerms))
            {
                graphics.DrawString($"Conditions : {document.PaymentTerms}", small, Brushes.Black,
                    x, bounds.Bottom - small.GetHeight(graphics));
            }
            e.HasMorePages = false;
        };

        using var dialog = new PrintDialog
        {
            Document = printDocument,
            UseEXDialog = true,
            AllowSomePages = true
        };
        if (dialog.ShowDialog(owner) == DialogResult.OK)
        {
            printDocument.Print();
        }
    }

    private static string GetTitle(CommercialDocument document)
    {
        if (document.Type == CommercialDocumentType.Invoice)
        {
            return CommercialDocumentTitleFormatter.GetInvoiceTitle(document);
        }

        var title = document.Type switch
        {
            CommercialDocumentType.CreditNote => "AVOIR",
            CommercialDocumentType.Quote => "DEVIS",
            _ => "BON DE LIVRAISON"
        };
        return document.IsValidated ? title : $"{title} - BROUILLON";
    }

    private static string FormatMoney(decimal amount) => $"{amount.ToString("N2", FrenchCulture)} €";
}
