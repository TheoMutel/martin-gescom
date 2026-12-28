using System.Drawing.Printing;
using System.Globalization;
using GestionMsDos.Domain;

namespace GestionMsDos.Services;

public static class ArticleCatalogPrintService
{
    private static readonly CultureInfo FrenchCulture = CultureInfo.GetCultureInfo("fr-FR");

    public static void Print(IReadOnlyList<Article> articles, string? familyCode, IWin32Window owner)
    {
        var filteredArticles = articles
            .Where(article => familyCode is null
                || string.Equals(article.FamilyCode, familyCode, StringComparison.OrdinalIgnoreCase))
            .ToList();
        if (filteredArticles.Count == 0)
        {
            throw new InvalidOperationException("Aucun article ne correspond à la famille choisie.");
        }

        using var printDocument = new PrintDocument();
        printDocument.DocumentName = familyCode is null
            ? "Catalogue des articles"
            : $"Catalogue articles {familyCode}";
        printDocument.DefaultPageSettings.Landscape = true;
        printDocument.DefaultPageSettings.Margins = new Margins(35, 35, 35, 35);
        var rowIndex = 0;
        using var titleFont = new Font("Arial", 12, FontStyle.Bold);
        using var headerFont = new Font("Arial", 8, FontStyle.Bold);
        using var regularFont = new Font("Arial", 8);

        printDocument.PrintPage += (_, e) =>
        {
            var graphics = e.Graphics
                ?? throw new InvalidOperationException("Le contexte d'impression n'est pas disponible.");
            var bounds = e.MarginBounds;
            var columns = GetColumns(bounds.Width);
            var x = (float)bounds.Left;
            var y = (float)bounds.Top;
            graphics.DrawString(
                familyCode is null ? "Catalogue des articles" : $"Catalogue des articles - Famille {familyCode}",
                titleFont,
                Brushes.Black,
                x,
                y);
            y += titleFont.GetHeight(graphics) + 10;

            var headerHeight = Math.Max(headerFont.GetHeight(graphics) + 8, 24);
            var headerX = x;
            foreach (var column in columns)
            {
                var rect = new RectangleF(headerX, y, column.Width, headerHeight);
                graphics.DrawRectangle(Pens.Black, rect.X, rect.Y, rect.Width, rect.Height);
                graphics.DrawString(column.Title, headerFont, Brushes.Black, rect);
                headerX += column.Width;
            }
            y += headerHeight;

            var rowHeight = Math.Max(regularFont.GetHeight(graphics) + 6, 22);
            while (rowIndex < filteredArticles.Count && y + rowHeight <= bounds.Bottom)
            {
                var article = filteredArticles[rowIndex++];
                var values = GetValues(article);
                var cellX = x;
                for (var index = 0; index < columns.Length; index++)
                {
                    var rect = new RectangleF(cellX, y, columns[index].Width, rowHeight);
                    graphics.DrawRectangle(Pens.LightGray, rect.X, rect.Y, rect.Width, rect.Height);
                    graphics.DrawString(values[index], regularFont, Brushes.Black, rect);
                    cellX += columns[index].Width;
                }
                y += rowHeight;
            }

            e.HasMorePages = rowIndex < filteredArticles.Count;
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

    private static Column[] GetColumns(float width)
    {
        var widths = new[] { 0.11f, 0.07f, 0.33f, 0.0817f, 0.0817f, 0.0817f, 0.0817f, 0.0817f, 0.0818f };
        var titles = new[]
        {
            "Code", "Famille", "Désignation",
            "Tarif 1", "Tarif 2", "Tarif 3", "Tarif 4", "Tarif 5", "Tarif 6"
        };
        return titles.Select((title, index) => new Column(title, width * widths[index])).ToArray();
    }

    private static string[] GetValues(Article article)
    {
        return
        [
            article.Code,
            article.FamilyCode,
            article.Designation,
            FormatPrice(article.Price0),
            FormatPrice(article.Price1),
            FormatPrice(article.Price2),
            FormatPrice(article.Price3),
            FormatPrice(article.Price4),
            FormatPrice(article.Price5)
        ];
    }

    private static string FormatPrice(decimal price) =>
        price.ToString("N2", FrenchCulture);

    private sealed record Column(string Title, float Width);
}
