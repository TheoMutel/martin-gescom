using System.Reflection;
using GestionMsDos.Data;
using GestionMsDos.Domain;
using GestionMsDos.Forms;
using GestionMsDos.Services;
using Microsoft.Data.Sqlite;

internal static class LayoutRegression
{
    public static void Run(Func<SqliteConnection> open, CommercialDocumentRepository documents, int existingId)
    {
        var repository = (DocumentOutputSettingsRepository)Activator.CreateInstance(
            typeof(DocumentOutputSettingsRepository), BindingFlags.Instance | BindingFlags.NonPublic,
            null, [open], null)!;
        var defaults = repository.Get();
        Check(defaults.Elements.Count == 0, "Les anciens réglages doivent garder le modèle par défaut.");
        var layout = typeof(CommercialDocumentPdfGenerator).Assembly.GetType("GestionMsDos.Services.DocumentLayout")!;
        var items = (System.Collections.IEnumerable)layout.GetField("Items")!.GetValue(null)!;
        var list = items.Cast<object>().ToList();
        var company = list.Single(item => (string)item.GetType().GetProperty("Id")!.GetValue(item)! == "company.name");
        var companyText = (string)company.GetType().GetProperty("Text")!.GetValue(company)!;

        using (var form = new DocumentOutputSettingsForm(repository))
        {
            form.Show();
            Application.DoEvents();
            var preview = GetField<PictureBox>(form, "_preview");
            Check(preview.Image is not null, "Le véritable aperçu PDF doit s'afficher.");
            var combo = GetField<ComboBox>(form, "_elements");
            combo.SelectedItem = company;
            var text = GetField<TextBox>(form, "_text");
            text.Text = "ENTREPRISE TEST";
            var settings = GetField<DocumentOutputSettings>(form, "_settings");
            Check(settings.Elements["company.name"].FontSize is null
                && settings.Elements["company.name"].FontFamily is null
                && settings.Elements["company.name"].Bold is null,
                "Modifier le texte ne doit pas figer sa police ou sa taille.");
            var size = GetField<NumericUpDown>(form, "_size");
            size.Value = 18;
            Check(settings.Elements["company.name"].FontSize == 18
                && settings.Elements["company.name"].FontFamily is null
                && settings.Elements["company.name"].Bold is null,
                "Modifier la taille ne doit pas figer la police ou le gras.");
            var bold = GetField<CheckBox>(form, "_bold");
            bold.Checked = true;
            var boundsMethod = form.GetType().GetMethod("ItemBounds", BindingFlags.Instance | BindingFlags.NonPublic)!;
            var bounds = (RectangleF)boundsMethod.Invoke(form, [company])!;
            var point = new Point((int)(bounds.Left + bounds.Width / 2), (int)(bounds.Top + bounds.Height / 2));
            InvokeMouse(form, "PreviewMouseDown", point);
            InvokeMouse(form, "PreviewMouseMove", new Point(point.X + 12, point.Y + 8));
            InvokeMouse(form, "PreviewMouseUp", new Point(point.X + 12, point.Y + 8));
            Check(settings.Elements["company.name"].Text == "ENTREPRISE TEST"
                && settings.Elements["company.name"].FontSize == 18
                && settings.Elements["company.name"].OffsetX > 0,
                "Les modifications et le déplacement doivent être appliqués.");
            Check(!settings.Elements.ContainsKey("company.capital"),
                "La modification d'un élément ne doit pas créer de style pour les autres.");
            var dynamic = list.Single(item => (string)item.GetType().GetProperty("Id")!.GetValue(item)! == "info.value.0");
            combo.SelectedItem = dynamic;
            Check(!text.Enabled, "Une valeur automatique ne doit pas être éditable.");
            form.GetType().GetMethod("Save", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(form, null);
            Check(form.DialogResult == DialogResult.OK, "Les réglages doivent être enregistrés.");
        }

        var saved = repository.Get();
        Check(saved.Elements["company.name"].Text == "ENTREPRISE TEST"
            && saved.Elements["company.name"].OffsetX > 0, "Réglages non conservés en base.");
        var old = documents.GetById(existingId);
        var newDocument = new CommercialDocument
        {
            Type = CommercialDocumentType.Invoice, Number = "FA-NEW",
            Client = new Client { Code = "TEST", Name = "Client récent" },
            Lines = [new CommercialDocumentLine { Designation = "Exemple", Quantity = 1, UnitPriceHt = 10 }]
        };
        saved.Elements["title.invoice"] = new DocumentTextStyle { Text = "FACTURE PERSONNALISÉE N°" };
        saved.Elements["table.heading.1"] = new DocumentTextStyle { Text = "Désignation personnalisée" };
        saved.Elements["table.value.1"] = new DocumentTextStyle { FontSize = 24, OffsetX = 2 };
        saved.Elements["fee.label"] = new DocumentTextStyle { Text = "Frais personnalisés", FontSize = 10 };
        newDocument.BillingFeeHt = 2;
        repository.Save(saved);
        var path = Path.Combine(Path.GetTempPath(), $"gescom-layout-test-{Guid.NewGuid():N}.pdf");
        try
        {
            var save = typeof(CommercialDocumentPdfGenerator).GetMethod("SaveSingle", BindingFlags.Static | BindingFlags.NonPublic)!;
            VerifyIndependentSizes(save, path);
            foreach (var document in new[] { old, newDocument })
            {
                save.Invoke(null, [document, path, repository.Get()]);
                var output = PdfText.Read(path).Single();
                Check(output.Contains("ENTREPRISE TEST") && output.Contains("FACTURE PERSONNALISÉE N°")
                    && output.Contains("Désignation personnalisée"), "Le modèle personnalisé doit s'appliquer à tous les documents.");
                Check(!output.Contains(companyText), "L'ancien titre ne doit plus être affiché.");
            }
            Check(PdfText.Read(path).Single().Contains("Frais personnalisés"), "Le libellé des frais doit être modifiable.");
            foreach (var type in new[] { CommercialDocumentType.DeliveryNote, CommercialDocumentType.Quote, CommercialDocumentType.CreditNote })
            {
                newDocument.Type = type;
                save.Invoke(null, [newDocument, path, repository.Get()]);
                Check(PdfText.Read(path).Single().Contains("ENTREPRISE TEST"),
                    "Le modèle partagé doit s'appliquer aux BL, devis et avoirs.");
            }
            newDocument.Type = CommercialDocumentType.Invoice;
            newDocument.BillingFeeHt = 0;
            newDocument.Lines = Enumerable.Range(1, 25).Select(index => new CommercialDocumentLine
            {
                ArticleCode = $"PAG{index:00}", Designation = $"Article {index}", Quantity = 1, UnitPriceHt = 1
            }).ToList();
            save.Invoke(null, [newDocument, path, repository.Get()]);
            var pages = PdfText.Read(path);
            Check(pages.Count == 2 && pages[0].Contains("PAG15") && !pages[0].Contains("PAG16")
                && pages[1].Contains("PAG16") && pages[1].Contains("PAG25"),
                "La pagination doit tenir compte de la taille de police personnalisée.");
            VerifyLongClientNameWrap(save, path);
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }

    private static void VerifyLongClientNameWrap(MethodInfo save, string path)
    {
        const string longName = "ENTREPRISE DE DISTRIBUTION DE MATERIEL INDUSTRIEL ET AGRICOLE DES PYRENEES";
        var document = new CommercialDocument
        {
            Type = CommercialDocumentType.Invoice,
            Number = "FA-22975",
            Client = new Client
            {
                Name = longName,
                Address = "Adresse du client",
                PostalCode = "31210",
                City = "MONTREJEAU"
            },
            Lines = [new CommercialDocumentLine { Designation = "Article", Quantity = 1, UnitPriceHt = 1 }]
        };
        save.Invoke(null, [document, path, new DocumentOutputSettings()]);

        var page = PdfText.Read(path).Single();
        var normalizedPage = string.Concat(page.Where(character => !char.IsWhiteSpace(character)));
        var normalizedName = string.Concat(longName.Where(character => !char.IsWhiteSpace(character)));
        Check(normalizedPage.Contains(normalizedName, StringComparison.Ordinal),
            "La raison sociale longue ne doit pas être tronquée.");
        var firstLine = PdfText.TextPositions(path, 0, "ENTREPRISE").Single();
        var lastLine = PdfText.TextPositions(path, 0, "PYRENEES").Single();
        Check(Math.Abs(firstLine - lastLine) > 2,
            "La raison sociale longue doit revenir à la ligne dans son encadré.");
    }

    private static void VerifyIndependentSizes(MethodInfo save, string path)
    {
        var document = new CommercialDocument
        {
            Type = CommercialDocumentType.Invoice,
            Number = "FA-123",
            Client = new Client { Name = "CLIENT UNIQUE", Code = "ABC", ShowPrices = true },
            Lines = [new CommercialDocumentLine
                { ArticleCode = "ARTICLE", Designation = "LIGNE TEST", Quantity = 2, UnitPriceHt = 10, VatRate = 20 }],
            BillingFeeHt = 5,
            PaymentTerms = "PAIEMENT UNIQUE"
        };
        var baseline = new DocumentOutputSettings();
        save.Invoke(null, [document, path, baseline]);
        var defaultCapital = PdfText.FontSize(path, "Sas au capital");
        var defaultClient = PdfText.FontSize(path, "CLIENT UNIQUE");
        var defaultFee = PdfText.FontSize(path, "Frais de facturation");

        var custom = new DocumentOutputSettings();
        custom.Elements["company.name"] = new DocumentTextStyle { FontSize = 30 };
        custom.Elements["info.label.0"] = new DocumentTextStyle { FontSize = 24 };
        custom.Elements["client.name"] = new DocumentTextStyle { FontSize = 25 };
        custom.Elements["table.value.1"] = new DocumentTextStyle { FontSize = 22 };
        custom.Elements["table.heading.0"] = new DocumentTextStyle { FontSize = 19 };
        custom.Elements["total.value.3"] = new DocumentTextStyle { FontSize = 21 };
        custom.Elements["date"] = new DocumentTextStyle { FontSize = 20 };
        save.Invoke(null, [document, path, custom]);
        Check(Math.Abs(PdfText.FontSize(path, "SAS MARTIN") - 30) < 0.01,
            "La taille personnalisée du nom de l'entreprise doit être respectée.");
        Check(Math.Abs(PdfText.FontSize(path, "Code clt") - 24) < 0.01,
            "La taille personnalisée doit être respectée même dans une cellule étroite.");
        Check(Math.Abs(PdfText.FontSize(path, "CLIENT UNIQUE") - 25) < 0.01
            && Math.Abs(PdfText.FontSize(path, "LIGNE TEST") - 22) < 0.01,
            "Les tailles personnalisées du client et des lignes doivent être respectées.");
        Check(Math.Abs(PdfText.FontSize(path, "Référence") - 19) < 0.01
            && Math.Abs(PdfText.FontSize(path, "PAIEMENT UNIQUE") - 21) < 0.01
            && Math.Abs(PdfText.FontSize(path, "Date :") - 20) < 0.01,
            "Les tailles personnalisées des titres de tableau, totaux et dates doivent être respectées.");
        Check(Math.Abs(PdfText.FontSize(path, "Sas au capital") - defaultCapital) < 0.01
            && Math.Abs(PdfText.FontSize(path, "Frais de facturation") - defaultFee) < 0.01,
            "Les éléments non sélectionnés, y compris les frais, doivent garder leur taille.");

        custom.Elements.Remove("client.name");
        custom.Elements["fee.label"] = new DocumentTextStyle { FontSize = 18 };
        save.Invoke(null, [document, path, custom]);
        Check(Math.Abs(PdfText.FontSize(path, "CLIENT UNIQUE") - defaultClient) < 0.01
            && Math.Abs(PdfText.FontSize(path, "Frais de facturation") - 18) < 0.01
            && Math.Abs(PdfText.FontSize(path, "LIGNE TEST") - 22) < 0.01,
            "Modifier les frais ne doit pas changer la taille des lignes ou du client.");
        foreach (var (type, id, label) in new[]
        {
            (CommercialDocumentType.Invoice, "title.invoice", "FACTURE N°"),
            (CommercialDocumentType.DeliveryNote, "title.delivery", "BON DE LIVRAISON"),
            (CommercialDocumentType.Quote, "title.quote", "DEVIS"),
            (CommercialDocumentType.CreditNote, "title.credit", "AVOIR")
        })
        {
            document.Type = type;
            custom.Elements[id] = new DocumentTextStyle { FontSize = 26 };
            save.Invoke(null, [document, path, custom]);
            Check(Math.Abs(PdfText.FontSize(path, label) - 26) < 0.01,
                $"La taille du titre doit être respectée pour {type}.");
        }
    }

    private static T GetField<T>(object instance, string name) =>
        (T)instance.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(instance)!;

    private static void InvokeMouse(Form form, string name, Point point)
    {
        var method = form.GetType().GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic);
        if (method is not null)
            method.Invoke(form, [form, new MouseEventArgs(MouseButtons.Left, 1, point.X, point.Y, 0)]);
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
