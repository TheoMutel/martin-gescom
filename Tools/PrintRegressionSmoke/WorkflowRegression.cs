using System.Reflection;
using System.Runtime.InteropServices;
using GestionMsDos.Data;
using GestionMsDos.Domain;
using GestionMsDos.Forms;
using GestionMsDos.Services;
using Microsoft.Data.Sqlite;

internal static class WorkflowRegression
{
    public static void Run()
    {
        var path = Path.Combine(Path.GetTempPath(), $"gescom-workflow-{Guid.NewGuid():N}.db");
        var connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = path, ForeignKeys = true, Pooling = false
        }.ToString();
        SqliteConnection Open()
        {
            var connection = new SqliteConnection(connectionString);
            connection.Open();
            return connection;
        }
        try
        {
            var initialize = typeof(Database).GetMethod("Initialize",
                BindingFlags.Static | BindingFlags.NonPublic, [typeof(SqliteConnection)])!;
            using (var connection = Open())
            {
                initialize.Invoke(null, [connection]);
                using var legacy = connection.CreateCommand();
                legacy.CommandText = """
                    DROP TABLE DocumentLines;
                    CREATE TABLE DocumentLines (
                        Id INTEGER PRIMARY KEY AUTOINCREMENT,
                        DocumentId INTEGER NOT NULL REFERENCES Documents(Id) ON DELETE CASCADE,
                        Position INTEGER NOT NULL,
                        ArticleCode TEXT NOT NULL DEFAULT '',
                        FamilyCode TEXT NOT NULL DEFAULT '',
                        Designation TEXT NOT NULL,
                        Quantity REAL CHECK (Quantity IS NULL OR Quantity > 0),
                        UnitPriceHt REAL CHECK (UnitPriceHt IS NULL OR UnitPriceHt >= 0),
                        VatRate REAL CHECK (VatRate IS NULL OR VatRate BETWEEN 0 AND 100)
                    );
                    INSERT INTO Documents (DocumentType, Number, DocumentDate, ClientCode, ClientName)
                    VALUES ('Invoice', 'FA-OLD-WORKFLOW', '2026-01-01', 'OLD', 'Ancien');
                    INSERT INTO DocumentLines (DocumentId, Position, Designation, Quantity, UnitPriceHt, VatRate)
                    VALUES (last_insert_rowid(), 0, 'Ligne ancienne', 1, 10, 20);
                    CREATE TRIGGER TR_DocumentLines_LockDelete
                    BEFORE DELETE ON DocumentLines
                    WHEN EXISTS (SELECT 1 FROM Documents WHERE Id = OLD.DocumentId AND IsValidated = 1)
                    BEGIN SELECT RAISE(ABORT, 'locked'); END;
                    """;
                legacy.ExecuteNonQuery();
                initialize.Invoke(null, [connection]);
                initialize.Invoke(null, [connection]);
            }

            void VerifyInvoiceNumberStart()
            {
                var path = Path.Combine(Path.GetTempPath(), $"gescom-invoice-sequence-{Guid.NewGuid():N}.db");
                var connectionString = new SqliteConnectionStringBuilder
                {
                    DataSource = path, ForeignKeys = true, Pooling = false
                }.ToString();
                SqliteConnection Open()
                {
                    var connection = new SqliteConnection(connectionString);
                    connection.Open();
                    return connection;
                }
                try
                {
                    using (var connection = Open())
                    {
                        using var legacy = connection.CreateCommand();
                        legacy.CommandText = """
                            CREATE TABLE Documents (
                                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                                DocumentType TEXT NOT NULL CHECK (DocumentType IN ('DeliveryNote', 'Invoice', 'CreditNote', 'Quote')),
                                Number TEXT NOT NULL UNIQUE,
                                DocumentDate TEXT NOT NULL,
                                ClientCode TEXT NOT NULL,
                                ClientName TEXT NOT NULL,
                                ClientAddress TEXT NOT NULL DEFAULT '',
                                ClientPostalCode TEXT NOT NULL DEFAULT '',
                                ClientCity TEXT NOT NULL DEFAULT '',
                                ClientSiret TEXT NOT NULL DEFAULT '',
                                ClientMobilePhone TEXT NOT NULL DEFAULT '',
                                ClientShowPrices INTEGER NOT NULL DEFAULT 1,
                                PaymentTerms TEXT NOT NULL DEFAULT '',
                                IsValidated INTEGER NOT NULL DEFAULT 1,
                                BillingFeeHt REAL NOT NULL DEFAULT 0,
                                FeeVatRate REAL NOT NULL DEFAULT 20,
                                IsAccepted INTEGER NOT NULL DEFAULT 0
                            );
                            CREATE TABLE DocumentSequences (
                                DocumentType TEXT NOT NULL, CalendarYear INTEGER NOT NULL, LastNumber INTEGER NOT NULL,
                                PRIMARY KEY (DocumentType, CalendarYear)
                            );
                            INSERT INTO DocumentSequences VALUES ('Invoice', 0, 99999);
                            INSERT INTO Documents (DocumentType, Number, DocumentDate, ClientCode, ClientName)
                            VALUES ('Invoice', 'FA-22975', '2024-01-01', 'OLD', 'Ancien'),
                                   ('Invoice', 'FA-2024-25000', '2024-01-01', 'OLD', 'Ancien'),
                                   ('DeliveryNote', 'BL-2024-00001', '2024-01-01', 'OLD', 'Ancien');
                            CREATE TABLE DocumentLines (
                                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                                DocumentId INTEGER NOT NULL REFERENCES Documents(Id) ON DELETE CASCADE,
                                Position INTEGER NOT NULL,
                                ArticleCode TEXT NOT NULL DEFAULT '',
                                FamilyCode TEXT NOT NULL DEFAULT '',
                                Designation TEXT NOT NULL,
                                DeliveryNoteNumber TEXT NOT NULL DEFAULT '',
                                Quantity REAL CHECK (Quantity IS NULL OR Quantity <> 0),
                                UnitPriceHt REAL CHECK (UnitPriceHt IS NULL OR UnitPriceHt >= 0),
                                VatRate REAL CHECK (VatRate IS NULL OR VatRate BETWEEN 0 AND 100)
                            );
                            INSERT INTO DocumentLines (DocumentId, Position, Designation, Quantity)
                            VALUES (1, 0, 'Ancienne ligne', 1);
                            CREATE TRIGGER TestDocumentLineMigration BEFORE DELETE ON DocumentLines
                            WHEN EXISTS (SELECT 1 FROM Documents WHERE Id = OLD.DocumentId AND IsValidated = 1)
                            BEGIN SELECT RAISE(ABORT, 'locked'); END;
                            CREATE TABLE InvoiceDeliveryLinks (
                                InvoiceDocumentId INTEGER NOT NULL REFERENCES Documents(Id) ON DELETE CASCADE,
                                DeliveryDocumentId INTEGER UNIQUE REFERENCES Documents(Id) ON DELETE SET NULL,
                                DeliveryNoteNumber TEXT NOT NULL DEFAULT '',
                                PRIMARY KEY (InvoiceDocumentId, DeliveryNoteNumber)
                            );
                            INSERT INTO InvoiceDeliveryLinks VALUES (1, 3, 'BL-2024-00001');
                            CREATE TABLE DocumentVatNumbers (
                                DocumentId INTEGER PRIMARY KEY REFERENCES Documents(Id) ON DELETE CASCADE,
                                VatNumber TEXT NOT NULL
                            );
                            INSERT INTO DocumentVatNumbers VALUES (1, 'FR123');
                            CREATE TRIGGER TestDocumentMigration AFTER INSERT ON Documents
                            BEGIN SELECT 1; END;
                            """;
                        legacy.ExecuteNonQuery();
                        typeof(Database).GetMethod("Initialize", BindingFlags.Static | BindingFlags.NonPublic,
                            [typeof(SqliteConnection)])!.Invoke(null, [connection]);
                        using var verify = connection.CreateCommand();
                        verify.CommandText = """
                            SELECT COUNT(*) FROM DocumentVatNumbers v JOIN Documents d ON d.Id = v.DocumentId
                            WHERE d.Number = 'FA-22975' AND v.VatNumber = 'FR123'
                              AND EXISTS (SELECT 1 FROM DocumentLines WHERE DocumentId = d.Id AND Designation = 'Ancienne ligne')
                              AND EXISTS (SELECT 1 FROM InvoiceDeliveryLinks WHERE InvoiceDocumentId = d.Id AND DeliveryDocumentId = 3)
                              AND EXISTS (SELECT 1 FROM sqlite_master WHERE type = 'trigger' AND name = 'TestDocumentMigration')
                              AND EXISTS (SELECT 1 FROM sqlite_master WHERE type = 'trigger' AND name = 'TestDocumentLineMigration');
                            """;
                        Check(Convert.ToInt32(verify.ExecuteScalar()) == 1,
                            "La migration doit conserver les factures, leurs relations et les déclencheurs.");
                        using var prepare = connection.CreateCommand();
                        prepare.CommandText = """
                            DROP TRIGGER TestDocumentLineMigration;
                            INSERT INTO AccountingExports (DocumentId, ExportedAt) VALUES (1, '2024-01-01');
                            INSERT INTO Documents (DocumentType, Number, DocumentDate, ClientCode, ClientName, IsValidated)
                            VALUES ('Invoice', 'FA-22975', '2025-01-01', 'OLD2', 'Deuxième ancien', 1);
                            CREATE TRIGGER TestRejectInvoiceReplacement BEFORE UPDATE OF Number ON Documents
                            WHEN NEW.DocumentType = 'Invoice' AND NEW.IsValidated = 1
                            BEGIN SELECT RAISE(ABORT, 'test replacement rejection'); END;
                            """;
                        prepare.ExecuteNonQuery();
                    }
                    var documents = Create<CommercialDocumentRepository>(Open);
                    CommercialDocument Invoice() => new()
                    {
                        Type = CommercialDocumentType.Invoice,
                        Client = new Client { Code = "TEST", Name = "Client" },
                        Lines = [new CommercialDocumentLine { Designation = "Article", Quantity = 1, UnitPriceHt = 1, VatRate = 20 }]
                    };
                    var first = Invoice();
                    first.Date = DateTime.Today.AddDays(-10);
                    documents.SaveDraftDocument(first);
                    try
                    {
                        documents.ValidateDocument(first.Id);
                        throw new InvalidOperationException("La validation devait échouer.");
                    }
                    catch (SqliteException exception) when (exception.Message.Contains("test replacement rejection")) { }
                    Check(documents.Search("FA-22975").Count == 2,
                        "Une validation échouée doit conserver les anciennes factures.");
                    using (var connection = Open())
                    using (var command = connection.CreateCommand())
                    {
                        command.CommandText = """
                            SELECT COUNT(*) FROM DocumentVatNumbers v JOIN AccountingExports e ON e.DocumentId = v.DocumentId
                            JOIN DocumentLines l ON l.DocumentId = v.DocumentId
                            JOIN InvoiceDeliveryLinks link ON link.InvoiceDocumentId = v.DocumentId
                            WHERE v.DocumentId = 1;
                            """;
                        Check(Convert.ToInt32(command.ExecuteScalar()) == 1,
                            "L'échec doit conserver les données liées aux anciennes factures.");
                        command.CommandText = "DROP TRIGGER TestRejectInvoiceReplacement;";
                        command.ExecuteNonQuery();
                    }
                    Check(documents.ValidateDocument(first.Id) == "FA-22975",
                        "La première facture doit porter FA-22975 même si ce numéro est déjà utilisé.");
                    Check(documents.GetById(first.Id).Date.Date == DateTime.Today,
                        "La facture validée doit porter la date du jour de validation, pas celle du brouillon.");
                    var matchingInvoices = documents.Search("FA-22975");
                    Check(matchingInvoices.Count == 1 && matchingInvoices[0].Id == first.Id,
                        "La nouvelle facture doit remplacer toutes les anciennes factures du même numéro.");
                    Check(documents.GetById(first.Id).Lines.Single().Designation == "Article"
                        && documents.Search("FA-2024-25000").Count == 1,
                        "La nouvelle facture et les factures d'un autre numéro doivent être conservées.");
                    using (var connection = Open())
                    using (var command = connection.CreateCommand())
                    {
                        command.CommandText = """
                            SELECT (SELECT COUNT(*) FROM DocumentLines WHERE DocumentId = 1)
                                 + (SELECT COUNT(*) FROM DocumentVatNumbers WHERE DocumentId = 1)
                                 + (SELECT COUNT(*) FROM AccountingExports WHERE DocumentId = 1)
                                 + (SELECT COUNT(*) FROM InvoiceDeliveryLinks WHERE InvoiceDocumentId = 1);
                            """;
                        Check(Convert.ToInt32(command.ExecuteScalar()) == 0,
                            "Les données liées à la facture remplacée doivent être supprimées.");
                        command.CommandText = "SELECT COUNT(*) FROM Documents WHERE Id = 3;";
                        Check(Convert.ToInt32(command.ExecuteScalar()) == 1,
                            "Le bon de livraison lié ne doit pas être supprimé.");
                    }
                    using (var connection = Open())
                        typeof(Database).GetMethod("Initialize", BindingFlags.Static | BindingFlags.NonPublic,
                            [typeof(SqliteConnection)])!.Invoke(null, [connection]);
                    var cash = Invoice();
                    documents.CompleteCashSale(cash);
                    Check(cash.IsValidated && cash.Number == "" && documents.Search("").All(item => item.Id != cash.Id),
                        "Une vente comptant doit être validée puis supprimée sans numéro de facture.");
                    var next = Invoice();
                    documents.SaveDraftDocument(next);
                    Check(documents.ValidateDocument(next.Id) == "FA-22976",
                        "La vente comptant ne doit pas consommer le numéro suivant.");
                    using (var connection = Open())
                    using (var command = connection.CreateCommand())
                    {
                        command.CommandText = """
                            CREATE TRIGGER TestRejectCashDelete BEFORE DELETE ON Documents
                            WHEN OLD.ClientCode = 'TEST'
                            BEGIN SELECT RAISE(ABORT, 'test cash rejection'); END;
                            """;
                        command.ExecuteNonQuery();
                    }
                    var failedCash = Invoice();
                    try
                    {
                        documents.CompleteCashSale(failedCash);
                        throw new InvalidOperationException("La vente comptant devait échouer.");
                    }
                    catch (SqliteException exception) when (exception.Message.Contains("test cash rejection")) { }
                    using (var connection = Open())
                    using (var command = connection.CreateCommand())
                    {
                        command.CommandText = "DROP TRIGGER TestRejectCashDelete;";
                        command.ExecuteNonQuery();
                    }
                    Check(!failedCash.IsValidated && documents.Search("").All(item => item.Id != failedCash.Id),
                        "Une vente comptant échouée ne doit laisser aucun document ni être marquée validée.");
                    var beforeCashSales = Invoice();
                    documents.SaveDraftDocument(beforeCashSales);
                    Check(documents.ValidateDocument(beforeCashSales.Id) == "FA-22977",
                        "La facture avant les six ventes comptant doit être 22977.");
                    for (var i = 0; i < 6; i++)
                    {
                        var sale = Invoice();
                        documents.CompleteCashSale(sale);
                        Check(sale.IsValidated && sale.Number == "" && documents.Search("").All(item => item.Id != sale.Id),
                            "Chaque vente comptant doit être supprimée sans numéro de facture.");
                    }
                    var afterCashSales = Invoice();
                    documents.SaveDraftDocument(afterCashSales);
                    Check(documents.ValidateDocument(afterCashSales.Id) == "FA-22978",
                        "Six ventes comptant entre deux factures ne doivent pas créer de saut.");
                    for (var i = 22979; i <= 22998; i++)
                    {
                        var normal = Invoice();
                        documents.SaveDraftDocument(normal);
                        Check(documents.ValidateDocument(normal.Id) == $"FA-{i}",
                            "Les factures validées sans opération intermédiaire doivent se suivre.");
                    }
                    var deleted = Invoice();
                    documents.SaveDraftDocument(deleted);
                    Check(documents.ValidateDocument(deleted.Id) == "FA-22999", "Numéro avant suppression incorrect.");
                    documents.DeleteDocument(deleted.Id);
                    var afterDelete = Invoice();
                    documents.SaveDraftDocument(afterDelete);
                    Check(documents.ValidateDocument(afterDelete.Id) == "FA-23000",
                        "La suppression d'une facture validée ne doit pas réutiliser son numéro.");
                    try
                    {
                        documents.ValidateDocument(afterDelete.Id);
                        throw new InvalidOperationException("Une facture validée ne doit pas être validée deux fois.");
                    }
                    catch (InvalidOperationException exception) when (exception.Message.Contains("déjà validé")) { }
                    var rejected = Invoice();
                    documents.SaveDraftDocument(rejected);
                    using (var connection = Open())
                    using (var command = connection.CreateCommand())
                    {
                        command.CommandText = """
                            CREATE TRIGGER TestRejectInvoice BEFORE UPDATE OF Number ON Documents
                            WHEN NEW.DocumentType = 'Invoice' AND NEW.IsValidated = 1
                            BEGIN SELECT RAISE(ABORT, 'test rejection'); END;
                            """;
                        command.ExecuteNonQuery();
                    }
                    try
                    {
                        documents.ValidateDocument(rejected.Id);
                        throw new InvalidOperationException("La validation devait échouer.");
                    }
                    catch (SqliteException exception) when (exception.Message.Contains("test rejection")) { }
                    using (var connection = Open())
                    using (var command = connection.CreateCommand())
                    {
                        command.CommandText = "DROP TRIGGER TestRejectInvoice;";
                        command.ExecuteNonQuery();
                    }
                    Check(documents.ValidateDocument(rejected.Id) == "FA-23001",
                        "Une validation refusée ou répétée ne doit pas consommer de numéro.");
                    for (var i = 0; i < 3; i++)
                        documents.SaveDraftDocument(Invoice());
                    var delivery = Invoice();
                    delivery.Type = CommercialDocumentType.DeliveryNote;
                    documents.SaveDraftDocument(delivery);
                    documents.ValidateDocument(delivery.Id);
                    var credit = Invoice();
                    credit.Type = CommercialDocumentType.CreditNote;
                    credit.Date = DateTime.Today.AddDays(-10);
                    documents.SaveDraftDocument(credit);
                    documents.ValidateDocument(credit.Id);
                    Check(documents.GetById(credit.Id).Date.Date == DateTime.Today,
                        "L'avoir validé doit porter la date du jour de validation.");
                    var quote = Invoice();
                    quote.Type = CommercialDocumentType.Quote;
                    documents.SaveDraftDocument(quote);
                    documents.AcceptQuote(quote.Id);
                    var afterOtherDocuments = Invoice();
                    documents.SaveDraftDocument(afterOtherDocuments);
                    var reopened = Create<CommercialDocumentRepository>(Open);
                    Check(reopened.ValidateDocument(afterOtherDocuments.Id) == "FA-23002",
                        "Les brouillons, BL, avoirs et devis ne doivent pas consommer de numéro de facture.");
                    using (var connection = Open())
                    using (var command = connection.CreateCommand())
                    {
                        command.CommandText = """
                            INSERT INTO Documents (DocumentType, Number, DocumentDate, ClientCode, ClientName, IsValidated)
                            VALUES ('Invoice', 'FA-30000', '2024-01-01', 'TEST', 'Client', 1);
                            """;
                        command.ExecuteNonQuery();
                    }
                    var afterExisting = Invoice();
                    documents.SaveDraftDocument(afterExisting);
                    Check(documents.ValidateDocument(afterExisting.Id) == "FA-23003",
                        "Un numéro supérieur existant ne doit pas modifier la nouvelle séquence.");
                    var groupedDelivery = Invoice();
                    groupedDelivery.Type = CommercialDocumentType.DeliveryNote;
                    documents.SaveDraftDocument(groupedDelivery);
                    var printedNumber = groupedDelivery.Number["BROUILLON-BL-".Length..];
                    var groupedInvoice = documents.GetById(documents.AddDeliveryNotesToDraftInvoice([groupedDelivery.Id]));
                    Check(groupedInvoice.DeliveryNoteNumbers.Contains(printedNumber)
                        && groupedInvoice.Lines.Any(line => line.DeliveryNoteNumber == printedNumber),
                        "Le regroupement direct doit conserver le numéro imprimé du BL.");
                }
                finally
                {
                    if (File.Exists(path)) File.Delete(path);
                }
            }

            VerifyInvoiceNumberStart();
            var clients = Create<ClientRepository>(Open);
            var articles = Create<ArticleRepository>(Open);
            var vats = Create<VatRateRepository>(Open);
            var documents = Create<CommercialDocumentRepository>(Open);
            clients.Save(new Client { Code = "CODESEUL" });
            clients.Save(new Client { Code = "CLIENT2", Name = "Dupont" });
            articles.Save(new Article
            {
                Code = "TUBE", FamilyCode = "TUBE", Designation = "Tuyau",
                Notes = "NOTE-PRIVEE", Price0 = 10, Price1 = 11, Price2 = 12,
                Price3 = 13, Price4 = 14, Price5 = 15
            });
            articles.Save(new Article { Code = "AUTRE", FamilyCode = "AUTRE", Designation = "Raccord" });
            var article = articles.Search("TUBE").Single();
            Check(article.Notes == "NOTE-PRIVEE", "Note article non conservée.");
            Check(articles.SearchByCodeAndDesignation("TUB", "").Single().Code == "TUBE"
                && articles.SearchByCodeAndDesignation("", "tuy").Single().Code == "TUBE"
                && articles.SearchByCodeAndDesignation("TUB", "raccord").Count == 0,
                "La recherche article par champs séparés ou combinés est incorrecte.");
            Check(clients.SearchByCodeAndName("CODESEUL", "").Single().Code == "CODESEUL"
                && clients.SearchByCodeAndName("", "dup").Single().Code == "CLIENT2"
                && clients.SearchByCodeAndName("CODESEUL", "dup").Count == 0,
                "La recherche client par champs séparés ou combinés est incorrecte.");
            article.Designation = "Tuyau modifié";
            articles.Save(article);
            Check(articles.Search("TUBE").Single().Notes == "NOTE-PRIVEE", "Note perdue à la modification.");
            Check(articles.SearchByCodeAndDesignation("", "modifié").Single().Code == "TUBE",
                "La recherche article par libellé ne trouve pas la désignation modifiée.");

            var old = documents.GetById(documents.Search("FA-OLD-WORKFLOW").Single().Id);
            Check(old.Lines.Single().Designation == "Ligne ancienne"
                && old.Lines.Single().DeliveryNoteNumber == "", "Migration des anciennes lignes incorrecte.");
            using (var connection = Open())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = "UPDATE DocumentLines SET Quantity = 2 WHERE DocumentId = $id;";
                command.Parameters.AddWithValue("$id", old.Id);
                var locked = false;
                try { command.ExecuteNonQuery(); } catch (SqliteException) { locked = true; }
                Check(locked, "Le verrouillage des anciennes lignes doit survivre à la migration.");
            }

            var client = clients.Search("CODESEUL").Single();
            var first = Delivery(client, "Tuyau livré", 35);
            var second = Delivery(client, "Tuyau retourné", -10);
            documents.SaveDraftDocument(first);
            var displayedFirstNumber = first.Number["BROUILLON-BL-".Length..];
            var pdfPath = Path.Combine(Path.GetTempPath(), $"gescom-delivery-number-{Guid.NewGuid():N}.pdf");
            try
            {
                var savePdf = typeof(CommercialDocumentPdfGenerator).GetMethod("SaveSingle",
                    BindingFlags.Static | BindingFlags.NonPublic)!;
                savePdf.Invoke(null, [first, pdfPath, new DocumentOutputSettings()]);
                Check(PdfText.Read(pdfPath).Single().Contains($"N° {displayedFirstNumber}"),
                    "Le numéro du BL à transférer doit être celui affiché sur son PDF.");
            }
            finally { if (File.Exists(pdfPath)) File.Delete(pdfPath); }
            var firstNumber = documents.ValidateDocument(first.Id);
            documents.SaveDraftDocument(second);
            var displayedSecondNumber = second.Number["BROUILLON-BL-".Length..];
            var secondNumber = documents.ValidateDocument(second.Id);
            Check(firstNumber == displayedFirstNumber && secondNumber == displayedSecondNumber,
                "La facture doit conserver le numéro imprimé sur chaque BL brouillon.");
            var invoiceId = documents.Search("").Single(d => d.Type == CommercialDocumentType.Invoice && !d.IsValidated).Id;
            var invoice = documents.GetById(invoiceId);
            Check(invoice.Lines.Count == 2 && invoice.Lines[0].DeliveryNoteNumber == firstNumber
                && invoice.Lines[1].DeliveryNoteNumber == secondNumber
                && invoice.Lines[1].Quantity == -10 && invoice.TotalHt == 250 && invoice.TotalTtc == 300,
                "Regroupement BL ou calcul des quantités négatives incorrect.");
            documents.UpdateDraftDocument(invoice);
            invoice = documents.GetById(invoiceId);
            Check(invoice.Lines[0].DeliveryNoteNumber == firstNumber
                && invoice.Lines[1].DeliveryNoteNumber == secondNumber,
                "Les groupes BL doivent survivre à la modification.");

            VerifyEditor(clients, articles, vats, invoice, firstNumber, secondNumber);
            using (var edit = new DeliveryNoteEditForm(clients, articles, CommercialDocumentType.Invoice,
                invoice, vatRateRepository: vats))
            {
                edit.Show();
                Application.DoEvents();
                using var timer = new System.Windows.Forms.Timer { Interval = 100 };
                timer.Tick += (_, _) =>
                {
                    var dialog = Application.OpenForms.Cast<Form>()
                        .FirstOrDefault(candidate => candidate.Text == "Modifier le numéro du BL");
                    if (dialog is null) return;
                    timer.Stop();
                    Descendants(dialog).OfType<TextBox>().Single().Text = "000250";
                    Descendants(dialog).OfType<Button>().Single(button => button.Text == "Enregistrer").PerformClick();
                };
                timer.Start();
                Method(edit, "EditDeliveryNumber").Invoke(edit, [secondNumber]);
                timer.Stop();
                Check(edit.DeliveryNumberChanges.TryGetValue(secondNumber, out var updated) && updated == "000250"
                    && invoice.Lines[1].DeliveryNoteNumber == "000250"
                    && documents.GetById(invoiceId).DeliveryNoteNumbers.Contains(secondNumber),
                    "La correction du groupe BL doit rester en attente jusqu'à l'enregistrement.");
                documents.UpdateDraftDocument(invoice, edit.DeliveryNumberChanges);
                edit.GetType().GetField("_closingAfterSave", BindingFlags.Instance | BindingFlags.NonPublic)!
                    .SetValue(edit, true);
                edit.Close();
            }
            invoice = documents.GetById(invoiceId);
            Check(invoice.Lines[1].DeliveryNoteNumber == "000250"
                && invoice.DeliveryNoteNumbers.Contains("000250")
                && !invoice.DeliveryNoteNumbers.Contains(secondNumber),
                "La correction du numéro doit conserver les lignes et la référence du BL.");
            try
            {
                documents.UpdateDraftDocument(invoice, new Dictionary<string, string> { ["000250"] = firstNumber });
                throw new InvalidOperationException("Un numéro de BL déjà présent doit être refusé.");
            }
            catch (SqliteException) { }
            Check(documents.GetById(invoiceId).DeliveryNoteNumbers.Contains("000250"),
                "Une correction en doublon ne doit pas modifier la facture.");
            VerifyInvoiceCategory(documents, clients, articles, vats);
            VerifyArticleFields(clients, articles, vats);
            VerifyRequiredQuantity(clients, articles, vats);
            VerifySearchForms(clients, articles);
            VerifyClosePrompt(clients, articles, vats, save: true);
            VerifyClosePrompt(clients, articles, vats, save: false);
            VerifyAccounting(invoice, vats.GetAll());
            VerifyPdf(invoice);
            VerifyCashSale(documents, client);
            VerifyCashEditor(clients, articles, vats, documents);
            VerifyFilter(documents, clients, articles, invoiceId);
            VerifyQuoteDeletion(Open, documents, clients, articles);
            VerifyPreviewDraftNumbers(clients, articles, vats, documents);
            VerifyDisplaySettings(Open, clients, articles, vats, documents);
            VerifyDeliveryFormatChoice();
            using (var connection = Open())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = "DELETE FROM Clients;";
                command.ExecuteNonQuery();
            }
            VerifyCashEditor(clients, articles, vats, documents);
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }

    private static CommercialDocument Delivery(Client client, string label, decimal quantity) => new()
    {
        Type = CommercialDocumentType.DeliveryNote,
        Client = client,
        Lines = [new CommercialDocumentLine
        {
            ArticleCode = "TUBE", FamilyCode = "TUBE", Designation = label,
            Quantity = quantity, UnitPriceHt = 10, VatRate = 20
        }]
    };

    private static void VerifyEditor(ClientRepository clients, ArticleRepository articles, VatRateRepository vats,
        CommercialDocument invoice, string firstNumber, string secondNumber)
    {
        using var form = new DeliveryNoteEditForm(clients, articles, CommercialDocumentType.Invoice,
            invoice, vatRateRepository: vats);
        form.Show();
        Application.DoEvents();
        var grid = Field<DataGridView>(form, "_linesGrid");
        Check(grid.Rows.Count == 4 && grid.Rows[0].Cells[1].Value?.ToString() == $"BL : {firstNumber}"
            && grid.Rows[2].Cells[1].Value?.ToString() == $"BL : {secondNumber}",
            "Les lignes BL doivent précéder leurs articles dans l'éditeur.");
        var client = Field<ComboBox>(form, "_client");
        Check(client.SelectedItem is Client { Code: "CODESEUL" }, "Client sans nom non sélectionné.");
        var resolve = Method(form, "ResolveClient");
        Check(resolve.Invoke(form, null) is Client { Code: "CODESEUL" },
            "Client avec code seul non reconnu.");

        grid.CurrentCell = grid.Rows[1].Cells[0];
        using var timer = new System.Windows.Forms.Timer { Interval = 100 };
        timer.Tick += (_, _) =>
        {
            var editor = Application.OpenForms.Cast<Form>().FirstOrDefault(f => f.Text == "Modifier la ligne");
            if (editor is null) return;
            timer.Stop();
            var tariff = Descendants(editor).OfType<Button>().Single(button => button.Text == "Prix actuel / saisie libre");
            SelectTariff(tariff, 6);
            Check(tariff.Text == "6 - 15,00 €", "Le tarif choisi doit être numéroté dans la modification.");
            SelectTariff(tariff, -1, 6);
            Check(tariff.Text == "6 - 15,00 €", "Annuler doit conserver le tarif sélectionné.");
            var price = editor.Controls.OfType<TableLayoutPanel>().Single().Controls.OfType<TextBox>()
                .Single(input => input.Text == "15");
            price.Text = "16";
            Check(tariff.Text == "Prix actuel / saisie libre",
                "La modification manuelle du prix doit désélectionner le tarif catalogue.");
            SelectTariff(tariff, 6);
            editor.Controls.OfType<TableLayoutPanel>().Single().Controls.OfType<FlowLayoutPanel>()
                .Single().Controls.OfType<Button>().First(button => button.Text.Contains("Enregistrer")).PerformClick();
        };
        timer.Start();
        Method(form, "EditSelectedLine").Invoke(form, null);
        Check(invoice.Lines[0].UnitPriceHt == 15, "Le tarif sélectionné n'est pas appliqué.");
        form.GetType().GetField("_closingAfterSave", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(form, true);
        form.Close();

        using var create = new DeliveryNoteEditForm(clients, articles, CommercialDocumentType.Invoice,
            vatRateRepository: vats);
        create.Show();
        Application.DoEvents();
        var clientBox = Field<ComboBox>(create, "_client");
        clientBox.SelectedItem = clientBox.Items.Cast<Client>().Single(c => c.Code == "CODESEUL");
        Check(Method(create, "ResolveClient").Invoke(create, null) is Client { Code: "CODESEUL" },
            "La sélection d'un client sans nom doit fonctionner en création.");
        Check(Field<ComboBox>(create, "_articleDescription") != null, "Recherche par libellé absente.");
        var articleBox = Field<ComboBox>(create, "_article");
        var descriptionBox = Field<ComboBox>(create, "_articleDescription");
        descriptionBox.Text = "Tuyau modifié";
        typeof(ComboBox).GetMethod("OnTextUpdate", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(descriptionBox, [EventArgs.Empty]);
        Application.DoEvents();
        Check(Method(create, "ResolveArticle").Invoke(create, [false]) is Article { Code: "TUBE" },
            "La recherche par libellé doit retrouver l'article.");
        articleBox.DataSource = new List<Article>();
        descriptionBox.SelectedItem = descriptionBox.Items.Cast<Article>().Single(item => item.Code == "TUBE");
        typeof(ComboBox).GetMethod("OnSelectionChangeCommitted", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(descriptionBox, [EventArgs.Empty]);
        Check(Field<System.Collections.IList>(create, "_tariffs").Count == 7,
            "La sélection par libellé doit charger les six tarifs.");
        var tariffSelection = Field<Button>(create, "_priceSelection");
        using (var graphics = tariffSelection.CreateGraphics())
        {
            var textWidth = graphics.MeasureString("0 - Saisie libre", tariffSelection.Font).Width;
            Check(tariffSelection.Width >= textWidth + 8,
                "Le champ tarif doit afficher « Saisie libre » en entier.");
        }
        SelectTariff(tariffSelection, 6);
        Check(Field<TextBox>(create, "_unitPrice").Text == "15",
            "La sélection du tarif doit continuer à appliquer son prix.");
        articleBox.Text = "TUBE";
        Field<TextBox>(create, "_quantity").Text = "-10";
        Field<TextBox>(create, "_unitPrice").Text = "10";
        Check((bool)Method(create, "AddLine", [typeof(bool)]).Invoke(create, [false])!,
            "La saisie doit accepter une quantité négative.");
        Check(Field<DataGridView>(create, "_linesGrid").Rows[0].Cells[2].FormattedValue?.ToString() == "-10.00",
            "La quantité négative doit être affichée correctement.");
        create.GetType().GetField("_closingAfterSave", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(create, true);
        create.Close();
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr FindWindow(string className, string windowName);
    [DllImport("user32.dll")]
    private static extern bool PostMessage(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr window, int message, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr window, int message, IntPtr wParam, ref NativeRect rect);
    [DllImport("user32.dll")]
    private static extern bool GetComboBoxInfo(IntPtr combo, ref NativeComboBoxInfo info);

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect
    {
        public int Left, Top, Right, Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeComboBoxInfo
    {
        public int Size;
        public NativeRect Item, Button;
        public int ButtonState;
        public IntPtr Combo, Edit, List;
    }

    private static void VerifyDeliveryFormatChoice()
    {
        using var owner = new Form();
        owner.Show();
        Application.DoEvents();
        var choose = typeof(CommercialDocumentPrintService).GetMethod("ChooseDeliveryFormat",
            BindingFlags.Static | BindingFlags.NonPublic)!;
        foreach (var (answer, expected) in new (int, bool?)[] { (6, true), (7, false), (2, null) })
        {
            using var timer = new System.Windows.Forms.Timer { Interval = 100 };
            var seen = false;
            timer.Tick += (_, _) =>
            {
                var prompt = FindWindow("#32770", "Format du bon de livraison");
                if (prompt == IntPtr.Zero) return;
                seen = true;
                timer.Stop();
                PostMessage(prompt, 0x0111, (IntPtr)answer, IntPtr.Zero);
            };
            timer.Start();
            var result = (bool?)choose.Invoke(null, [owner]);
            timer.Stop();
            Check(seen && result == expected, "Le choix du format BL doit respecter Oui, Non et Annuler.");
        }
        owner.Close();
    }

    private static void VerifyClosePrompt(ClientRepository clients, ArticleRepository articles, VatRateRepository vats, bool save)
    {
        using var form = new DeliveryNoteEditForm(clients, articles, CommercialDocumentType.Invoice,
            vatRateRepository: vats);
        using var timer = new System.Windows.Forms.Timer { Interval = 100 };
        var promptSeen = false;
        timer.Tick += (_, _) =>
        {
            var prompt = FindWindow("#32770", "Enregistrer le brouillon");
            if (prompt == IntPtr.Zero) return;
            promptSeen = true;
            timer.Stop();
            PostMessage(prompt, 0x0111, (IntPtr)(save ? 6 : 7), IntPtr.Zero);
        };
        form.Shown += (_, _) =>
        {
            var client = Field<ComboBox>(form, "_client");
            client.SelectedItem = client.Items.Cast<Client>().Single(c => c.Code == "CODESEUL");
            Field<ComboBox>(form, "_article").Text = "TUBE";
            Field<TextBox>(form, "_quantity").Text = "1";
            Field<TextBox>(form, "_unitPrice").Text = "10";
            timer.Start();
            form.BeginInvoke(new Action(form.Close));
        };
        form.ShowDialog();
        timer.Stop();
        Check(promptSeen && form.WasClosedAsDraft == save,
            "La fermeture doit demander de conserver ou abandonner le brouillon.");
        if (save)
            Check(form.Document?.Lines.Count == 1 && form.Document.Lines[0].ArticleCode == "TUBE",
                "L'article en cours doit être ajouté au brouillon conservé.");
    }

    private static void VerifyAccounting(CommercialDocument document, List<VatRateSetting> vats)
    {
        var updateType = typeof(ApplicationUpdateService);
        var parseVersion = updateType.GetMethod(
            "ParseReleaseVersion", BindingFlags.Static | BindingFlags.NonPublic)!;
        var normalizeDigest = updateType.GetMethod(
            "NormalizeSha256", BindingFlags.Static | BindingFlags.NonPublic)!;
        Check((Version)parseVersion.Invoke(null, ["v2.0.0"])! == new Version(2, 0, 0)
            && (Version)parseVersion.Invoke(null, ["2.1.3"])! == new Version(2, 1, 3),
            "Les versions de release GitHub doivent être interprétées correctement.");
        Check((string?)normalizeDigest.Invoke(null, ["sha256:ABCDEF0123456789ABCDEF0123456789ABCDEF0123456789ABCDEF0123456789"])!
                == "ABCDEF0123456789ABCDEF0123456789ABCDEF0123456789ABCDEF0123456789"
            && (string?)normalizeDigest.Invoke(null, ["0000000000000000000000000000000000000000000000000000000000000000  fichier.zip"])!
                == "0000000000000000000000000000000000000000000000000000000000000000"
            && normalizeDigest.Invoke(null, ["invalide"]) is null,
            "L'empreinte SHA-256 de la release doit être validée.");
        var service = new AccountingExportService();
        Check(AccountingExportService.ClientAccount(" CAMBUS*L ") == "411CAMBUS*L",
            "Le caractère spécial du code client doit être conservé dans le compte Oxygène.");
        Check(AccountingExportService.ClientAccount("411CAMBUS*L") == "411CAMBUS*L",
            "Un code client déjà comptable ne doit pas recevoir un second préfixe 411.");
        document.Lines[1].FamilyCode = "RETOUR";
        foreach (var type in new[] { CommercialDocumentType.Invoice, CommercialDocumentType.CreditNote })
        {
            document.Type = type;
            var entries = service.BuildEntries(document, new Dictionary<string, string>
            {
                ["TUBE"] = "707000", ["RETOUR"] = "707200"
            }, vats);
            Check(entries.All(entry => entry.Debit >= 0 && entry.Credit >= 0)
                && entries.Sum(entry => entry.Debit) == entries.Sum(entry => entry.Credit)
                && entries.Any(entry => entry.Account == "707200"
                    && (type == CommercialDocumentType.Invoice ? entry.Debit == 100 : entry.Credit == 100)),
                "Les écritures des quantités négatives doivent rester équilibrées et positives.");
        }
        document.Type = CommercialDocumentType.Invoice;
        document.Lines[1].FamilyCode = "TUBE";

        var sample = new CommercialDocument
        {
            Id = 113,
            Type = CommercialDocumentType.Invoice,
            Number = "FA-22720",
            Date = new DateTime(2026, 4, 1),
            Client = new Client { Code = "CAMBUS*L", Name = "CAMBUS LASSALLE MASSEUBE" },
            Lines = [new CommercialDocumentLine
            {
                ArticleCode = "MAT", FamilyCode = "MAT", Designation = "Matériaux",
                Quantity = 1, UnitPriceHt = 241.37m, VatRate = 20
            }]
        };
        var sampleAccounts = new Dictionary<string, string> { ["MAT"] = "707000" };
        foreach (var (type, number, piece) in new[]
        {
            (CommercialDocumentType.Invoice, "FA-22720", "22720"),
            (CommercialDocumentType.CreditNote, "AV-22720", "AV22720")
        })
        {
            sample.Type = type;
            sample.Number = number;
            var sampleEntries = service.BuildEntries(sample, sampleAccounts, vats);
            var csvLines = AccountingExportService.FormatOxygeneCsv(sampleEntries)
                .Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
            var csvHeader = csvLines[0].Split(';');
            var csvRows = csvLines.Skip(1).Select(line => line.Split(';')).ToList();
            Check(csvHeader.Length == 37 && csvHeader[0] == "CODSOC" && csvHeader[^1] == "NUMCP2"
                && csvRows.All(row => row.Length == 37), "Le format ECRIT.CSV Oxygène doit avoir 37 colonnes.");
            Check(AccountingExportService.EntriesFileName == "ECRIT.CSV",
                "Le format retenu pour Oxygène doit être uniquement ECRIT.CSV.");
            var csvClient = csvRows.Single(row => row[4] == "411CAMBUS*L");
            Check(csvClient[2] == "VE" && csvClient[3] == "EUR" && csvClient[7] == "20260401"
                && csvClient[8] == piece && csvClient[10] == (type == CommercialDocumentType.Invoice ? "289,64" : "0,00")
                && csvClient[11] == (type == CommercialDocumentType.Invoice ? "0,00" : "289,64")
                && csvClient[13] == "113" && csvClient[17] == "20260531" && csvClient[18] == "289,64",
                $"La ligne tiers ECRIT.CSV est incorrecte pour {type}.");
            Check(csvRows.All(row => row[13] == "113"),
                "Toutes les écritures d'une facture doivent partager le même NIPIE.");
            Check(csvRows.Any(row => row[4] == "707000")
                && csvRows.Any(row => row[4] == "445710"),
                "Les comptes de vente et TVA configurés dans l'application doivent être exportés tels quels.");
            Check(sampleEntries.Count == 3 && csvRows.Count == sampleEntries.Count,
                $"ECRIT.CSV doit contenir toutes les écritures pour {type}.");
        }
        sample.Type = CommercialDocumentType.Invoice;
        sample.Number = "FA-22720";
        var fecLines = AccountingExportService.FormatFec(
                service.BuildEntries(sample, sampleAccounts, vats))
            .Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        var fecRows = fecLines.Skip(1).Select(line => line.Split('|')).ToList();
        Check(fecLines[0].Split('|').Length == 18
            && fecRows.All(row => row.Length == 18)
            && fecRows.All(row => row[0] == "VE" && row[2] == "113" && row[3] == "20260401")
            && fecRows.Single(row => row[4] == "707000")[12] == "241.37",
            "Le FEC doit contenir 18 colonnes, le journal VE et les comptes configurés.");
        var accountLines = AccountingExportService.FormatAccountCharacteristics([sample])
            .Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        var accountHeader = accountLines[0].Split(';');
        var accountClient = accountLines.Skip(1).Select(line => line.Split(';'))
            .Single(row => row[0] == "411CAMBUS*L");
        Check(accountHeader.Length == 56 && accountHeader[0] == "NUMCP" && accountHeader[^1] == "PARTICU"
            && accountClient.Length == 56 && accountClient[2] == "CAMBUS LASSALLE MASSEUBE"
            && accountClient[4] == "N" && accountClient[5] == "N" && accountClient[6] == "O"
            && AccountingExportService.AccountsFileName == "COMPT.CSV",
            "Le fichier COMPT.CSV doit utiliser le format complet Oxygène du client.");
    }

    private static void VerifyArticleFields(ClientRepository clients, ArticleRepository articles, VatRateRepository vats)
    {
        var isDateDesignation = typeof(DeliveryNoteEditForm).GetMethod("IsDateDesignation",
            BindingFlags.Static | BindingFlags.NonPublic)!;
        foreach (var text in new[] { "31/02/2026 chantier", "12/2026 article", "Article 11/1/2026" })
            Check(!(bool)isDateDesignation.Invoke(null, [text])!,
                $"Une désignation sans date complète valide ne doit pas être traitée comme une date : {text}.");

        foreach (var (type, cashSale) in Enum.GetValues<CommercialDocumentType>()
            .Select(type => (type, false)).Append((CommercialDocumentType.Invoice, true)))
        {
            using var form = new DeliveryNoteEditForm(clients, articles, type, vatRateRepository: vats,
                cashSale: cashSale, completeCashSale: cashSale ? _ => { } : null);
            form.Show();
            Application.DoEvents();
            var code = Field<ComboBox>(form, "_article");
            var description = Field<ComboBox>(form, "_articleDescription");
            var article = code.Items.Cast<Article>().Single(item => item.Code == "TUBE");
            Check(code.GetItemText(article) == "TUBE", $"La liste des codes contient un libellé pour {type}.");
            code.Focus();
            code.SelectedIndex = -1;
            code.Text = "";
            code.DroppedDown = true;
            Application.DoEvents();
            var info = new NativeComboBoxInfo { Size = Marshal.SizeOf<NativeComboBoxInfo>() };
            Check(GetComboBoxInfo(code.Handle, ref info) && info.List != IntPtr.Zero,
                "La liste déroulante des codes est inaccessible.");
            var index = code.Items.IndexOf(article);
            var rect = new NativeRect();
            SendMessage(info.List, 0x0198, (IntPtr)index, ref rect);
            var point = (IntPtr)(((rect.Top + 5) << 16) | (rect.Left + 5));
            SendMessage(info.List, 0x0200, IntPtr.Zero, point);
            Application.DoEvents();
            Check(description.Text == article.Designation && Field<System.Collections.IList>(form, "_tariffs").Count == 1,
                $"Le survol doit afficher le libellé sans appliquer les tarifs pour {type} : " +
                $"« {description.Text} », index {index}, sélection {code.SelectedIndex}, item {((Article?)code.SelectedItem)?.Code}, focus {code.Focused}, ouvert {code.DroppedDown}, {Field<System.Collections.IList>(form, "_tariffs").Count} tarifs.");
            code.SelectedIndex = -1;
            code.Text = "";
            code.DroppedDown = false;
            Application.DoEvents();
            Check(description.Text == "", $"Le libellé du survol doit disparaître sans sélection pour {type}.");
            code.DroppedDown = true;
            code.SelectedIndex = 0;
            SendMessage(code.Handle, 0x0100, (IntPtr)Keys.Down, IntPtr.Zero);
            SendMessage(code.Handle, 0x0101, (IntPtr)Keys.Down, IntPtr.Zero);
            Application.DoEvents();
            Check(code.SelectedItem is Article keyboardArticle
                && keyboardArticle.Code == "TUBE" && description.Text == keyboardArticle.Designation,
                $"Le parcours de la liste doit afficher le libellé pour {type}.");
            SendMessage(code.Handle, 0x0100, (IntPtr)Keys.Enter, IntPtr.Zero);
            SendMessage(code.Handle, 0x0101, (IntPtr)Keys.Enter, IntPtr.Zero);
            Application.DoEvents();
            Check(!code.DroppedDown && code.Text == "TUBE" && description.Text == article.Designation
                && Field<System.Collections.IList>(form, "_tariffs").Count == 7,
                $"La sélection au clavier doit conserver le libellé et les tarifs pour {type}.");
            code.SelectedIndex = -1;
            code.Text = "";
            code.DroppedDown = true;
            Application.DoEvents();
            SendMessage(info.List, 0x0200, IntPtr.Zero, point);
            SendMessage(info.List, 0x0201, (IntPtr)1, point);
            SendMessage(info.List, 0x0202, IntPtr.Zero, point);
            Application.DoEvents();
            Check(code.Text == "TUBE" && description.Text == article.Designation
                && Field<System.Collections.IList>(form, "_tariffs").Count == 7,
                $"Après un clic sur un code, son libellé et ses tarifs doivent rester affichés pour {type} : " +
                $"code « {code.Text} », libellé « {description.Text} ».");
            code.Text = "TUB";
            typeof(ComboBox).GetMethod("OnTextUpdate", BindingFlags.Instance | BindingFlags.NonPublic)!
                .Invoke(code, [EventArgs.Empty]);
            Application.DoEvents();
            Check(code.DroppedDown && code.Items.Count == 1, $"Le filtre de code doit rester actif pour {type}.");
            var filteredRect = new NativeRect();
            SendMessage(info.List, 0x0198, IntPtr.Zero, ref filteredRect);
            var filteredPoint = (IntPtr)(((filteredRect.Top + 5) << 16) | (filteredRect.Left + 5));
            SendMessage(info.List, 0x0200, IntPtr.Zero, filteredPoint);
            SendMessage(info.List, 0x0201, (IntPtr)1, filteredPoint);
            SendMessage(info.List, 0x0202, IntPtr.Zero, filteredPoint);
            Application.DoEvents();
            Check(code.Text == "TUBE" && description.Text == article.Designation
                && Field<System.Collections.IList>(form, "_tariffs").Count == 7,
                $"La sélection après recherche doit conserver le libellé et les tarifs pour {type}.");
            var tariffButton = Field<Button>(form, "_priceSelection");
            Check(cashSale
                ? tariffButton.Text == "2 - 11,00 €" && Field<TextBox>(form, "_unitPrice").Text == "11"
                    && Field<TextBox>(form, "_ttcPrice").Text == "13,2"
                : tariffButton.Text.Contains("Saisie libre") && Field<TextBox>(form, "_unitPrice").Text == "",
                $"Le tarif initial est incorrect pour {type}, comptant : {cashSale}.");
            SelectTariff(tariffButton, 6, cashSale ? 2 : 0);
            Check(tariffButton.Text == "6 - 15,00 €" && Field<TextBox>(form, "_unitPrice").Text == "15"
                && Field<TextBox>(form, "_ttcPrice").Text == "18",
                $"Le tarif sélectionné doit mettre à jour les prix HT et TTC pour {type}.");
            SelectTariff(tariffButton, -1, 6);
            Check(tariffButton.Text == "6 - 15,00 €" && Field<TextBox>(form, "_unitPrice").Text == "15",
                $"Annuler le choix du tarif ne doit pas modifier le prix pour {type}.");
            SelectTariff(tariffButton, 0, 6);
            Check(tariffButton.Text.Contains("Saisie libre") && Field<TextBox>(form, "_unitPrice").Text == "",
                $"La saisie libre doit rester disponible pour {type}.");
            SelectTariff(tariffButton, 6);
            Field<TextBox>(form, "_unitPrice").Text = "17";
            Check(tariffButton.Text.Contains("Saisie libre") && Field<TextBox>(form, "_unitPrice").Text == "17",
                $"Modifier le prix doit revenir en saisie libre pour {type}.");
            SelectTariff(tariffButton, -1);
            SelectTariff(tariffButton, 6);
            Field<TextBox>(form, "_ttcPrice").Text = "24";
            Check(tariffButton.Text.Contains("Saisie libre") && Field<TextBox>(form, "_unitPrice").Text == "20",
                $"Modifier le TTC doit revenir en saisie libre pour {type}.");
            code.SelectedItem = article;
            typeof(ComboBox).GetMethod("OnSelectionChangeCommitted", BindingFlags.Instance | BindingFlags.NonPublic)!
                .Invoke(code, [EventArgs.Empty]);
            Check(code.Text == "TUBE" && description.Text == "Tuyau modifié",
                $"Les champs code et libellé ne sont pas séparés pour {type}.");

            description.Text = "Tuyau modifié";
            typeof(ComboBox).GetMethod("OnTextUpdate", BindingFlags.Instance | BindingFlags.NonPublic)!
                .Invoke(description, [EventArgs.Empty]);
            Application.DoEvents();
            Check(code.Text == "", $"La saisie du libellé apparaît dans le code pour {type}.");
            Check(Method(form, "ResolveArticle").Invoke(form, [false]) is Article { Code: "TUBE" }
                && code.Text == "TUBE" && description.Text == "Tuyau modifié",
                $"La recherche par libellé ne renseigne pas le code pour {type}.");
            Check(Field<System.Collections.IList>(form, "_tariffs").Count == 7,
                $"Les tarifs doivent rester disponibles pour {type}.");

            description.Text = "Article libre";
            typeof(ComboBox).GetMethod("OnTextUpdate", BindingFlags.Instance | BindingFlags.NonPublic)!
                .Invoke(description, [EventArgs.Empty]);
            Application.DoEvents();
            Field<TextBox>(form, "_quantity").Text = "1";
            Field<TextBox>(form, "_unitPrice").Text = "10";
            Check((bool)Method(form, "AddLine", [typeof(bool)]).Invoke(form, [false])!,
                $"La désignation libre doit rester utilisable pour {type}.");
            var grid = Field<DataGridView>(form, "_linesGrid");
            Check(grid.Rows[0].Cells[0].Value?.ToString() == ""
                && grid.Rows[0].Cells[1].Value?.ToString() == "Article libre",
                $"La désignation libre a été enregistrée comme code pour {type}.");

            foreach (var label in new[] { "réduction", "TUB", "25/12/2026 Client Exemple", "11/1/2026 test",
                "11/01/11 ses", "1-2-26 travaux", "03.04.2026 chantier", "2026-5-7 Client",
                "2026/5/7 Client", "1er janvier 2026 livraison", "23 août 2025 Client",
                "20 11 2026 chantier", "vendredi 20 novembre 2026 livraison" })
            {
                var isDate = label != "réduction" && label != "TUB";
                var input = label == "TUB" ? code : description;
                input.Text = label;
                typeof(ComboBox).GetMethod("OnTextUpdate", BindingFlags.Instance | BindingFlags.NonPublic)!
                    .Invoke(input, [EventArgs.Empty]);
                Application.DoEvents();
                if (!isDate)
                {
                    Field<TextBox>(form, "_quantity").Text = "1";
                    Field<TextBox>(form, "_unitPrice").Text = "10";
                }
                else
                {
                    Field<TextBox>(form, "_quantity").Text = label == "11/1/2026 test" ? "" : "2";
                    Field<TextBox>(form, "_unitPrice").Text = label == "11/1/2026 test" ? "" : "10";
                    Field<ComboBox>(form, "_vatRateSelection").SelectedIndex = 0;
                }
                Check((bool)Method(form, "AddLine", [typeof(bool)]).Invoke(form, [false])!,
                    $"La saisie libre « {label} » doit être ajoutée pour {type}.");
                var added = (CommercialDocumentLine)grid.Rows[grid.Rows.Count - 1].Tag!;
                Check(added.ArticleCode == "" && added.Designation == label,
                    $"La saisie « {label} » ne doit pas sélectionner un article non choisi pour {type}.");
                if (isDate)
                {
                    Check(added.Quantity is null && added.UnitPriceHt is null && added.VatRate is null,
                        $"La date suivie d'un libellé ne doit pas créer de quantité, prix ou TVA pour {type}.");
                    var row = grid.Rows[grid.Rows.Count - 1];
                    Check(Enumerable.Range(2, 4).All(index => string.IsNullOrEmpty(
                        Convert.ToString(row.Cells[index].FormattedValue))),
                        $"La date suivie d'un libellé ne doit afficher aucun montant ou taux pour {type}.");
                }
            }
            form.GetType().GetField("_closingAfterSave", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(form, true);
            form.Close();
        }
    }

    private static IEnumerable<Control> Descendants(Control parent)
    {
        foreach (Control child in parent.Controls)
        {
            yield return child;
            foreach (var descendant in Descendants(child))
                yield return descendant;
        }
    }

    private static void SelectTariff(Button button, int index, int expectedSelected = 0)
    {
        using var timer = new System.Windows.Forms.Timer { Interval = 100 };
        var shown = false;
        timer.Tick += (_, _) =>
        {
            var dialog = Application.OpenForms.Cast<Form>().FirstOrDefault(form => form.Text == "Choisir un tarif");
            if (dialog is null) return;
            timer.Stop();
            shown = true;
            var choices = Descendants(dialog).OfType<Button>().ToList();
            var expected = new[] { "10,00 €", "11,00 €", "12,00 €", "13,00 €", "14,00 €", "15,00 €" };
            Check(choices.Count == 8 && choices[0].Text.Contains("saisie libre", StringComparison.OrdinalIgnoreCase)
                && expected.Select((price, i) => choices[i + 1].Text == $"{i + 1} - {price}").All(matches => matches),
                "La fenêtre doit afficher les six prix numérotés et la saisie libre.");
            Check(choices.Take(7).Select((choice, i) => (choice, i))
                .All(item => (item.choice.AccessibleDescription == "Tarif actuellement sélectionné") == (item.i == expectedSelected))
                && choices[expectedSelected].BackColor == Color.FromArgb(20, 100, 55)
                && choices[expectedSelected].ForeColor == Color.White,
                "La fenêtre doit mettre en évidence uniquement le tarif actuellement sélectionné.");
            choices[index < 0 ? choices.Count - 1 : index].PerformClick();
        };
        timer.Start();
        button.PerformClick();
        timer.Stop();
        Check(shown, "La fenêtre de choix des tarifs doit s'ouvrir.");
    }

    private static void VerifyRequiredQuantity(ClientRepository clients, ArticleRepository articles, VatRateRepository vats)
    {
        foreach (var (type, cashSale) in Enum.GetValues<CommercialDocumentType>()
            .Select(type => (type, false)).Append((CommercialDocumentType.Invoice, true)))
        {
            var previewCount = 0;
            using var form = new DeliveryNoteEditForm(clients, articles, type, vatRateRepository: vats,
                cashSale: cashSale, completeCashSale: cashSale ? _ => { } : null,
                printDocument: (_, _) => previewCount++);
            form.Show();
            Application.DoEvents();
            if (cashSale)
                Field<TextBox>(form, "_cashName").Text = "Client comptant";
            else
            {
                var client = Field<ComboBox>(form, "_client");
                client.SelectedItem = client.Items.Cast<Client>().Single(item => item.Code == "CODESEUL");
            }
            var code = Field<ComboBox>(form, "_article");
            var quantity = Field<TextBox>(form, "_quantity");
            var grid = Field<DataGridView>(form, "_linesGrid");
            Check(quantity.Text == "", $"La quantité initiale doit être vide pour {type}.");
            code.Text = "TUBE";
            Field<TextBox>(form, "_unitPrice").Text = "10";

            var addButton = Descendants(form).OfType<Button>()
                .Single(button => button.Text.Contains("Ajouter ligne"));
            void ClickAddLine(out bool promptSeen)
            {
                var warningSeen = false;
                using var timer = new System.Windows.Forms.Timer { Interval = 100 };
                timer.Tick += (_, _) =>
                {
                    var prompt = FindWindow("#32770", "Quantité non renseignée");
                    if (prompt == IntPtr.Zero) return;
                    warningSeen = true;
                    timer.Stop();
                    PostMessage(prompt, 0x0111, (IntPtr)1, IntPtr.Zero);
                };
                timer.Start();
                addButton.PerformClick();
                timer.Stop();
                promptSeen = warningSeen;
            }

            ClickAddLine(out var firstPromptSeen);
            Check(firstPromptSeen && grid.Rows.Count == 0 && quantity.Focused
                && code.Text == "TUBE"
                && form.Document is null && previewCount == 0,
                $"La première quantité vide doit afficher un avertissement sans ajouter la ligne pour {type}.");

            quantity.Text = "1.5";
            ClickAddLine(out var quantityPromptSeen);
            Check(!quantityPromptSeen && grid.Rows.Count == 1
                && ((CommercialDocumentLine)grid.Rows[0].Tag!).Quantity == 1.5m,
                $"La quantité doit pouvoir être saisie après l'avertissement pour {type}.");

            code.Text = "TUBE";
            Field<TextBox>(form, "_unitPrice").Text = "10";
            ClickAddLine(out var secondLinePromptSeen);
            Check(secondLinePromptSeen && grid.Rows.Count == 1,
                $"Une nouvelle ligne sans quantité doit déclencher son avertissement pour {type}.");
            ClickAddLine(out var secondLineRetryPromptSeen);
            Check(!secondLineRetryPromptSeen && grid.Rows.Count == 2
                && ((CommercialDocumentLine)grid.Rows[1].Tag!).Quantity is null,
                $"La seconde validation doit ajouter la ligne sans quantité pour {type}.");

            code.Text = "TUBE";
            Field<TextBox>(form, "_unitPrice").Text = "10";
            ClickAddLine(out var thirdLinePromptSeen);
            Check(thirdLinePromptSeen && grid.Rows.Count == 2,
                $"Chaque nouvelle ligne sans quantité doit déclencher un avertissement pour {type}.");
            ClickAddLine(out var thirdLineRetryPromptSeen);
            Check(!thirdLineRetryPromptSeen && grid.Rows.Count == 3
                && ((CommercialDocumentLine)grid.Rows[2].Tag!).Quantity is null,
                $"Chaque ligne peut être validée vide après son avertissement pour {type}.");

            grid.CurrentCell = grid.Rows[1].Cells[0];
            var editWarningSeen = false;
            var editSaveClicks = 0;
            using (var timer = new System.Windows.Forms.Timer { Interval = 100 })
            {
                timer.Tick += (_, _) =>
                {
                    var prompt = FindWindow("#32770", "Quantité non renseignée");
                    if (prompt != IntPtr.Zero)
                    {
                        editWarningSeen = true;
                        PostMessage(prompt, 0x0111, (IntPtr)1, IntPtr.Zero);
                        return;
                    }
                    var editor = Application.OpenForms.Cast<Form>()
                        .FirstOrDefault(candidate => candidate.Text == "Modifier la ligne");
                    if (editor is null) return;
                    if (editSaveClicks >= 2) return;
                    editSaveClicks++;
                    Descendants(editor).OfType<Button>()
                        .Single(button => button.Text.Contains("Enregistrer")).PerformClick();
                };
                timer.Start();
                Method(form, "EditSelectedLine").Invoke(form, null);
                timer.Stop();
            }
            Check(editWarningSeen && editSaveClicks == 2
                && ((CommercialDocumentLine)grid.Rows[1].Tag!).Quantity is null,
                $"La modification doit aussi avertir une fois puis accepter la ligne vide pour {type}.");

            code.Text = "25/12/2026";
            Check((bool)Method(form, "AddLine", [typeof(bool)]).Invoke(form, [false])!
                && grid.Rows.Count == 4 && ((CommercialDocumentLine)grid.Rows[3].Tag!).Quantity is null,
                $"Une ligne de date doit rester possible sans quantité pour {type}.");
            form.GetType().GetField("_closingAfterSave", BindingFlags.Instance | BindingFlags.NonPublic)!
                .SetValue(form, true);
            form.Close();
        }
    }

    private static void VerifyPdf(CommercialDocument document)
    {
        var path = Path.Combine(Path.GetTempPath(), $"gescom-workflow-{Guid.NewGuid():N}.pdf");
        try
        {
            foreach (var type in Enum.GetValues<CommercialDocumentType>())
            {
                document.Type = type;
                typeof(CommercialDocumentPdfGenerator).GetMethod("SaveSingle", BindingFlags.Static | BindingFlags.NonPublic)!
                    .Invoke(null, [document, path, new DocumentOutputSettings()]);
                var text = PdfText.Read(path).Single();
                Check(text.Contains("-10.00") && !text.Contains("NOTE-PRIVEE"),
                    $"Le PDF {type} doit afficher la quantité négative mais pas les notes internes.");
            }
            document.Type = CommercialDocumentType.Invoice;
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }

    private static void VerifyCashSale(CommercialDocumentRepository documents, Client client)
    {
        var cash = new CommercialDocument
        {
            Type = CommercialDocumentType.Invoice,
            Client = new Client { Code = "COMPTANT", Name = "Client comptant", Address = "Adresse" },
            Lines = [new CommercialDocumentLine { Designation = "Vente", Quantity = 1, UnitPriceHt = 10 }]
        };
        documents.CompleteCashSale(cash);
        Check(cash.IsValidated && cash.Number == "" && documents.Search("").All(item => item.Id != cash.Id),
            "La vente comptant doit être validée et supprimée sans numéro de facture.");
        var next = new CommercialDocument
        {
            Type = CommercialDocumentType.Invoice, Client = client,
            Lines = [new CommercialDocumentLine { Designation = "Suivante", Quantity = 1, UnitPriceHt = 10 }]
        };
        documents.SaveDraftDocument(next);
        Check(documents.ValidateDocument(next.Id).StartsWith("FA-"), "La facture suivante doit être numérotée.");
    }

    private static void VerifyCashEditor(ClientRepository clients, ArticleRepository articles, VatRateRepository vats,
        CommercialDocumentRepository documents)
    {
        var path = Path.Combine(Path.GetTempPath(), $"gescom-cash-{Guid.NewGuid():N}.pdf");
        var previewCount = 0;
        try
        {
            using var form = new DeliveryNoteEditForm(clients, articles, CommercialDocumentType.Invoice,
                cashSale: true, vatRateRepository: vats, completeCashSale: document => documents.CompleteCashSale(document),
                printDocument: (document, _) =>
                {
                    previewCount++;
                    Check(document.IsCashSale && document.Number == "" && document.Lines.Count == 1,
                        "L'aperçu comptant doit conserver son type sans référence provisoire.");
                    var settings = new DocumentOutputSettings();
                    settings.Elements["title.invoice"] = new DocumentTextStyle { Text = "FACTURE PERSONNALISÉE N°" };
                    var savePdf = typeof(CommercialDocumentPdfGenerator).GetMethod("SaveSingle",
                        BindingFlags.Static | BindingFlags.NonPublic)!;
                    document.Number = "FA-REFERENCE-123";
                    document.Lines.AddRange(Enumerable.Range(0, 60).Select(i =>
                        new CommercialDocumentLine { Designation = $"Article {i}", Quantity = 1, UnitPriceHt = 1 }));
                    savePdf.Invoke(null, [document, path, settings]);
                    var pages = PdfText.Read(path);
                    Check(pages.Count > 1 && pages.All(page => page.Contains("VENTE COMPTANT")
                        && !page.Contains("FACTURE PERSONNALISÉE") && !page.Contains("FA-REFERENCE-123")),
                        "Chaque page de la vente comptant doit afficher son titre sans numéro.");
                });
            form.Show();
            Application.DoEvents();
            Field<TextBox>(form, "_cashName").Text = "Nom comptant";
            Field<TextBox>(form, "_cashAddress").Text = "Adresse comptant";
            Field<ComboBox>(form, "_article").Text = "TUBE";
            Field<TextBox>(form, "_quantity").Text = "2";
            Field<TextBox>(form, "_unitPrice").Text = "10";
            Method(form, "PrintCurrentDraft").Invoke(form, [DateTime.Today]);
            Method(form, "PrintCurrentDraft").Invoke(form, [DateTime.Today]);
            Check(previewCount == 2, "Les aperçus comptant doivent rester disponibles.");
            Method(form, "Save").Invoke(form, [DateTime.Today]);
            Check(form.Document is { IsCashSale: true, IsValidated: true, Client.Name: "Nom comptant", Client.Address: "Adresse comptant" }
                && form.Document.Number == "" && documents.Search("").All(item => item.Id != form.Document.Id),
                "La vente comptant doit être validée puis supprimée depuis son écran.");
            VerifyCashPrintPrompt(form.Document!, documents, path);
            var anonymousPreview = false;
            using var anonymous = new DeliveryNoteEditForm(clients, articles, CommercialDocumentType.Invoice,
                cashSale: true, vatRateRepository: vats, completeCashSale: document => documents.CompleteCashSale(document),
                printDocument: (document, _) =>
                {
                    var savePdf = typeof(CommercialDocumentPdfGenerator).GetMethod("SaveSingle",
                        BindingFlags.Static | BindingFlags.NonPublic)!;
                    savePdf.Invoke(null, [document, path, new DocumentOutputSettings()]);
                    anonymousPreview = PdfText.Read(path).Single().Contains("VENTE COMPTANT");
                });
            anonymous.Show();
            Application.DoEvents();
            Field<ComboBox>(anonymous, "_article").Text = "TUBE";
            Field<TextBox>(anonymous, "_quantity").Text = "1";
            Field<TextBox>(anonymous, "_unitPrice").Text = "10";
            Method(anonymous, "PrintCurrentDraft").Invoke(anonymous, [DateTime.Today]);
            Method(anonymous, "Save").Invoke(anonymous, [DateTime.Today]);
            Check(anonymousPreview && anonymous.Document is { IsValidated: true, Client.Name: "", Client.Address: "" },
                "La vente comptant doit pouvoir être prévisualisée et validée sans nom ni adresse.");
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }

    private static void VerifyCashPrintPrompt(CommercialDocument document, CommercialDocumentRepository documents, string path)
    {
        using var mainForm = new MainForm();
        mainForm.Show();
        Application.DoEvents();
        var modules = Field<List<Button>>(mainForm, "_moduleButtons");
        var invoiceButton = modules.Single(button => button.Text == "[F2]  FACTURES");
        var menu = invoiceButton.Parent!;
        var invoiceIndex = menu.Controls.GetChildIndex(invoiceButton);
        Check(menu.Controls[invoiceIndex + 1].Text == "[VENTE] COMPTANT"
            && modules[3].Text == "[F3]  BONS DE LIVRAISON",
            "La vente comptant doit suivre les factures sans modifier les raccourcis des modules.");
        foreach (var accept in new[] { true, false })
        {
            using var timer = new System.Windows.Forms.Timer { Interval = 100 };
            var promptSeen = false;
            var printCount = 0;
            timer.Tick += (_, _) =>
            {
                var prompt = FindWindow("#32770", "Vente comptant");
                if (prompt == IntPtr.Zero) return;
                promptSeen = true;
                timer.Stop();
                PostMessage(prompt, 0x0111, (IntPtr)(accept ? 6 : 7), IntPtr.Zero);
            };
            Action<CommercialDocument, IWin32Window> print = (printed, owner) =>
            {
                printCount++;
                Check(ReferenceEquals(printed, document) && ReferenceEquals(owner, mainForm)
                    && printed.IsValidated && printed.Number == ""
                    && documents.Search("").All(item => item.Id != printed.Id),
                    "L'impression doit utiliser la vente validée et supprimée.");
                var savePdf = typeof(CommercialDocumentPdfGenerator).GetMethod("SaveSingle",
                    BindingFlags.Static | BindingFlags.NonPublic)!;
                savePdf.Invoke(null, [printed, path, new DocumentOutputSettings()]);
                var text = PdfText.Read(path).Single();
                Check(text.Contains("VENTE COMPTANT") && !text.Contains("BROUILLON-FA-")
                    && text.Contains("Nom comptant") && text.Contains("TUBE"),
                    "Le PDF de la vente validée doit contenir les bonnes données sans numéro.");
            };
            timer.Start();
            Method(mainForm, "OfferCashSalePrint").Invoke(mainForm, [document, print]);
            timer.Stop();
            Check(promptSeen && printCount == (accept ? 1 : 0),
                "La demande d'impression doit respecter le choix Oui ou Non.");
        }
        mainForm.Close();
    }

    private static void VerifyPreviewDraftNumbers(ClientRepository clients, ArticleRepository articles,
        VatRateRepository vats, CommercialDocumentRepository documents)
    {
        var path = Path.Combine(Path.GetTempPath(), $"gescom-preview-number-{Guid.NewGuid():N}.pdf");
        var numbers = new HashSet<string>();
        try
        {
            var savePdf = typeof(CommercialDocumentPdfGenerator).GetMethod("SaveSingle",
                BindingFlags.Static | BindingFlags.NonPublic)!;
            foreach (var type in Enum.GetValues<CommercialDocumentType>())
            {
                var previews = new List<string>();
                using var form = new DeliveryNoteEditForm(clients, articles, type, printDocument: (document, _) =>
                {
                    previews.Add(document.Number);
                    Check(document.Lines.Count == 1, $"La ligne en cours doit figurer dans l'aperçu {type}.");
                    savePdf.Invoke(null, [document, path, new DocumentOutputSettings()]);
                    Check(PdfText.Read(path).Single().Contains(document.Number),
                        $"La référence provisoire doit apparaître intégralement dans le PDF {type}.");
                }, vatRateRepository: vats);
                form.Show();
                Application.DoEvents();
                var clientBox = Field<ComboBox>(form, "_client");
                clientBox.SelectedItem = clientBox.Items.Cast<Client>().Single(client => client.Code == "CODESEUL");
                Field<ComboBox>(form, "_article").Text = "TUBE";
                Field<TextBox>(form, "_quantity").Text = "1";
                Field<TextBox>(form, "_unitPrice").Text = "10";
                var before = documents.Search("").Count;
                Method(form, "PrintCurrentDraft").Invoke(form, [DateTime.Today]);
                Method(form, "PrintCurrentDraft").Invoke(form, [DateTime.Today]);
                Check(previews.Count == 2 && previews[0] == previews[1] && numbers.Add(previews[0])
                    && previews[0].StartsWith("BROUILLON-", StringComparison.Ordinal)
                    && documents.Search("").Count == before,
                    $"La référence d'aperçu {type} doit être unique, stable et sans enregistrement automatique.");

                Method(form, "Save").Invoke(form, [DateTime.Today]);
                var draft = form.Document ?? throw new InvalidOperationException("Brouillon non construit.");
                Check(draft.Number == previews[0], $"La référence d'aperçu {type} doit être conservée.");
                documents.SaveDraftDocument(draft);
                var loaded = documents.GetById(draft.Id);
                Check(loaded.Number == previews[0], $"La référence {type} doit être persistée.");
                savePdf.Invoke(null, [loaded, path, new DocumentOutputSettings()]);
                Check(PdfText.Read(path).Single().Contains(previews[0]),
                    $"La référence {type} doit rester visible après enregistrement.");
                string? existingPreview = null;
                using (var edit = new DeliveryNoteEditForm(clients, articles, type, loaded,
                    printDocument: (document, _) => existingPreview = document.Number, vatRateRepository: vats))
                {
                    edit.Show();
                    Application.DoEvents();
                    Method(edit, "PrintCurrentDraft").Invoke(edit, [DateTime.Today]);
                    Check(existingPreview == previews[0], $"L'aperçu du brouillon {type} doit garder sa référence : " +
                        $"« {existingPreview} », attendu « {previews[0]} », code « {Field<ComboBox>(edit, "_article").Text} ».");
                    edit.GetType().GetField("_closingAfterSave", BindingFlags.Instance | BindingFlags.NonPublic)!
                        .SetValue(edit, true);
                    edit.Close();
                }
                if (type != CommercialDocumentType.Quote)
                {
                    var finalNumber = documents.ValidateDocument(draft.Id);
                    if (type == CommercialDocumentType.DeliveryNote)
                    {
                        Check(finalNumber == previews[0],
                            "Le BL doit conserver la référence imprimée avant enregistrement.");
                        var grouped = documents.Search("").Where(item =>
                                item.Type == CommercialDocumentType.Invoice && !item.IsValidated)
                            .Select(item => documents.GetById(item.Id))
                            .Single(item => item.DeliveryNoteNumbers.Contains(finalNumber));
                        Check(grouped.Lines.Any(line => line.DeliveryNoteNumber == previews[0]),
                            "La facture doit utiliser la référence d'aperçu du BL.");
                    }
                    else
                        Check(finalNumber != previews[0] && !finalNumber.StartsWith("BROUILLON-", StringComparison.Ordinal),
                            $"La validation {type} doit attribuer un numéro définitif.");
                }
            }
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }

    private static void VerifyQuoteDeletion(Func<SqliteConnection> open, CommercialDocumentRepository documents,
        ClientRepository clients, ArticleRepository articles)
    {
        CommercialDocument NewQuote() => new()
        {
            Type = CommercialDocumentType.Quote,
            Client = clients.Search("CODESEUL").Single(),
            Lines = [new CommercialDocumentLine { Designation = "Ligne devis", Quantity = 1, UnitPriceHt = 2, VatRate = 20 }]
        };
        var draft = NewQuote();
        documents.SaveDraftDocument(draft);
        var accepted = NewQuote();
        documents.SaveDraftDocument(accepted);
        documents.AcceptQuote(accepted.Id);
        using var form = new DocumentListForm(documents, clients, articles, CommercialDocumentType.Quote);
        form.Show();
        Application.DoEvents();
        var button = Descendants(form).OfType<Button>().Single(item => item.Text == "[SUPPR] Supprimer");
        var grid = Field<DataGridView>(form, "_grid");
        void Delete(int id, bool confirm)
        {
            var row = grid.Rows.Cast<DataGridViewRow>()
                .Single(item => item.DataBoundItem is CommercialDocumentSummary summary && summary.Id == id);
            grid.CurrentCell = row.Cells[0];
            using var timer = new System.Windows.Forms.Timer { Interval = 100 };
            var prompted = false;
            timer.Tick += (_, _) =>
            {
                var prompt = FindWindow("#32770", "Confirmer la suppression");
                if (prompt == IntPtr.Zero) return;
                prompted = true;
                timer.Stop();
                PostMessage(prompt, 0x0111, (IntPtr)(confirm ? 6 : 7), IntPtr.Zero);
            };
            timer.Start();
            button.PerformClick();
            timer.Stop();
            Check(prompted, "La suppression du devis doit demander confirmation.");
        }
        Delete(draft.Id, false);
        Check(documents.Search("").Any(item => item.Id == draft.Id), "Annuler doit conserver le devis.");
        Delete(draft.Id, true);
        Delete(accepted.Id, true);
        Check(!documents.Search("").Any(item => item.Id == draft.Id || item.Id == accepted.Id)
            && grid.Rows.Cast<DataGridViewRow>().All(row => row.DataBoundItem is not CommercialDocumentSummary item
                || item.Id != draft.Id && item.Id != accepted.Id),
            "Les devis brouillon et accepté doivent disparaître de la liste après confirmation.");
        using var connection = open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM DocumentLines WHERE DocumentId IN ($draft, $accepted);";
        command.Parameters.AddWithValue("$draft", draft.Id);
        command.Parameters.AddWithValue("$accepted", accepted.Id);
        Check(Convert.ToInt64(command.ExecuteScalar()) == 0, "Les lignes des devis supprimés doivent être supprimées.");
        form.Close();
    }

    private static void VerifyFilter(CommercialDocumentRepository documents, ClientRepository clients,
        ArticleRepository articles, int draftId)
    {
        var client = clients.Search("CODESEUL").Single();
        var normal = new CommercialDocument
        {
            Type = CommercialDocumentType.Invoice, Client = client,
            Lines = [new CommercialDocumentLine { Designation = "Filtre", Quantity = 1, UnitPriceHt = 1 }]
        };
        documents.SaveDraftDocument(normal);
        using var form = new DocumentListForm(documents, clients, articles, CommercialDocumentType.Invoice);
        var grid = Field<DataGridView>(form, "_grid");
        var filterButton = Field<Button>(form, "_filterButton");
        var menu = filterButton.ContextMenuStrip!;
        Check(menu.Items.Count == 4, "Le bouton filtre doit proposer les quatre catégories.");
        menu.Items[1].PerformClick();
        Check(filterButton.Text.Contains("Brouillons"), "Le bouton doit afficher le filtre choisi.");
        var filter = Method(form, "SetInvoiceFilter");
        var filterType = filter.GetParameters()[0].ParameterType;
        void Set(string name) => filter.Invoke(form, [Enum.Parse(filterType, name)]);
        List<CommercialDocumentSummary> Rows() => ((IEnumerable<CommercialDocumentSummary>)grid.DataSource!).ToList();
        Set("Draft");
        Check(Rows().Any(item => item.Id == normal.Id) && Rows().All(item => !item.IsValidated && !item.IsInvoiceFromDeliveryNotes)
            && Rows().All(item => item.Id != draftId), "Le filtre brouillons doit exclure les factures issues de BL.");
        Set("FromDeliveryNotes");
        Check(Rows().Any(item => item.Id == draftId) && Rows().All(item => !item.IsValidated && item.IsInvoiceFromDeliveryNotes),
            "Le filtre BL doit afficher les seuls brouillons issus de BL.");
        var search = Field<TextBox>(form, "_search");
        search.Text = normal.Number;
        Check(Rows().Count == 0, "La recherche doit rester combinée au filtre.");
        search.Clear();
        Method(form, "ToggleValidatedOnly").Invoke(form, null);
        var filtered = Rows();
        Check(filtered.Count > 0 && filtered.All(item => item.IsValidated)
            && filtered.All(item => item.Id != draftId), "Filtre factures validées incorrect.");
        Method(form, "ToggleValidatedOnly").Invoke(form, null);
        Check(Rows().Any(item => item.Id == draftId) && Rows().Any(item => item.Id == normal.Id),
            "Le filtre doit être réversible.");
        documents.ValidateDocument(draftId);
        Set("FromDeliveryNotes");
        Check(Rows().All(item => item.Id != draftId), "Une facture BL validée ne doit plus être classée en brouillon BL.");
        Set("Validated");
        Check(Rows().Any(item => item.Id == draftId), "Une facture BL validée doit figurer dans les validées.");
    }

    private static void VerifyInvoiceCategory(CommercialDocumentRepository documents, ClientRepository clients,
        ArticleRepository articles, VatRateRepository vats)
    {
        var client = clients.Search("CLIENT2").Single();
        var delivery = Delivery(client, "Ligne de catégorie", 2);
        documents.SaveDraftDocument(delivery);
        var number = documents.ValidateDocument(delivery.Id);
        var invoiceId = documents.Search("").Single(item =>
            item.Type == CommercialDocumentType.Invoice && item.ClientCode == client.Code && !item.IsValidated).Id;
        var original = documents.GetById(invoiceId);
        var originalTotal = original.TotalHt;
        Check(original.IsInvoiceFromDeliveryNotes, "Une facture créée depuis un BL doit être classée issue des BL.");

        void ChangeCategory(bool fromDeliveryNotes)
        {
            var draft = documents.GetById(invoiceId);
            using var edit = new DeliveryNoteEditForm(clients, articles, CommercialDocumentType.Invoice,
                draft, vatRateRepository: vats);
            edit.Show();
            Application.DoEvents();
            var category = Field<ComboBox>(edit, "_invoiceCategory");
            Check(category.SelectedIndex == (draft.IsInvoiceFromDeliveryNotes ? 1 : 0),
                "La modification doit afficher la catégorie enregistrée.");
            category.SelectedIndex = fromDeliveryNotes ? 1 : 0;
            Check(documents.GetById(invoiceId).IsInvoiceFromDeliveryNotes == draft.IsInvoiceFromDeliveryNotes,
                "La catégorie ne doit pas changer avant l'enregistrement.");
            Method(edit, "Save").Invoke(edit, [DateTime.Today]);
            Check(edit.Document is not null && edit.InvoiceFromDeliveryNotes == fromDeliveryNotes,
                "La modification doit transmettre la catégorie choisie.");
            documents.UpdateDraftDocument(edit.Document!, edit.DeliveryNumberChanges, edit.InvoiceFromDeliveryNotes);
        }

        ChangeCategory(false);
        var normal = documents.GetById(invoiceId);
        Check(!normal.IsInvoiceFromDeliveryNotes && normal.DeliveryNoteNumbers.Contains(number)
            && normal.Lines.Single().DeliveryNoteNumber == number && normal.TotalHt == originalTotal
            && !documents.Search("").Single(item => item.Id == invoiceId).IsInvoiceFromDeliveryNotes,
            "La facture brouillon doit conserver les lignes, montants et références BL.");

        var next = Delivery(client, "Nouveau BL", 1);
        documents.SaveDraftDocument(next);
        documents.ValidateDocument(next.Id);
        Check(documents.GetById(invoiceId).Lines.Count == 1
            && documents.Search("").Any(item => item.Id != invoiceId
                && item.ClientCode == client.Code && item.IsInvoiceFromDeliveryNotes),
            "Une facture reclassée en brouillon ne doit pas recevoir de nouveaux BL.");

        ChangeCategory(true);
        Check(documents.GetById(invoiceId).IsInvoiceFromDeliveryNotes
            && documents.Search("").Single(item => item.Id == invoiceId).IsInvoiceFromDeliveryNotes,
            "La catégorie issue des BL doit pouvoir être rétablie.");
    }

    private static void VerifyDisplaySettings(Func<SqliteConnection> open, ClientRepository clients,
        ArticleRepository articles, VatRateRepository vats, CommercialDocumentRepository documents)
    {
        var repository = Create<ApplicationDisplaySettingsRepository>(open);
        Check(repository.GetFontSize() is null, "Les tailles d'origine doivent être utilisées par défaut.");
        var settingsType = typeof(MainForm).Assembly.GetType("GestionMsDos.Forms.ApplicationDisplaySettingsForm")!;
        using (var settingsForm = (Form)Activator.CreateInstance(settingsType, repository)!)
        {
            settingsForm.Show();
            Application.DoEvents();
            Descendants(settingsForm).OfType<NumericUpDown>().Single().Value = 24;
            Descendants(settingsForm).OfType<Button>().Single(button => button.Text == "Enregistrer").PerformClick();
        }
        Check(Create<ApplicationDisplaySettingsRepository>(open).GetFontSize() == 24,
            "La taille choisie doit être conservée en base.");
        var display = typeof(MainForm).Assembly.GetType("GestionMsDos.Forms.ApplicationDisplay")!;
        var fontSize = display.GetProperty("FontSize", BindingFlags.Static | BindingFlags.Public)!;
        fontSize.SetValue(null, repository.GetFontSize());
        try
        {
            using var clientForm = new ClientListForm(clients);
            using var articleForm = new ArticleListForm(articles);
            using var documentForm = new DocumentListForm(documents, clients, articles, CommercialDocumentType.Invoice);
            using var editor = new DeliveryNoteEditForm(clients, articles, CommercialDocumentType.Invoice, vatRateRepository: vats);
            foreach (var form in new Form[] { clientForm, articleForm, documentForm, editor })
            {
                form.Show();
                Application.DoEvents();
                foreach (var grid in Descendants(form).OfType<DataGridView>())
                    Check(grid.Font.Size == 24 && grid.AutoSizeRowsMode == DataGridViewAutoSizeRowsMode.DisplayedCells
                        && grid.AutoSizeColumnsMode == DataGridViewAutoSizeColumnsMode.DisplayedCells,
                        "Les tableaux doivent adapter police, lignes et colonnes.");
            }
            Check(Field<TextBox>(clientForm, "_codeSearch").Font.Size == 24
                && Field<TextBox>(clientForm, "_nameSearch").Font.Size == 24
                && Field<TextBox>(articleForm, "_codeSearch").Font.Size == 24
                && Field<TextBox>(articleForm, "_designationSearch").Font.Size == 24
                && Field<TextBox>(documentForm, "_search").Font.Size == 24
                && Field<ComboBox>(editor, "_article").Font.Size == 24
                && Field<ComboBox>(editor, "_articleDescription").Font.Size == 24
                && Field<ComboBox>(editor, "_client").Font.Size == 24,
                "Tous les champs de recherche doivent utiliser la taille choisie.");
        }
        finally
        {
            using var settingsForm = (Form)Activator.CreateInstance(settingsType, repository)!;
            settingsForm.Show();
            Application.DoEvents();
            Descendants(settingsForm).OfType<Button>().Single(button => button.Text == "Par défaut").PerformClick();
        }
        Check(repository.GetFontSize() is null && fontSize.GetValue(null) is null,
            "La réinitialisation doit rétablir les tailles par défaut.");
    }

    private static void VerifySearchForms(ClientRepository clients, ArticleRepository articles)
    {
        using (var form = new ClientListForm(clients))
        {
            form.Show();
            Application.DoEvents();
            var code = Field<TextBox>(form, "_codeSearch");
            var name = Field<TextBox>(form, "_nameSearch");
            var grid = Field<DataGridView>(form, "_grid");
            code.Text = "CODESEUL";
            Check(grid.Rows.Count == 1, "La recherche par code client ne filtre pas correctement.");
            code.Clear();
            name.Text = "dup";
            Check(grid.Rows.Count == 1 && grid.Rows[0].Cells[0].Value?.ToString() == "CLIENT2",
                "La recherche par libellé client ne filtre pas correctement.");
            code.Text = "CODESEUL";
            Check(grid.Rows.Count == 0, "Les recherches client simultanées doivent se combiner.");
            form.Close();
        }

        using (var form = new ArticleListForm(articles))
        {
            form.Show();
            Application.DoEvents();
            var code = Field<TextBox>(form, "_codeSearch");
            var designation = Field<TextBox>(form, "_designationSearch");
            var grid = Field<DataGridView>(form, "_grid");
            code.Text = "TUB";
            Check(grid.Rows.Count == 1, "La recherche par code article ne filtre pas correctement.");
            var tariffColumns = grid.Columns.Cast<DataGridViewColumn>()
                .Where(column => column.DataPropertyName.StartsWith("Price", StringComparison.Ordinal)).ToList();
            Check(tariffColumns.Count == 6 && tariffColumns.Select((column, i) =>
                column.HeaderText == $"Tarif {i + 1}" && column.DataPropertyName == $"Price{i}").All(value => value),
                "Le fichier article doit présenter les six tarifs dans l'ordre.");
            for (var i = 0; i < 6; i++)
                Check(Convert.ToDecimal(grid.Rows[0].Cells[tariffColumns[i].Index].Value) == 10 + i,
                    $"Le tarif {i + 1} doit afficher le prix correspondant.");
            code.Clear();
            designation.Text = "racc";
            Check(grid.Rows.Count == 1 && grid.Rows[0].Cells[0].Value?.ToString() == "AUTRE",
                "La recherche par libellé article ne filtre pas correctement.");
            Check(tariffColumns.All(column => Convert.ToDecimal(grid.Rows[0].Cells[column.Index].Value) == 0
                && !string.IsNullOrWhiteSpace(grid.Rows[0].Cells[column.Index].FormattedValue?.ToString())),
                "Les six tarifs à zéro doivent être affichés.");
            code.Text = "TUB";
            Check(grid.Rows.Count == 0, "Les recherches article simultanées doivent se combiner.");
            form.Close();
        }
    }

    private static T Create<T>(Func<SqliteConnection> open) where T : class =>
        (T)Activator.CreateInstance(typeof(T), BindingFlags.Instance | BindingFlags.NonPublic, null, [open], null)!;
    private static T Field<T>(object instance, string name) =>
        (T)instance.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(instance)!;
    private static MethodInfo Method(object instance, string name, Type[]? types = null) =>
        types is null
            ? instance.GetType().GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic)!
            : instance.GetType().GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic, types)!;
    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
