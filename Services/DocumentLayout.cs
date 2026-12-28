using GestionMsDos.Domain;
using PdfSharp.Drawing;

namespace GestionMsDos.Services;

internal sealed record LayoutItem(string Id, string Label, string? Text, double X, double Y,
    double Width, double Height, string Font, double Size, bool Bold = false,
    string Alignment = "left", bool EditableText = true);

internal static class DocumentLayout
{
    public const double PageWidth = 794.56;
    public const double PageHeight = 1123.84;
    public static readonly IReadOnlyList<LayoutItem> Items = CreateItems();

    private static IReadOnlyList<LayoutItem> CreateItems()
    {
        var items = new List<LayoutItem>();
        void Add(string id, string label, string? text, double x, double y, double w, double h,
            string font = "Times New Roman", double size = 8, bool bold = false, string align = "left", bool editable = true)
            => items.Add(new LayoutItem(id, label, text, x, y, w, h, font, size, bold, align, editable));
        string[] left = ["TRAVAUX PUBLICS ET", "PARTICULIERS", "TERRASSEMENTS", "RC Saint-Gaudens 77B29", "SIRET 31028871700013", "APE 43.91Z", "TVA INTRACOM.", "FR 37310288717"];
        for (var i = 0; i < left.Length; i++)
            Add($"company.left.{i}", $"En-tête gauche {i + 1}", left[i], 57, i < 3 ? 46 + i * 15 : 90 + (i - 3) * 14, 190, i < 3 ? 15 : 14, bold: i < 3);
        string[] right = ["BRICOLAGE", "MATERIAUX", "BOIS ET DERIVES", "PEINTURE", "PAPIERS PEINTS", "CARRELAGE SANITAIRE", "QUINCAILLERIE", "ARTICLES FUNERAIRES"];
        for (var i = 0; i < right.Length; i++)
            Add($"company.right.{i}", $"En-tête droit {i + 1}", right[i], 548, 46 + i * 14, 189, 14, bold: true, align: "right");
        Add("company.name", "Nom de l'entreprise", "SAS MARTIN & Fils", 230, 44, 335, 30, size: 20, bold: true, align: "center");
        Add("company.capital", "Capital", "Sas au capital social 15 300 euros", 230, 79, 335, 15, align: "center");
        Add("company.address", "Adresse entreprise", "Rue du Barry d'En Haut", 230, 94, 335, 16, size: 11, bold: true, align: "center");
        Add("company.city", "Ville entreprise", "31350 BOULOGNE SUR GESSE", 230, 110, 335, 16, size: 11, bold: true, align: "center");
        Add("company.phone", "Téléphone entreprise", "TEL 05 61 88 20 70", 230, 140, 335, 16, size: 10.5, bold: true, align: "center");
        Add("company.email", "E-mail entreprise", "Email : martinmateriaux@orange.fr", 230, 156, 335, 16, size: 10.5, bold: true, align: "center");
        Add("title.invoice", "Titre facture", "FACTURE N°", 57, 204, 330, 22, "Arial", 12, true);
        Add("title.delivery", "Titre bon de livraison", "BON DE LIVRAISON", 57, 204, 330, 22, "Arial", 12, true);
        Add("title.quote", "Titre devis", "DEVIS", 57, 204, 330, 22, "Arial", 12, true);
        Add("title.credit", "Titre avoir", "AVOIR", 57, 204, 330, 22, "Arial", 12, true);
        Add("number", "Libellé et numéro document", "N°", 57, 225, 330, 18, "Arial", 10);
        Add("date", "Libellé et date document", "Date :", 57, 226, 330, 20, "Arial", 10);
        Add("client.name", "Raison sociale", null, 405, 204, 322, 18, "Arial", 10, editable: false);
        Add("client.address", "Adresse client", null, 405, 219, 322, 18, "Arial", 10, editable: false);
        Add("client.city", "Code postal et ville", null, 405, 234, 322, 18, "Arial", 10, editable: false);
        string[] info = ["Code clt", "N° TVA", "SIRET"];
        for (var i = 0; i < info.Length; i++)
        {
            Add($"info.label.{i}", $"Libellé {info[i]}", info[i], 62, 326 + i * 19, 85, 19);
            Add($"info.value.{i}", $"Valeur {info[i]}", null, 155, 327 + i * 19, 137, 18, "Arial", 10, editable: false);
        }
        double[] cols = [57, 152, 431, 492, 615, 737];
        string[] headings = ["Référence", "libellé", "Qté/temps", "Prix unitaire HT", "Montant HT"];
        for (var i = 0; i < headings.Length; i++)
        {
            Add($"table.heading.{i}", $"En-tête colonne {headings[i]}", headings[i], cols[i], 392, cols[i + 1] - cols[i], 25, size: 9, align: "center");
            Add($"table.value.{i}", $"Valeurs colonne {headings[i]}", null, cols[i] + 1, 418, cols[i + 1] - cols[i] - 4, 18, "Arial", 10, editable: false);
        }
        Add("fee.reference", "Libellé référence des frais", "FRAIS", 58, 436, 94, 18, "Arial", 10);
        Add("fee.label", "Libellé des frais de facturation", "Frais de facturation", 154, 436, 274, 18, "Arial", 10);
        Add("company.rib", "RIB", "RIB SAS MARTIN : C. AGRICOLE BOULOGNE : FR76 1310 6005 0030 0027 1944 063 AGRIFRPP831", 57, 989, 680, 18, bold: true, align: "center");
        double[] totals = [57, 159, 240, 343, 635, 737];
        string[] labels = ["Hors taxes", "Taux TVA", "Montant TVA", "Conditions de paiement", "Montant TTC"];
        for (var i = 0; i < labels.Length; i++)
        {
            Add($"total.label.{i}", $"Libellé {labels[i]}", labels[i], totals[i], 1013, totals[i + 1] - totals[i], 24, align: "center");
            Add($"total.value.{i}", $"Valeur {labels[i]}", null, totals[i] + 1, 1038, totals[i + 1] - totals[i] - 4, 33, "Arial", 8, i == 4, editable: false);
        }
        return items;
    }

    public static LayoutItem Get(string id) => Items.First(item => item.Id == id);
    public static DocumentTextStyle? Style(DocumentOutputSettings settings, string id) =>
        settings.Elements.TryGetValue(id, out var value) ? value : null;
    public static XFont Font(DocumentOutputSettings settings, string id, XFont fallback)
    {
        var style = Style(settings, id);
        if (style is null || (style.FontFamily is null && style.FontSize is null && style.Bold is null)) return fallback;
        return new XFont(style.FontFamily ?? fallback.FontFamily.Name, style.FontSize ?? fallback.Size,
            (style.Bold ?? fallback.Bold) ? XFontStyleEx.Bold : XFontStyleEx.Regular);
    }
}
