using GestionMsDos.Domain;
using PdfSharp.Drawing;

namespace GestionMsDos.Services;

internal static class CommercialDocumentTemplate
{
    private const double Scale = 0.75;

    public static void Draw(XGraphics graphics, DocumentOutputSettings settings, bool compactDelivery = false)
    {
        var tableBottom = compactDelivery ? 590 : 977;
        var footerOffset = compactDelivery ? -393 : 0;
        Rectangle(graphics, 397, 196, 340, 115);
        Rectangle(graphics, 57, 326, 238, 57);
        Line(graphics, 152, 326, 152, 383);
        Line(graphics, 57, 345, 295, 345);
        Line(graphics, 57, 364, 295, 364);
        double[] columns = [57, 152, 431, 492, 615, 737];
        Rectangle(graphics, 57, 392, 680, tableBottom - 392);
        Line(graphics, 57, 417, 737, 417);
        foreach (var x in columns.Skip(1).SkipLast(1))
            Line(graphics, x, 392, x, tableBottom);
        double[] totals = [57, 159, 240, 343, 635, 737];
        Rectangle(graphics, 57, 1013 + footerOffset, 680, 59);
        Line(graphics, 57, 1037 + footerOffset, 737, 1037 + footerOffset);
        Line(graphics, 57, 1054.5 + footerOffset, 343, 1054.5 + footerOffset);
        foreach (var x in totals.Skip(1).SkipLast(1))
            Line(graphics, x, 1013 + footerOffset, x, 1072 + footerOffset);

        foreach (var item in DocumentLayout.Items.Where(item => item.Id.StartsWith("company.")
                     || item.Id.StartsWith("info.label.") || item.Id.StartsWith("table.heading.")
                     || item.Id.StartsWith("total.label.")))
        {
            var fallback = new XFont(item.Font, item.Size, item.Bold ? XFontStyleEx.Bold : XFontStyleEx.Regular);
            var font = DocumentLayout.Font(settings, item.Id, fallback);
            var style = DocumentLayout.Style(settings, item.Id);
            var text = style?.Text ?? item.Text ?? string.Empty;
            var yOffset = item.Id == "company.rib" || item.Id.StartsWith("total.label.") ? footerOffset : 0;
            var rect = new XRect((item.X + (style?.OffsetX ?? 0)) * Scale,
                (item.Y + yOffset + (style?.OffsetY ?? 0)) * Scale, item.Width * Scale, item.Height * Scale);
            var format = item.Alignment switch
            {
                "right" => XStringFormats.CenterRight,
                "center" => XStringFormats.Center,
                _ => XStringFormats.CenterLeft
            };
            CommercialDocumentPdfGenerator.DrawFittedText(graphics, text, rect, font, format, style?.FontSize is not null);
            if (item.Id is "company.name" or "company.email")
            {
                var width = Math.Min(rect.Width, graphics.MeasureString(text, font).Width);
                graphics.DrawLine(XPens.Black, rect.X + (rect.Width - width) / 2, rect.Bottom - 1,
                    rect.X + (rect.Width + width) / 2, rect.Bottom - 1);
            }
        }
    }

    private static void Rectangle(XGraphics graphics, double x, double y, double width, double height) =>
        graphics.DrawRectangle(XPens.Black, x * Scale, y * Scale, width * Scale, height * Scale);
    private static void Line(XGraphics graphics, double x1, double y1, double x2, double y2) =>
        graphics.DrawLine(XPens.Black, x1 * Scale, y1 * Scale, x2 * Scale, y2 * Scale);
}
