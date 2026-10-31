using System.Globalization;
using System.Reflection;
using GestionMsDos.Data;
using GestionMsDos.Domain;
using PdfSharp.Drawing;
using PdfSharp.Fonts;
using PdfSharp.Pdf.IO;

namespace GestionMsDos.Services;

public static class CommercialDocumentPdfGenerator
{
    private const double TemplateScale = 0.75;
    private static readonly CultureInfo FrenchCulture = CultureInfo.GetCultureInfo("fr-FR");

    static CommercialDocumentPdfGenerator()
    {
        GlobalFontSettings.UseWindowsFontsUnderWindows = true;
    }

    public static void Save(CommercialDocument document, string filePath)
    {
        var settings = new DocumentOutputSettingsRepository().Get();
        using var template = Assembly.GetExecutingAssembly()
            .GetManifestResourceStream("GestionMsDos.Resources.DocumentTemplate.pdf")
            ?? throw new InvalidOperationException("Le modèle PDF intégré est introuvable.");
        using var pdf = PdfReader.Open(template, PdfDocumentOpenMode.Modify);
        var page = pdf.Pages[0];
        using var graphics = XGraphics.FromPdfPage(page, XGraphicsPdfPageOptions.Append);

        DrawHeader(graphics, document, settings);
        DrawLines(graphics, document, settings);
        DrawTotals(graphics, document, settings);
        pdf.Save(filePath);
    }

    private static void DrawHeader(XGraphics graphics, CommercialDocument document, DocumentOutputSettings settings)
    {
        var titleFont = new XFont(
            settings.FontFamily,
            Math.Clamp((double)settings.FontSize + 5, 16, 18),
            XFontStyleEx.Bold);
        var dateFont = new XFont(
            settings.FontFamily,
            Math.Clamp((double)settings.FontSize + 3, 13, 15),
            XFontStyleEx.Regular);
        var clientFont = new XFont(
            settings.FontFamily,
            Math.Min(16, (double)settings.FontSize + 2),
            XFontStyleEx.Regular);
        var title = document.Type == CommercialDocumentType.Invoice
            ? CommercialDocumentTitleFormatter.GetInvoiceTitle(document)
            : document.Type switch
        {
            CommercialDocumentType.CreditNote => "AVOIR",
            CommercialDocumentType.Quote => "DEVIS",
            _ => "BON DE LIVRAISON"
        };
        DrawText(graphics, title, 70, 198, 270, 24, titleFont, XStringFormats.Center, settings.FontFamily);
        if (document.Type != CommercialDocumentType.Invoice)
        {
            DrawText(graphics, $"N° {document.Number}", 70, 220, 270, 18, dateFont, XStringFormats.Center, settings.FontFamily);
        }
        DrawText(graphics, $"Date : {document.Date.ToString("d", FrenchCulture)}",
            70, document.Type == CommercialDocumentType.Invoice ? 226 : 238,
            270, 20, dateFont, XStringFormats.Center, settings.FontFamily);

        var client = document.Client;
        var clientLines = new List<string> { client.Name, $"Code client : {client.Code}" };
        if (!string.IsNullOrWhiteSpace(client.Address))
        {
            clientLines.Add(client.Address);
        }
        var postalCity = $"{client.PostalCode} {client.City}".Trim();
        if (!string.IsNullOrWhiteSpace(postalCity))
        {
            clientLines.Add(postalCity);
        }
        if (document.Type != CommercialDocumentType.Invoice && !string.IsNullOrWhiteSpace(client.Siret))
        {
            clientLines.Add($"SIRET : {client.Siret}");
        }
        if (document.Type != CommercialDocumentType.Invoice && !string.IsNullOrWhiteSpace(client.MobilePhone))
        {
            clientLines.Add($"Tél. portable : {client.MobilePhone}");
        }

        if (document.DeliveryNoteNumbers.Count > 0)
        {
            clientLines.Add($"Bons de livraison : {string.Join(", ", document.DeliveryNoteNumbers)}");
        }

        const double clientTextTop = 217;
        var availableClientHeight = 351d - clientTextTop;
        var clientLineHeight = Math.Min(
            Math.Max(15, (double)settings.FontSize * 1.35),
            availableClientHeight / Math.Max(clientLines.Count, 1));
        for (var i = 0; i < clientLines.Count; i++)
        {
            DrawText(graphics, clientLines[i], 365, clientTextTop + (i * clientLineHeight), 345, clientLineHeight,
                clientFont, XStringFormats.Center, settings.FontFamily);
        }
    }

    private static void DrawLines(XGraphics graphics, CommercialDocument document, DocumentOutputSettings settings)
    {
        var regular = new XFont(settings.FontFamily, (double)settings.FontSize, XFontStyleEx.Regular);
        var small = new XFont(settings.FontFamily, Math.Max(7, (double)settings.FontSize - 2), XFontStyleEx.Regular);
        var firstRowY = 351d;
        var tableBottom = 975d;
        var rowCount = document.Lines.Count + (document.BillingFeeHt > 0 ? 1 : 0);
        var rowHeight = (tableBottom - firstRowY) / Math.Max(rowCount, 1);
        var font = rowHeight < 16 ? small : regular;
        var lineHeight = font.Size * 1.3;
        var showPrices = document.Type != CommercialDocumentType.DeliveryNote || document.Client.ShowPrices;

        for (var i = 0; i < document.Lines.Count; i++)
        {
            var line = document.Lines[i];
            var y = firstRowY + (i * rowHeight);
            var height = Math.Min(rowHeight, 18);
            DrawWrappedText(graphics, line.ArticleCode, 58, y, 99, rowHeight, font, lineHeight);
            DrawWrappedText(graphics, line.Designation, 162, y, 265, rowHeight, font, lineHeight);
            DrawText(graphics, line.Quantity.ToString("0.###", FrenchCulture), 432, y, 62, height, font, XStringFormats.CenterRight, settings.FontFamily);

            if (showPrices)
            {
                    DrawText(graphics, FormatMoney(line.UnitPriceHt * document.AmountSign), 500, y, 113, height, font, XStringFormats.CenterRight, settings.FontFamily);
                    DrawText(graphics, FormatMoney(line.TotalHt * document.AmountSign), 620, y, 112, height, font, XStringFormats.CenterRight, settings.FontFamily);
            }
        }

        if (document.BillingFeeHt > 0)
        {
                var y = firstRowY + (document.Lines.Count * rowHeight);
                DrawText(graphics, "FRAIS", 58, y, 99, Math.Min(rowHeight, 18), font, XStringFormats.CenterLeft, settings.FontFamily);
                DrawWrappedText(graphics, "Frais de facturation", 162, y, 265, rowHeight, font, lineHeight);
                DrawText(graphics, "1", 432, y, 62, Math.Min(rowHeight, 18), font, XStringFormats.CenterRight, settings.FontFamily);
                if (showPrices)
                {
                    DrawText(graphics, FormatMoney(document.BillingFeeHt * document.AmountSign), 500, y, 113, Math.Min(rowHeight, 18), font, XStringFormats.CenterRight, settings.FontFamily);
                    DrawText(graphics, FormatMoney(document.BillingFeeHt * document.AmountSign), 620, y, 112, Math.Min(rowHeight, 18), font, XStringFormats.CenterRight, settings.FontFamily);
                }
        }
    }

    private static void DrawTotals(XGraphics graphics, CommercialDocument document, DocumentOutputSettings settings)
    {
        var regular = new XFont(settings.FontFamily, Math.Max(7, (double)settings.FontSize - 2), XFontStyleEx.Regular);
        var total = new XFont(settings.FontFamily, Math.Max(9, (double)settings.FontSize), XFontStyleEx.Bold);
        var showPrices = document.Type != CommercialDocumentType.DeliveryNote || document.Client.ShowPrices;

        if (showPrices)
        {
            DrawText(graphics, FormatMoney(document.TotalHt), 58, 1032, 99, 28, regular, XStringFormats.CenterRight, settings.FontFamily);
            DrawText(graphics, document.VatRateLabel, 161, 1032, 78, 28, regular, XStringFormats.Center, settings.FontFamily);
            DrawText(graphics, FormatMoney(document.TotalVat), 243, 1032, 97, 28, regular, XStringFormats.CenterRight, settings.FontFamily);
            DrawText(graphics, document.PaymentTerms, 344, 1032, 289, 28, regular, XStringFormats.Center, settings.FontFamily);
            DrawText(graphics, FormatMoney(document.TotalTtc), 638, 1032, 94, 28, total, XStringFormats.CenterRight, settings.FontFamily);
        }
    }

    private static void DrawText(
        XGraphics graphics,
        string text,
        double x,
        double y,
        double width,
        double height,
        XFont font,
        XStringFormat format,
        string fontFamily)
    {
        var rect = new XRect(x * TemplateScale, y * TemplateScale, width * TemplateScale, height * TemplateScale);
        var fittedFont = font;
        while (fittedFont.Size > 5 && graphics.MeasureString(text, fittedFont).Width > rect.Width)
        {
            fittedFont = new XFont(fontFamily, fittedFont.Size - 0.5, font.Style);
        }

        var fittedText = text;
        if (graphics.MeasureString(fittedText, fittedFont).Width > rect.Width)
        {
            const string ellipsis = "...";
            while (fittedText.Length > 0
                   && graphics.MeasureString(fittedText + ellipsis, fittedFont).Width > rect.Width)
            {
                fittedText = fittedText[..^1];
            }
            fittedText = fittedText.Length == 0 ? string.Empty : fittedText + ellipsis;
        }

        var state = graphics.Save();
        graphics.IntersectClip(rect);
        graphics.DrawString(
            fittedText,
            fittedFont,
            XBrushes.Black,
            rect,
            format);
        graphics.Restore(state);
    }

    private static void DrawWrappedText(
        XGraphics graphics,
        string text,
        double x,
        double y,
        double width,
        double rowHeight,
        XFont font,
        double lineHeight)
    {
        var rect = new XRect(
            x * TemplateScale,
            y * TemplateScale,
            width * TemplateScale,
            Math.Max(0, rowHeight * TemplateScale - 2));
        var maximumHeight = Math.Min(rect.Height, 60 * TemplateScale);
        var maximumLines = Math.Max(1, (int)(maximumHeight / (lineHeight * TemplateScale)));
        var availableWidth = rect.Width - 4;
        var lines = WrapText(graphics, text, font, availableWidth, maximumLines, out var truncated);
        if (truncated && lines.Count > 0)
        {
            var lastLine = lines[^1];
            const string ellipsis = "...";
            while (lastLine.Length > 0
                   && graphics.MeasureString(lastLine + ellipsis, font).Width > availableWidth)
            {
                lastLine = lastLine[..^1];
            }
            lines[^1] = lastLine.Length == 0 ? string.Empty : lastLine + ellipsis;
        }

        var state = graphics.Save();
        graphics.IntersectClip(rect);
        for (var index = 0; index < lines.Count; index++)
        {
            graphics.DrawString(
                lines[index],
                font,
                XBrushes.Black,
                new XRect(
                    rect.X + 2,
                    rect.Y + (index * lineHeight * TemplateScale),
                    availableWidth,
                    lineHeight * TemplateScale),
                XStringFormats.TopLeft);
        }
        graphics.Restore(state);
    }

    private static List<string> WrapText(
        XGraphics graphics,
        string text,
        XFont font,
        double availableWidth,
        int maximumLines,
        out bool truncated)
    {
        var lines = new List<string>();
        var currentLine = string.Empty;
        truncated = false;

        foreach (var word in text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
        {
            if (graphics.MeasureString(word, font).Width > availableWidth)
            {
                if (currentLine.Length > 0)
                {
                    lines.Add(currentLine);
                    currentLine = string.Empty;
                    if (lines.Count == maximumLines)
                    {
                        truncated = true;
                        return lines;
                    }
                }

                foreach (var character in word)
                {
                    if (graphics.MeasureString(currentLine + character, font).Width > availableWidth
                        && currentLine.Length > 0)
                    {
                        lines.Add(currentLine);
                        currentLine = string.Empty;
                        if (lines.Count == maximumLines)
                        {
                            truncated = true;
                            return lines;
                        }
                    }
                    currentLine += character;
                }
                continue;
            }

            var candidate = currentLine.Length == 0 ? word : $"{currentLine} {word}";
            if (graphics.MeasureString(candidate, font).Width > availableWidth && currentLine.Length > 0)
            {
                lines.Add(currentLine);
                currentLine = word;
                if (lines.Count == maximumLines)
                {
                    truncated = true;
                    return lines;
                }
            }
            else
            {
                currentLine = candidate;
            }
        }

        if (currentLine.Length > 0)
        {
            if (lines.Count == maximumLines)
            {
                truncated = true;
            }
            else
            {
                lines.Add(currentLine);
            }
        }

        return lines;
    }

    private static string FormatMoney(decimal amount)
    {
        return $"{amount.ToString("N2", FrenchCulture)} €";
    }
}
