using System.Globalization;
using GestionMsDos.Data;
using GestionMsDos.Domain;
using PdfSharp.Drawing;
using PdfSharp.Fonts;
using PdfSharp.Pdf;

namespace GestionMsDos.Services;

public static class CommercialDocumentPdfGenerator
{
    private const double TemplateScale = 0.75;
    private const double CompactDeliveryScale = 0.8;
    private const double CompactTableBottom = 590;
    private const double CompactFooterOffset = -393;
    private static readonly CultureInfo FrenchCulture = CultureInfo.GetCultureInfo("fr-FR");

    static CommercialDocumentPdfGenerator()
    {
        GlobalFontSettings.UseWindowsFontsUnderWindows = true;
    }

    public static void Save(CommercialDocument document, string filePath)
    {
        var settings = new DocumentOutputSettingsRepository().Get();
        SaveSingle(document, filePath, settings);
    }

    internal static void SaveSingle(
        CommercialDocument document,
        string filePath,
        DocumentOutputSettings settings)
    {
        using var pdf = new PdfDocument();

        var rowsPerPage = GetRowsPerPage(settings);
        var totalRows = document.Lines.Count + (document.BillingFeeHt > 0 ? 1 : 0);
        var pageCount = Math.Max(1, (totalRows + rowsPerPage - 1) / rowsPerPage);
        for (var pageIndex = 0; pageIndex < pageCount; pageIndex++)
        {
            var page = pdf.AddPage();
            page.Width = XUnit.FromPoint(595.92);
            page.Height = XUnit.FromPoint(842.88);
            using var graphics = XGraphics.FromPdfPage(page);

            CommercialDocumentTemplate.Draw(graphics, settings);
            DrawHeader(graphics, document, settings);
            var firstRowIndex = pageIndex * rowsPerPage;
            var rowsOnPage = Math.Min(rowsPerPage, totalRows - firstRowIndex);
            DrawLines(graphics, document, settings, firstRowIndex, rowsOnPage);
            if (pageIndex == pageCount - 1)
            {
                DrawTotals(graphics, document, settings);
            }
        }

        pdf.Save(filePath);
    }

    internal static void SaveDeliveryCopies(CommercialDocument document, string filePath, DocumentOutputSettings settings)
    {
        if (document.Type != CommercialDocumentType.DeliveryNote)
            throw new ArgumentException("Le format double est réservé aux bons de livraison.", nameof(document));

        using var pdf = new PdfDocument();
        var rowsPerPage = GetRowsPerPage(settings, CompactTableBottom);
        var totalRows = document.Lines.Count + (document.BillingFeeHt > 0 ? 1 : 0);
        var pageCount = Math.Max(1, (totalRows + rowsPerPage - 1) / rowsPerPage);
        for (var pageIndex = 0; pageIndex < pageCount; pageIndex++)
        {
            var page = pdf.AddPage();
            page.Width = XUnit.FromPoint(595.92);
            page.Height = XUnit.FromPoint(842.88);
            using var graphics = XGraphics.FromPdfPage(page);
            for (var copy = 0; copy < 2; copy++)
            {
                var state = graphics.Save();
                graphics.IntersectClip(new XRect(0, copy * 421.44, 595.92, 421.44));
                graphics.TranslateTransform((595.92 * (1 - CompactDeliveryScale)) / 2, copy * 421.44);
                graphics.ScaleTransform(CompactDeliveryScale, CompactDeliveryScale);
                CommercialDocumentTemplate.Draw(graphics, settings, compactDelivery: true);
                DrawHeader(graphics, document, settings);
                var firstRowIndex = pageIndex * rowsPerPage;
                var rowsOnPage = Math.Min(rowsPerPage, totalRows - firstRowIndex);
                DrawLines(graphics, document, settings, firstRowIndex, rowsOnPage);
                if (pageIndex == pageCount - 1)
                    DrawTotals(graphics, document, settings, CompactFooterOffset);
                graphics.Restore(state);
            }
        }
        pdf.Save(filePath);
    }

    private static void DrawHeader(XGraphics graphics, CommercialDocument document, DocumentOutputSettings settings)
    {
        var titleFont = new XFont(
            settings.FontFamily,
            Math.Clamp((double)settings.FontSize + 2, 11, 16),
            XFontStyleEx.Bold);
        var dateFont = new XFont(
            settings.FontFamily,
            Math.Clamp((double)settings.FontSize, 9, 14),
            XFontStyleEx.Regular);
        var clientFont = new XFont(
            settings.FontFamily,
            Math.Min(14, (double)settings.FontSize),
            XFontStyleEx.Regular);
        var titleId = document.Type switch
        {
            CommercialDocumentType.Invoice => "title.invoice",
            CommercialDocumentType.CreditNote => "title.credit",
            CommercialDocumentType.Quote => "title.quote",
            _ => "title.delivery"
        };
        var titleLabel = DocumentLayout.Style(settings, titleId)?.Text ?? DocumentLayout.Get(titleId).Text!;
        var title = document.IsCashSale ? "VENTE COMPTANT" : document.Type == CommercialDocumentType.Invoice
            ? $"{titleLabel} {CommercialDocumentTitleFormatter.GetInvoiceTitle(document)["FACTURE N° ".Length..]}"
            : titleLabel;
        DrawText(graphics, title, 57, 204, 330, 22, titleFont, XStringFormats.CenterLeft, settings.FontFamily, settings, titleId);
        if (document.Type != CommercialDocumentType.Invoice)
        {
            var number = CommercialDocumentTitleFormatter.GetDraftDocumentNumber(document);
            DrawText(graphics, $"{DocumentLayout.Style(settings, "number")?.Text ?? "N°"} {number}", 57, 225, 330, 18, dateFont, XStringFormats.CenterLeft, settings.FontFamily, settings, "number");
        }
        DrawText(graphics, $"{DocumentLayout.Style(settings, "date")?.Text ?? "Date :"} {document.Date.ToString("d", FrenchCulture)}",
            57, document.Type == CommercialDocumentType.Invoice ? 226 : 243,
            330, 20, dateFont, XStringFormats.CenterLeft, settings.FontFamily, settings, "date");

        var client = document.Client;
        var clientLines = new List<(string Id, string Value)>();
        if (!string.IsNullOrWhiteSpace(client.Address))
        {
            clientLines.Add(("client.address", client.Address));
        }
        var postalCity = $"{client.PostalCode} {client.City}".Trim();
        if (!string.IsNullOrWhiteSpace(postalCity))
        {
            clientLines.Add(("client.city", postalCity));
        }
        const double clientTextTop = 204;
        var availableClientHeight = 302d - clientTextTop;
        var clientLineHeight = Math.Min(
            Math.Max(15, (double)settings.FontSize * 1.35),
            availableClientHeight / (clientLines.Count + 1));
        var clientNameHeight = DrawClientName(
            graphics, client.Name, 405, clientTextTop, 322, clientLineHeight,
            availableClientHeight, clientLines.Count, clientFont, settings);
        var remainingClientHeight = availableClientHeight - clientNameHeight;
        var followingLineHeight = clientLines.Count == 0
            ? 0
            : Math.Min(Math.Max(15, (double)settings.FontSize * 1.35),
                remainingClientHeight / clientLines.Count);
        for (var i = 0; i < clientLines.Count; i++)
        {
            DrawText(graphics, clientLines[i].Value, 405,
                clientTextTop + clientNameHeight + (i * followingLineHeight), 322, followingLineHeight,
                clientFont, XStringFormats.CenterLeft, settings.FontFamily, settings, clientLines[i].Id);
        }
        var clientInfoFont = new XFont(settings.FontFamily, Math.Min(10, (double)settings.FontSize));
        DrawText(graphics, client.Code, 155, 327, 137, 18, clientInfoFont, XStringFormats.CenterLeft, settings.FontFamily, settings, "info.value.0");
        DrawText(graphics, client.VatNumber, 155, 346, 137, 18, clientInfoFont, XStringFormats.CenterLeft, settings.FontFamily, settings, "info.value.1");
        DrawText(graphics, client.Siret, 155, 365, 137, 18, clientInfoFont, XStringFormats.CenterLeft, settings.FontFamily, settings, "info.value.2");
    }

    private static int GetRowsPerPage(DocumentOutputSettings settings, double tableBottom = 975)
    {
        const double firstRowY = 418;
        var rowHeight = GetRowHeight(settings);
        var maxOffset = Enumerable.Range(0, 5)
            .Select(index => DocumentLayout.Style(settings, $"table.value.{index}")?.OffsetY ?? 0)
            .Concat(new[] {
                DocumentLayout.Style(settings, "fee.reference")?.OffsetY ?? 0,
                DocumentLayout.Style(settings, "fee.label")?.OffsetY ?? 0 }).Max();
        var rows = (int)Math.Floor((tableBottom - firstRowY - Math.Max(0, maxOffset)) / rowHeight);
        if (rows < 1)
            throw new InvalidOperationException("Les valeurs des articles sont placées trop bas dans le tableau.");
        return rows;
    }

    private static void DrawLines(
        XGraphics graphics,
        CommercialDocument document,
        DocumentOutputSettings settings,
        int firstRowIndex,
        int rowCount)
    {
        var regular = new XFont(settings.FontFamily, (double)settings.FontSize, XFontStyleEx.Regular);
        var firstRowY = 418d;
        var rowHeight = GetRowHeight(settings);
        var lineHeight = regular.Size * 1.3;
        var showPrices = document.Type != CommercialDocumentType.DeliveryNote || document.Client.ShowPrices;

        for (var rowOffset = 0; rowOffset < rowCount; rowOffset++)
        {
            var rowIndex = firstRowIndex + rowOffset;
            var y = firstRowY + (rowOffset * rowHeight);
            var height = rowHeight;
            if (rowIndex < document.Lines.Count)
            {
                var line = document.Lines[rowIndex];
                DrawWrappedText(graphics, line.ArticleCode, 58, y, 94, rowHeight, regular, lineHeight, settings, "table.value.0");
                DrawWrappedText(graphics, line.Designation, 154, y, 274, rowHeight, regular, lineHeight, settings, "table.value.1");
                DrawText(graphics, DocumentQuantityFormat.Format(line.Quantity),
                    432, y, 56, height, regular, XStringFormats.CenterRight, settings.FontFamily, settings, "table.value.2");

                if (showPrices)
                {
                    DrawText(graphics, FormatOptionalMoney(line.UnitPriceHt * document.AmountSign),
                        500, y, 113, height, regular, XStringFormats.CenterRight, settings.FontFamily, settings, "table.value.3");
                    DrawText(graphics, FormatOptionalMoney(line.TotalHt * document.AmountSign),
                        620, y, 112, height, regular, XStringFormats.CenterRight, settings.FontFamily, settings, "table.value.4");
                }

            }
            else
            {
                DrawText(graphics, DocumentLayout.Style(settings, "fee.reference")?.Text ?? "FRAIS",
                    58, y, 94, height, regular,
                    XStringFormats.CenterLeft, settings.FontFamily, settings, "fee.reference");
                DrawWrappedText(graphics, DocumentLayout.Style(settings, "fee.label")?.Text ?? "Frais de facturation",
                    154, y, 274, rowHeight, regular,
                    lineHeight, settings, "fee.label");
                DrawText(graphics, "1", 432, y, 56, height, regular, XStringFormats.CenterRight, settings.FontFamily, settings, "table.value.2");
                if (showPrices)
                {
                    DrawText(graphics, FormatMoney(document.BillingFeeHt * document.AmountSign), 500, y, 113, height, regular, XStringFormats.CenterRight, settings.FontFamily, settings, "table.value.3");
                    DrawText(graphics, FormatMoney(document.BillingFeeHt * document.AmountSign), 620, y, 112, height, regular, XStringFormats.CenterRight, settings.FontFamily, settings, "table.value.4");
                }
            }
        }
    }

    internal static double GetRowHeight(DocumentOutputSettings settings)
    {
        var maxSize = Enumerable.Range(0, 5)
            .Select(index => DocumentLayout.Style(settings, $"table.value.{index}")?.FontSize ?? (double)settings.FontSize)
            .Concat(new[] { DocumentLayout.Style(settings, "fee.reference")?.FontSize ?? (double)settings.FontSize,
                DocumentLayout.Style(settings, "fee.label")?.FontSize ?? (double)settings.FontSize })
            .Max();
        return Math.Max(18, Math.Ceiling(maxSize * 1.5));
    }

    private static void DrawTotals(XGraphics graphics, CommercialDocument document, DocumentOutputSettings settings, double offsetY = 0)
    {
        var regular = new XFont(settings.FontFamily, Math.Max(7, (double)settings.FontSize - 2), XFontStyleEx.Regular);
        var total = new XFont(settings.FontFamily, Math.Max(9, (double)settings.FontSize), XFontStyleEx.Bold);
        var showPrices = document.Type != CommercialDocumentType.DeliveryNote || document.Client.ShowPrices;
        var hasAmounts = document.BillingFeeHt != 0 || document.Lines.Any(line => line.TotalHt.HasValue);

        if (showPrices && hasAmounts)
        {
            var amounts = document.Lines.Where(line => line.TotalHt.HasValue).ToList();
            foreach (var (rate, index) in new[] { (10m, 0), (20m, 1) })
            {
                var lines = amounts.Where(line => line.VatRate == rate);
                var fee = document.FeeVatRate == rate ? document.BillingFeeHt : 0;
                var baseHt = document.AmountSign * (lines.Sum(line => line.TotalHt ?? 0) + fee);
                var vat = document.AmountSign * (lines.Sum(line => line.TotalVat ?? 0)
                    + decimal.Round(fee * rate / 100, 2, MidpointRounding.AwayFromZero));
                var y = 1038 + offsetY + index * 16.5;
                DrawText(graphics, FormatMoney(baseHt), 58, y, 99, 16.5, regular, XStringFormats.CenterRight, settings.FontFamily, settings, "total.value.0");
                DrawText(graphics, $"{rate:0.##} %", 161, y, 78, 16.5, regular, XStringFormats.Center, settings.FontFamily, settings, "total.value.1");
                DrawText(graphics, FormatMoney(vat), 243, y, 97, 16.5, regular, XStringFormats.CenterRight, settings.FontFamily, settings, "total.value.2");
            }

            var otherLines = amounts.Where(line => line.VatRate is not (10m or 20m)).ToList();
            var otherFee = document.FeeVatRate is not (10m or 20m) ? document.BillingFeeHt : 0;
            if (otherLines.Count > 0 || otherFee != 0)
            {
                var baseHt = document.AmountSign * (otherLines.Sum(line => line.TotalHt ?? 0) + otherFee);
                var vat = document.AmountSign * (otherLines.Sum(line => line.TotalVat ?? 0)
                    + decimal.Round(otherFee * document.FeeVatRate / 100, 2, MidpointRounding.AwayFromZero));
                var y = 1072 + offsetY;
                graphics.DrawRectangle(XPens.Black, 57 * TemplateScale, y * TemplateScale,
                    286 * TemplateScale, 16.5 * TemplateScale);
                foreach (var x in new[] { 159d, 240d })
                    graphics.DrawLine(XPens.Black, x * TemplateScale, y * TemplateScale,
                        x * TemplateScale, (y + 16.5) * TemplateScale);
                DrawText(graphics, FormatMoney(baseHt), 58, y, 99, 16.5, regular, XStringFormats.CenterRight, settings.FontFamily, settings, "total.value.0");
                DrawText(graphics, "Autres", 161, y, 78, 16.5, regular, XStringFormats.Center, settings.FontFamily, settings, "total.value.1");
                DrawText(graphics, FormatMoney(vat), 243, y, 97, 16.5, regular, XStringFormats.CenterRight, settings.FontFamily, settings, "total.value.2");
            }
            DrawText(graphics, document.PaymentTerms, 344, 1038 + offsetY, 289, 33, regular, XStringFormats.Center, settings.FontFamily, settings, "total.value.3");
            DrawText(graphics, FormatMoney(document.TotalTtc), 638, 1038 + offsetY, 94, 33, total, XStringFormats.CenterRight, settings.FontFamily, settings, "total.value.4");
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
        string fontFamily,
        DocumentOutputSettings settings,
        string id)
    {
        var style = DocumentLayout.Style(settings, id);
        font = DocumentLayout.Font(settings, id, font);
        var rect = new XRect((x + (style?.OffsetX ?? 0)) * TemplateScale,
            (y + (style?.OffsetY ?? 0)) * TemplateScale, width * TemplateScale, height * TemplateScale);
        DrawFittedText(graphics, text, rect, font, format, style?.FontSize is not null);
    }

    private static double DrawClientName(
        XGraphics graphics,
        string text,
        double x,
        double y,
        double width,
        double defaultHeight,
        double availableHeight,
        int followingLineCount,
        XFont font,
        DocumentOutputSettings settings)
    {
        var style = DocumentLayout.Style(settings, "client.name");
        font = DocumentLayout.Font(settings, "client.name", font);
        var availableWidth = width * TemplateScale - 4;
        if (graphics.MeasureString(text, font).Width <= availableWidth)
        {
            DrawText(graphics, text, x, y, width, defaultHeight, font,
                XStringFormats.CenterLeft, settings.FontFamily, settings, "client.name");
            return defaultHeight;
        }

        var lineHeight = font.Size * 1.3;
        var followingHeight = Math.Max(15, (double)settings.FontSize * 1.35);
        var maximumNameHeight = Math.Max(lineHeight, availableHeight - (followingLineCount * followingHeight));
        var maximumLines = Math.Max(1, (int)(maximumNameHeight / lineHeight));
        var lines = WrapText(graphics, text, font, availableWidth, maximumLines, out var truncated);
        if (truncated && lines.Count > 0)
        {
            const string ellipsis = "...";
            var lastLine = lines[^1];
            while (lastLine.Length > 0
                   && graphics.MeasureString(lastLine + ellipsis, font).Width > availableWidth)
            {
                lastLine = lastLine[..^1];
            }
            lines[^1] = lastLine.Length == 0 ? string.Empty : lastLine + ellipsis;
        }

        var nameHeight = Math.Max(defaultHeight, lines.Count * lineHeight);
        var rect = new XRect(
            (x + (style?.OffsetX ?? 0)) * TemplateScale,
            (y + (style?.OffsetY ?? 0)) * TemplateScale,
            width * TemplateScale,
            nameHeight * TemplateScale);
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
        return nameHeight;
    }

    internal static void DrawFittedText(XGraphics graphics, string text, XRect rect, XFont font, XStringFormat format,
        bool preserveSize = false)
    {
        if (preserveSize)
        {
            graphics.DrawString(text, font, XBrushes.Black, rect, format);
            return;
        }
        var fittedFont = font;
        while (fittedFont.Size > 5
               && (graphics.MeasureString(text, fittedFont).Width > rect.Width
                   || graphics.MeasureString(text, fittedFont).Height > rect.Height))
        {
            fittedFont = new XFont(font.FontFamily.Name, fittedFont.Size - 0.5, font.Style);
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
        double lineHeight,
        DocumentOutputSettings settings,
        string id)
    {
        var style = DocumentLayout.Style(settings, id);
        font = DocumentLayout.Font(settings, id, font);
        lineHeight = font.Size * 1.3;
        var rect = new XRect(
            (x + (style?.OffsetX ?? 0)) * TemplateScale,
            (y + (style?.OffsetY ?? 0)) * TemplateScale,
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

    private static string FormatOptionalMoney(decimal? amount)
    {
        return amount is decimal value ? FormatMoney(value) : string.Empty;
    }
}
