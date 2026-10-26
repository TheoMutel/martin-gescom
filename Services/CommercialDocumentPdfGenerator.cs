using System.Globalization;
using System.Reflection;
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
        using var template = Assembly.GetExecutingAssembly()
            .GetManifestResourceStream("GestionMsDos.Resources.DocumentTemplate.pdf")
            ?? throw new InvalidOperationException("Le modèle PDF intégré est introuvable.");
        using var pdf = PdfReader.Open(template, PdfDocumentOpenMode.Modify);
        var page = pdf.Pages[0];
        using var graphics = XGraphics.FromPdfPage(page, XGraphicsPdfPageOptions.Append);

        DrawHeader(graphics, document);
        DrawLines(graphics, document);
        DrawTotals(graphics, document);
        pdf.Save(filePath);
    }

    private static void DrawHeader(XGraphics graphics, CommercialDocument document)
    {
        var bold = new XFont("Arial", 12, XFontStyleEx.Bold);
        var regular = new XFont("Arial", 8, XFontStyleEx.Regular);
        var title = document.Type switch
        {
            CommercialDocumentType.Invoice => "FACTURE",
            CommercialDocumentType.CreditNote => "AVOIR",
            CommercialDocumentType.Quote => "DEVIS",
            _ => "BON DE LIVRAISON"
        };
        if (!document.IsValidated)
        {
            title += " - BROUILLON";
        }
        DrawText(graphics, $"{title}  N° {document.Number}", 360, 202, 355, 17, bold, XStringFormats.Center);
        DrawText(graphics, $"Date : {document.Date.ToString("d", FrenchCulture)}", 360, 219, 355, 14, regular, XStringFormats.Center);

        var client = document.Client;
        var clientLines = new List<string> { client.Name };
        if (!string.IsNullOrWhiteSpace(client.Address))
        {
            clientLines.Add(client.Address);
        }
        var postalCity = $"{client.PostalCode} {client.City}".Trim();
        if (!string.IsNullOrWhiteSpace(postalCity))
        {
            clientLines.Add(postalCity);
        }
        if (!string.IsNullOrWhiteSpace(client.Siret))
        {
            clientLines.Add($"SIRET : {client.Siret}");
        }
        if (!string.IsNullOrWhiteSpace(client.MobilePhone))
        {
            clientLines.Add($"Tél. portable : {client.MobilePhone}");
        }

        if (document.DeliveryNoteNumbers.Count > 0)
        {
            clientLines.Add($"Bons de livraison : {string.Join(", ", document.DeliveryNoteNumbers)}");
        }

        for (var i = 0; i < clientLines.Count; i++)
        {
            DrawText(graphics, clientLines[i], 365, 237 + (i * 13), 345, 13, regular, XStringFormats.CenterLeft);
        }
    }

    private static void DrawLines(XGraphics graphics, CommercialDocument document)
    {
        var regular = new XFont("Arial", 8, XFontStyleEx.Regular);
        var small = new XFont("Arial", 7, XFontStyleEx.Regular);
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
            DrawText(graphics, line.Quantity.ToString("0.###", FrenchCulture), 432, y, 62, height, font, XStringFormats.CenterRight);

            if (showPrices)
            {
                    DrawText(graphics, FormatMoney(line.UnitPriceHt * document.AmountSign), 500, y, 113, height, font, XStringFormats.CenterRight);
                    DrawText(graphics, FormatMoney(line.TotalHt * document.AmountSign), 620, y, 112, height, font, XStringFormats.CenterRight);
            }
        }

        if (document.BillingFeeHt > 0)
        {
                var y = firstRowY + (document.Lines.Count * rowHeight);
                DrawText(graphics, "FRAIS", 58, y, 99, Math.Min(rowHeight, 18), font, XStringFormats.CenterLeft);
                DrawWrappedText(graphics, "Frais de facturation", 162, y, 265, rowHeight, font, lineHeight);
                DrawText(graphics, "1", 432, y, 62, Math.Min(rowHeight, 18), font, XStringFormats.CenterRight);
                if (showPrices)
                {
                    DrawText(graphics, FormatMoney(document.BillingFeeHt * document.AmountSign), 500, y, 113, Math.Min(rowHeight, 18), font, XStringFormats.CenterRight);
                    DrawText(graphics, FormatMoney(document.BillingFeeHt * document.AmountSign), 620, y, 112, Math.Min(rowHeight, 18), font, XStringFormats.CenterRight);
                }
        }
    }

    private static void DrawTotals(XGraphics graphics, CommercialDocument document)
    {
        var regular = new XFont("Arial", 7, XFontStyleEx.Regular);
        var showPrices = document.Type != CommercialDocumentType.DeliveryNote || document.Client.ShowPrices;

        if (showPrices)
        {
            DrawText(graphics, FormatMoney(document.TotalHt), 58, 1032, 99, 28, regular, XStringFormats.CenterRight);
            DrawText(graphics, document.VatRateLabel, 161, 1032, 78, 28, regular, XStringFormats.Center);
            DrawText(graphics, FormatMoney(document.TotalVat), 243, 1032, 97, 28, regular, XStringFormats.CenterRight);
            DrawText(graphics, document.PaymentTerms, 344, 1032, 289, 28, regular, XStringFormats.Center);
            DrawText(graphics, FormatMoney(document.TotalTtc), 638, 1032, 94, 28, regular, XStringFormats.CenterRight);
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
        XStringFormat format)
    {
        var rect = new XRect(x * TemplateScale, y * TemplateScale, width * TemplateScale, height * TemplateScale);
        var fittedFont = font;
        while (fittedFont.Size > 5 && graphics.MeasureString(text, fittedFont).Width > rect.Width)
        {
            fittedFont = new XFont("Arial", fittedFont.Size - 0.5, font.Style);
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
