using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using GestionMsDos.Domain;
using GestionMsDos.Services;
using PDFtoImage;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        var document = new CommercialDocument
        {
            Type = CommercialDocumentType.DeliveryNote,
            Number = "BL-TEST",
            Client = new Client { Code = "TEST", Name = "Client test", Address = "1 rue du test" },
            Lines = Enumerable.Range(1, 65).Select(index => new CommercialDocumentLine
            {
                ArticleCode = $"ART{index}",
                Designation = $"Article de test {index}",
                Quantity = 1,
                UnitPriceHt = 3.88m
            }).ToList()
        };
        var path = Path.Combine(Path.GetTempPath(), $"gescom-print-test-{Guid.NewGuid():N}.pdf");
        try
        {
            var save = typeof(CommercialDocumentPdfGenerator).GetMethod(
                "SaveSingle", BindingFlags.Static | BindingFlags.NonPublic)
                ?? throw new Exception("Génération PDF introuvable.");
            save.Invoke(null, [document, path, new DocumentOutputSettings()]);
            using (var stream = File.OpenRead(path))
            {
                var pages = Conversion.GetPageSizes(stream);
                Check(pages.Count > 1, "Le document de test doit avoir plusieurs pages.");
                Check(pages.All(page => page.Width > 0 && page.Height > page.Width), "Pages PDF incorrectes.");
            }

            var previewType = typeof(CommercialDocumentPrintService).Assembly.GetType(
                "GestionMsDos.Services.CommercialDocumentPreviewForm")
                ?? throw new Exception("Aperçu introuvable.");
            using var preview = (Form)(Activator.CreateInstance(previewType, path, document)
                ?? throw new Exception("Aperçu non créé."));
            var picture = preview.Controls.OfType<PictureBox>().Single();
            var toolbar = preview.Controls.OfType<FlowLayoutPanel>().Single();
            var label = toolbar.Controls.OfType<Label>().Single();
            Check(picture.Image is not null && label.Text.StartsWith("Page 1 / "), "Première page non affichée.");
            var showPage = previewType.GetMethod("ShowPage", BindingFlags.Instance | BindingFlags.NonPublic)
                ?? throw new Exception("Navigation introuvable.");
            showPage.Invoke(preview, [1]);
            Check(picture.Image is not null && label.Text.StartsWith("Page 2 / "), "Deuxième page non affichée.");
            Check(toolbar.Controls.OfType<Button>().Any(button => button.Text == "Enregistrer en PDF"),
                "Action PDF absente.");
            Check(toolbar.Controls.OfType<Button>().Any(button => button.Text == "Imprimer"),
                "Action d'impression absente.");

            var fit = typeof(CommercialDocumentPrintService).GetMethod(
                "FitPage", BindingFlags.Static | BindingFlags.NonPublic)
                ?? throw new Exception("Calcul de placement introuvable.");
            var bounds = new RectangleF(35, 50, 760, 1040);
            var result = (RectangleF)(fit.Invoke(null, [bounds, 595f, 843f])
                ?? throw new Exception("Placement non calculé."));
            Check(result.Left >= bounds.Left && result.Top >= bounds.Top
                && result.Right <= bounds.Right + 0.01f && result.Bottom <= bounds.Bottom + 0.01f,
                "La page dépasse la zone imprimable.");
            Check(Math.Abs(result.Width / result.Height - 595f / 843f) < 0.001f,
                "Les proportions de la page ne sont pas conservées.");
            VerifyDocuments(save, path);
            VerifyQuantities(save, path);
            VerifyDeliveryCopies(path);
            ClientVatRegression.Run();
            WorkflowRegression.Run();
            Console.WriteLine("OK : clients, TVA, documents, pagination, aperçu et placement.");
        }
        finally
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
    }

    private static void VerifyDeliveryCopies(string path)
    {
        var save = typeof(CommercialDocumentPdfGenerator).GetMethod("SaveDeliveryCopies",
            BindingFlags.Static | BindingFlags.NonPublic)!;
        var document = new CommercialDocument
        {
            Type = CommercialDocumentType.DeliveryNote, Number = "BL-2026-00123",
            Client = new Client { Code = "CLIENT99", Name = "Client Exemple", ShowPrices = true },
            Lines = Enumerable.Range(1, 23).Select(i => new CommercialDocumentLine
            {
                ArticleCode = $"ITEM{i:00}", Designation = $"Article {i:00}",
                Quantity = 1, UnitPriceHt = 2, VatRate = 20
            }).ToList(),
            BillingFeeHt = 3
        };
        var settings = new DocumentOutputSettings();
        settings.Elements["title.delivery"] = new DocumentTextStyle { Text = "LIVRAISON PERSONNALISEE" };
        save.Invoke(null, [document, path, settings]);
        var pages = PdfText.Read(path);
        Check(pages.Count == 3, "Le BL compact doit paginer selon le tableau raccourci.");
        using (var stream = File.OpenRead(path))
            Check(Conversion.GetPageSizes(stream).All(page => Math.Abs(page.Width - 595.92) < 1
                && Math.Abs(page.Height - 842.88) < 1), "Les feuilles doivent être au format A4.");
        foreach (var (text, index) in pages.Select((text, index) => (text, index)))
        {
            Check(text.Split("LIVRAISON PERSONNALISEE").Length - 1 == 2
                && text.Split("BL-2026-00123").Length - 1 == 2
                && text.Split("CLIENT99").Length - 1 == 2,
                "Chaque feuille doit contenir deux en-têtes et références complets.");
            for (var i = 1; i <= 23; i++)
            {
                var expected = (i - 1) / 9 == index ? 2 : 0;
                Check(text.Split($"ITEM{i:00}").Length - 1 == expected,
                    $"La ligne ITEM{i:00} doit apparaître dans les deux copies de la bonne page.");
                if (expected == 2)
                {
                    var positions = PdfText.TextPositions(path, index, $"ITEM{i:00}");
                    Check(positions.Count == 2 && positions[0] > 421.44 && positions[1] < 421.44
                        && Math.Abs(positions[0] - positions[1] - 421.44) < 0.1,
                        $"La ligne ITEM{i:00} doit être placée dans chaque moitié.");
                }
            }
            var boxes = PdfText.TextPositions(path, index, "LIVRAISON PERSONNALISEE");
            Check(boxes.Count == 2 && boxes[0] > 421.44 && boxes[1] < 421.44
                && Math.Abs(boxes[0] - boxes[1] - 421.44) < 0.1,
                "Les deux copies doivent être placées dans les moitiés distinctes de la feuille.");
        }
        Check(pages[2].Split("FRAIS").Length - 1 == 2 && pages[2].Split("49,00").Length - 1 == 2,
            "Les frais et totaux doivent apparaître dans les deux copies de la dernière page.");
        document.Client.ShowPrices = false;
        save.Invoke(null, [document, path, settings]);
        Check(PdfText.Read(path).All(text => !text.Contains("49,00") && !text.Contains("2,00")),
            "Les prix masqués doivent rester masqués en format compact.");
        settings.Elements["table.value.1"] = new DocumentTextStyle { FontSize = 24 };
        save.Invoke(null, [document, path, settings]);
        var largerPages = PdfText.Read(path);
        Check(largerPages.Count > pages.Count && Enumerable.Range(1, 23).All(i =>
            largerPages.Sum(text => text.Split($"ITEM{i:00}").Length - 1) == 2),
            "La pagination compacte doit respecter la taille personnalisée sans perdre de lignes.");
        document.Lines.Clear();
        document.BillingFeeHt = 0;
        save.Invoke(null, [document, path, settings]);
        Check(PdfText.Read(path).Count == 1, "Un BL vide doit produire une feuille.");
        document.Type = CommercialDocumentType.Invoice;
        try
        {
            save.Invoke(null, [document, path, settings]);
            throw new InvalidOperationException("Le format double ne doit pas accepter une facture.");
        }
        catch (TargetInvocationException exception) when (exception.InnerException is ArgumentException) { }
    }

    private static void VerifyQuantities(MethodInfo save, string path)
    {
        var format = typeof(CommercialDocumentPdfGenerator).Assembly
            .GetType("GestionMsDos.Services.DocumentQuantityFormat")!
            .GetMethod("Format", BindingFlags.Public | BindingFlags.Static)!;
        foreach (var (quantity, expected) in new (decimal?, string)[]
        {
            (1m, "1.00"), (1.5m, "1.50"), (1.235m, "1.235"),
            (1.230m, "1.23"), (null, "")
        })
        {
            Check((string)format.Invoke(null, [quantity])! == expected,
                $"Format de quantité incorrect pour {quantity}.");
        }

        var document = new CommercialDocument
        {
            Client = new Client { Code = "TEST", Name = "Client test", ShowPrices = false },
            Lines =
            [
                new CommercialDocumentLine { Designation = "Entier", Quantity = 21m, UnitPriceHt = 1m },
                new CommercialDocumentLine { Designation = "Une décimale", Quantity = 32.5m, UnitPriceHt = 1m },
                new CommercialDocumentLine { Designation = "Trois décimales", Quantity = 43.125m, UnitPriceHt = 1m },
                new CommercialDocumentLine { Designation = "Sans quantité", Quantity = null, UnitPriceHt = null }
            ]
        };
        var total = document.Lines.Sum(line => line.TotalHt ?? 0);
        foreach (var type in Enum.GetValues<CommercialDocumentType>())
        {
            document.Type = type;
            save.Invoke(null, [document, path, new DocumentOutputSettings()]);
            var text = PdfText.Read(path).Single();
            foreach (var value in new[] { "21.00", "32.50", "43.125", "Sans quantité" })
            {
                Check(text.Contains(value), $"Quantité ou ligne absente pour {type} : {value}.");
            }
            Check(document.Lines[2].Quantity == 43.125m
                && document.Lines.Sum(line => line.TotalHt ?? 0) == total,
                $"Le formatage a modifié les valeurs ou les calculs pour {type}.");
        }
    }

    private static void VerifyDocuments(MethodInfo save, string path)
    {
        var client = new Client
        {
            Code = "CLIENT99",
            Name = "Client Exemple",
            Address = "17 rue du Test",
            PostalCode = "31000",
            City = "TOULOUSE",
            Siret = "12345678901234",
            VatNumber = "FR12345678901",
            MobilePhone = "0611223344",
            Phone = "0555667788",
            Email = "client@example.test",
            Contact = "ContactSecret",
            Iban = "IBANSECRET",
            ShowPrices = true
        };
        var lines = new List<CommercialDocumentLine>
        {
            new() { ArticleCode = "ARTICLE20", Designation = "Matériaux", Quantity = 1, UnitPriceHt = 100, VatRate = 20 },
            new() { ArticleCode = "ARTICLE10", Designation = "Travaux", Quantity = 1, UnitPriceHt = 50, VatRate = 10 }
        };
        foreach (var type in Enum.GetValues<CommercialDocumentType>())
        {
            var document = new CommercialDocument
            {
                Type = type,
                Number = "TEST-123",
                Client = client,
                Lines = lines,
                BillingFeeHt = 10,
                FeeVatRate = 20,
                PaymentTerms = "Paiement test"
            };
            save.Invoke(null, [document, path, new DocumentOutputSettings()]);
            var text = PdfText.Read(path).Single();
            var title = type switch
            {
                CommercialDocumentType.DeliveryNote => "BON DE LIVRAISON",
                CommercialDocumentType.Invoice => "FACTURE N° 123",
                CommercialDocumentType.CreditNote => "AVOIR",
                CommercialDocumentType.Quote => "DEVIS",
                _ => throw new InvalidOperationException()
            };
            Check(text.Contains(title), $"Titre absent : {type}.");
            foreach (var value in new[] { "15 300 euros", "APE 43.91Z", "Client Exemple", "17 rue du Test",
                "31000 TOULOUSE", "Code clt", "N° TVA", "SIRET", "CLIENT99", "12345678901234", "FR12345678901",
                "ARTICLE20", "ARTICLE10", "Frais de facturation", "10 %", "20 %", "Paiement test" })
            {
                Check(text.Contains(value), $"Texte absent pour {type} : {value}.");
            }
            foreach (var value in new[] { "0611223344", "0555667788", "client@example.test", "ContactSecret", "IBANSECRET", "Tél. portable" })
            {
                Check(!text.Contains(value), $"Information client non souhaitée pour {type} : {value}.");
            }
            var sign = type == CommercialDocumentType.CreditNote ? "-" : "";
            foreach (var value in new[] { $"{sign}50,00", $"{sign}110,00", $"{sign}5,00", $"{sign}22,00", $"{sign}187,00" })
            {
                Check(text.Contains(value), $"Montant absent pour {type} : {value}.");
            }
            var rate10Y = PdfText.TextPositions(path, 0, "10 %").Single();
            var rate20Y = PdfText.TextPositions(path, 0, "20 %").Single();
            Check(rate10Y > rate20Y,
                $"Les totaux à 10 % doivent être placés au-dessus des totaux à 20 % pour {type}.");
            foreach (var (value, expectedY) in new[]
            {
                ($"{sign}50,00", rate10Y), ($"{sign}5,00", rate10Y),
                ($"{sign}110,00", rate20Y), ($"{sign}22,00", rate20Y)
            })
                Check(PdfText.TextPositions(path, 0, value).Any(position => Math.Abs(position - expectedY) < 2),
                    $"Le montant {value} doit être aligné sur le bon taux pour {type}.");
            using var stream = File.OpenRead(path);
            using var image = Conversion.ToImages(stream, [0], options: new RenderOptions(Dpi: 144)).Single();
            foreach (var x in new[] { 100, 200, 300 })
            {
                var pixelX = (int)Math.Round(x * 1.5);
                var pixelY = (int)Math.Round(1054.5 * 1.5);
                Check(Enumerable.Range(-2, 5).Any(offset =>
                {
                    var pixel = image.GetPixel(pixelX, pixelY + offset);
                    return pixel.Red < 100 && pixel.Green < 100 && pixel.Blue < 100;
                }), $"La séparation horizontale doit traverser les trois cases de totaux pour {type}.");
            }
        }

        var otherRate = new CommercialDocument
        {
            Type = CommercialDocumentType.Invoice,
            Client = client,
            Lines = [.. lines,
                new CommercialDocumentLine { Designation = "Exonéré", Quantity = 1, UnitPriceHt = 12, VatRate = 0 },
                new CommercialDocumentLine { Designation = "Autre TVA", Quantity = 1, UnitPriceHt = 40, VatRate = 5.5m },
                new CommercialDocumentLine { Designation = "Sans taux", Quantity = 1, UnitPriceHt = 7, VatRate = null }]
        };
        save.Invoke(null, [otherRate, path, new DocumentOutputSettings()]);
        var otherRateText = PdfText.Read(path).Single();
        Check(otherRateText.Contains("10 %") && otherRateText.Contains("20 %")
            && otherRateText.Contains("Autres") && otherRateText.Contains("59,00")
            && otherRateText.Contains("2,20") && otherRateText.Contains("236,20")
            && !otherRateText.Contains("Plusieurs taux"),
            "Les taux supplémentaires et montants sans taux doivent être conservés séparément.");

        client.ShowPrices = false;
        var hidden = new CommercialDocument
        {
            Type = CommercialDocumentType.DeliveryNote,
            Client = client,
            Lines = lines,
            BillingFeeHt = 10
        };
        save.Invoke(null, [hidden, path, new DocumentOutputSettings()]);
        var hiddenText = PdfText.Read(path).Single();
        Check(hiddenText.Contains("ARTICLE20") && !hiddenText.Contains("100,00")
            && !hiddenText.Contains("160,00"), "Les prix du BL ne sont pas masqués.");

        client.ShowPrices = true;
        var paginated = new CommercialDocument
        {
            Type = CommercialDocumentType.Invoice,
            Number = "TEST-456",
            Client = client,
            Lines = Enumerable.Range(1, 23).Select(index => new CommercialDocumentLine
            {
                ArticleCode = $"ITEM{index:00}",
                Quantity = 1,
                UnitPriceHt = 1,
                VatRate = 20
            }).ToList(),
            BillingFeeHt = 10
        };
        paginated.BillingFeeHt = 0;
        save.Invoke(null, [paginated, path, new DocumentOutputSettings { FontSize = 16 }]);
        var singlePage = PdfText.Read(path);
        Check(singlePage.Count == 1 && singlePage[0].Contains("ITEM23") && singlePage[0].Contains("27,60"),
            "La 23e ligne et les totaux doivent tenir sur une page à la taille maximale.");
        paginated.BillingFeeHt = 10;
        save.Invoke(null, [paginated, path, new DocumentOutputSettings { FontSize = 16 }]);
        var pages = PdfText.Read(path);
        Check(pages.Count == 2, "Les frais doivent passer à la deuxième page après 23 lignes.");
        Check(pages[0].Contains("ITEM23") && !pages[0].Contains("Frais de facturation")
            && !pages[0].Contains("39,60"), "Contenu incorrect sur la première page.");
        Check(pages[1].Contains("Frais de facturation") && pages[1].Contains("39,60")
            && pages[1].Contains("FACTURE N° 456") && pages[1].Contains("CLIENT99"),
            "Contenu ou en-tête incorrect sur la dernière page.");

        paginated.Lines.Clear();
        paginated.BillingFeeHt = 0;
        save.Invoke(null, [paginated, path, new DocumentOutputSettings { FontSize = 7 }]);
        var empty = PdfText.Read(path);
        Check(empty.Count == 1 && empty[0].Contains("FACTURE N° 456") && empty[0].Contains("CLIENT99"),
            "Un document vide doit conserver son modèle et ses informations.");
    }

    private static void Check(bool condition, string message)
    {
        if (!condition)
        {
            throw new InvalidOperationException(message);
        }
    }
}

internal static class PdfText
{
    [DllImport("pdfium", CallingConvention = CallingConvention.Cdecl)]
    private static extern void FPDF_InitLibrary();
    [DllImport("pdfium", CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr FPDF_LoadMemDocument64(IntPtr data, nuint size, IntPtr password);
    [DllImport("pdfium", CallingConvention = CallingConvention.Cdecl)]
    private static extern int FPDF_GetPageCount(IntPtr document);
    [DllImport("pdfium", CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr FPDF_LoadPage(IntPtr document, int pageIndex);
    [DllImport("pdfium", CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr FPDFText_LoadPage(IntPtr page);
    [DllImport("pdfium", CallingConvention = CallingConvention.Cdecl)]
    private static extern int FPDFText_CountChars(IntPtr textPage);
    [DllImport("pdfium", CallingConvention = CallingConvention.Cdecl)]
    private static extern int FPDFText_GetText(IntPtr textPage, int start, int count, [Out] byte[] buffer);
    [DllImport("pdfium", CallingConvention = CallingConvention.Cdecl)]
    private static extern double FPDFText_GetFontSize(IntPtr textPage, int index);
    [DllImport("pdfium", CallingConvention = CallingConvention.Cdecl)]
    private static extern int FPDFText_GetCharBox(IntPtr textPage, int index, out double left, out double right, out double bottom, out double top);
    [DllImport("pdfium", CallingConvention = CallingConvention.Cdecl)]
    private static extern void FPDFText_ClosePage(IntPtr textPage);
    [DllImport("pdfium", CallingConvention = CallingConvention.Cdecl)]
    private static extern void FPDF_ClosePage(IntPtr page);
    [DllImport("pdfium", CallingConvention = CallingConvention.Cdecl)]
    private static extern void FPDF_CloseDocument(IntPtr document);

    public static List<double> TextPositions(string path, int pageIndex, string value)
    {
        FPDF_InitLibrary();
        var bytes = File.ReadAllBytes(path);
        var handle = GCHandle.Alloc(bytes, GCHandleType.Pinned);
        try
        {
            var document = FPDF_LoadMemDocument64(handle.AddrOfPinnedObject(), (nuint)bytes.Length, IntPtr.Zero);
            if (document == IntPtr.Zero) throw new InvalidOperationException("PDF illisible.");
            try
            {
                var page = FPDF_LoadPage(document, pageIndex);
                if (page == IntPtr.Zero) throw new InvalidOperationException("Page PDF illisible.");
                try
                {
                    var textPage = FPDFText_LoadPage(page);
                    if (textPage == IntPtr.Zero) throw new InvalidOperationException("Texte PDF illisible.");
                    try
                    {
                        var count = FPDFText_CountChars(textPage);
                        var buffer = new byte[(count + 1) * 2];
                        var written = FPDFText_GetText(textPage, 0, count, buffer);
                        var text = Encoding.Unicode.GetString(buffer, 0, Math.Max(0, written - 1) * 2);
                        var positions = new List<double>();
                        for (var index = text.IndexOf(value, StringComparison.Ordinal); index >= 0;
                            index = text.IndexOf(value, index + value.Length, StringComparison.Ordinal))
                        {
                            if (FPDFText_GetCharBox(textPage, index, out _, out _, out var bottom, out _) == 0)
                                throw new InvalidOperationException("Position PDF illisible.");
                            positions.Add(bottom);
                        }
                        return positions;
                    }
                    finally { FPDFText_ClosePage(textPage); }
                }
                finally { FPDF_ClosePage(page); }
            }
            finally { FPDF_CloseDocument(document); }
        }
        finally { handle.Free(); }
    }

    public static double FontSize(string path, string value)
    {
        FPDF_InitLibrary();
        var bytes = File.ReadAllBytes(path);
        var handle = GCHandle.Alloc(bytes, GCHandleType.Pinned);
        try
        {
            var document = FPDF_LoadMemDocument64(handle.AddrOfPinnedObject(), (nuint)bytes.Length, IntPtr.Zero);
            if (document == IntPtr.Zero) throw new InvalidOperationException("PDF illisible.");
            try
            {
                var page = FPDF_LoadPage(document, 0);
                if (page == IntPtr.Zero) throw new InvalidOperationException("Page PDF illisible.");
                try
                {
                    var textPage = FPDFText_LoadPage(page);
                    if (textPage == IntPtr.Zero) throw new InvalidOperationException("Texte PDF illisible.");
                    try
                    {
                        var count = FPDFText_CountChars(textPage);
                        var buffer = new byte[(count + 1) * 2];
                        var written = FPDFText_GetText(textPage, 0, count, buffer);
                        var text = Encoding.Unicode.GetString(buffer, 0, Math.Max(0, written - 1) * 2);
                        var index = text.IndexOf(value, StringComparison.Ordinal);
                        if (index < 0) throw new InvalidOperationException($"Texte PDF introuvable : {value}");
                        return FPDFText_GetFontSize(textPage, index);
                    }
                    finally { FPDFText_ClosePage(textPage); }
                }
                finally { FPDF_ClosePage(page); }
            }
            finally { FPDF_CloseDocument(document); }
        }
        finally { handle.Free(); }
    }

    public static List<string> Read(string path)
    {
        FPDF_InitLibrary();
        var bytes = File.ReadAllBytes(path);
        var handle = GCHandle.Alloc(bytes, GCHandleType.Pinned);
        try
        {
            var document = FPDF_LoadMemDocument64(handle.AddrOfPinnedObject(), (nuint)bytes.Length, IntPtr.Zero);
            if (document == IntPtr.Zero) throw new InvalidOperationException("PDF illisible.");
            try
            {
                var result = new List<string>();
                for (var index = 0; index < FPDF_GetPageCount(document); index++)
                {
                    var page = FPDF_LoadPage(document, index);
                    if (page == IntPtr.Zero) throw new InvalidOperationException("Page PDF illisible.");
                    try
                    {
                        var textPage = FPDFText_LoadPage(page);
                        if (textPage == IntPtr.Zero) throw new InvalidOperationException("Texte PDF illisible.");
                        try
                        {
                            var count = FPDFText_CountChars(textPage);
                            var buffer = new byte[(count + 1) * 2];
                            var written = FPDFText_GetText(textPage, 0, count, buffer);
                            result.Add(Encoding.Unicode.GetString(buffer, 0, Math.Max(0, written - 1) * 2));
                        }
                        finally { FPDFText_ClosePage(textPage); }
                    }
                    finally { FPDF_ClosePage(page); }
                }
                return result;
            }
            finally { FPDF_CloseDocument(document); }
        }
        finally { handle.Free(); }
    }
}
