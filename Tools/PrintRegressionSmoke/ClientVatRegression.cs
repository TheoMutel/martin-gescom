using System.Reflection;
using GestionMsDos.Data;
using GestionMsDos.Domain;
using GestionMsDos.Forms;
using Microsoft.Data.Sqlite;

internal static class ClientVatRegression
{
    public static void Run()
    {
        var path = Path.Combine(Path.GetTempPath(), $"gescom-vat-test-{Guid.NewGuid():N}.db");
        var connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = path,
            ForeignKeys = true,
            Pooling = false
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
                BindingFlags.Static | BindingFlags.NonPublic, [typeof(SqliteConnection)])
                ?? throw new InvalidOperationException("Initialisation de test introuvable.");
            using (var connection = Open())
            {
                initialize.Invoke(null, [connection]);
                using var legacy = connection.CreateCommand();
                legacy.CommandText = """
                    DROP TABLE DocumentVatNumbers;
                    ALTER TABLE Clients DROP COLUMN VatNumber;
                    ALTER TABLE DocumentOutputSettings DROP COLUMN ElementsJson;
                    INSERT INTO Clients (Code, Name) VALUES ('OLD', 'Client existant');
                    INSERT INTO Documents (DocumentType, Number, DocumentDate, ClientCode, ClientName)
                    VALUES ('Invoice', 'FA-OLD', '2026-01-01', 'OLD', 'Client existant');
                    """;
                legacy.ExecuteNonQuery();
                initialize.Invoke(null, [connection]);
                initialize.Invoke(null, [connection]);
            }

            var clients = CreateRepository<ClientRepository>(Open);
            var documents = CreateRepository<CommercialDocumentRepository>(Open);
            var old = clients.Search("OLD").Single();
            Check(old.VatNumber == "", "Un client migré doit avoir un numéro TVA vide.");
            var oldId = documents.Search("FA-OLD").Single().Id;
            Check(documents.GetById(oldId).Client.VatNumber == "", "Le document migré doit être vide.");
            old.VatNumber = " FR12345678901 ";
            clients.Save(old);
            Check(clients.Search("OLD").Single().VatNumber == "FR12345678901", "TVA client non enregistrée.");
            Check(documents.GetById(oldId).Client.VatNumber == "FR12345678901",
                "Le document validé existant doit recevoir le numéro manquant.");
            using (var connection = Open())
            using (var locked = connection.CreateCommand())
            {
                locked.CommandText = "UPDATE Documents SET ClientName = 'modifié' WHERE Id = $id;";
                locked.Parameters.AddWithValue("$id", oldId);
                var rejected = false;
                try { locked.ExecuteNonQuery(); }
                catch (SqliteException) { rejected = true; }
                Check(rejected, "Le document validé doit rester verrouillé.");
            }

            old.VatNumber = "FR99999999999";
            clients.Save(old);
            Check(documents.GetById(oldId).Client.VatNumber == "FR12345678901",
                "Le numéro historique ne doit pas être remplacé.");
            var draft = new CommercialDocument
            {
                Type = CommercialDocumentType.Invoice,
                Client = clients.Search("OLD").Single(),
                Lines = [new CommercialDocumentLine { Designation = "Test", Quantity = 1, UnitPriceHt = 1 }]
            };
            documents.SaveDraftDocument(draft);
            Check(documents.GetById(draft.Id).Client.VatNumber == "FR99999999999",
                "Le nouveau document doit enregistrer le numéro actuel.");
            draft.Client.VatNumber = "";
            documents.UpdateDraftDocument(draft);
            Check(documents.GetById(draft.Id).Client.VatNumber == "", "La modification du brouillon doit être conservée.");
            clients.Save(old);
            Check(documents.GetById(draft.Id).Client.VatNumber == "FR99999999999",
                "Le brouillon sans numéro doit être complété.");

            old.VatNumber = "";
            clients.Save(old);
            Check(clients.Search("OLD").Single().VatNumber == "", "La TVA doit rester facultative.");
            Check(documents.GetById(draft.Id).Client.VatNumber == "FR99999999999",
                "Effacer la fiche ne doit pas effacer l'historique du document.");
            VerifyForm();
            VerifyClientCodes(clients, Open);
            LayoutRegression.Run(Open, documents, oldId);
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }

    private static void VerifyClientCodes(ClientRepository clients, Func<SqliteConnection> open)
    {
        const string validCode = "A1-._/@+ B234";
        Check(validCode.Length == 13, "Le code de test doit compter 13 caractères.");
        clients.Save(new Client { Code = validCode, Name = "Code valide" });
        Check(clients.Search(validCode).Single().Code == validCode, "Code mixte non conservé.");
        foreach (var invalidCode in new[] { "A1-._/@+ B2345", "   " })
        {
            var rejected = false;
            try { clients.Save(new Client { Code = invalidCode }); }
            catch (ArgumentException) { rejected = true; }
            Check(rejected, "Un nouveau code trop long ou vide doit être refusé.");
        }

        const string legacyCode = "ANCIEN-CODE-123456";
        using (var connection = open())
        using (var command = connection.CreateCommand())
        {
            command.CommandText = "INSERT INTO Clients (Code, Name) VALUES ($code, 'Ancien');";
            command.Parameters.AddWithValue("$code", legacyCode);
            command.ExecuteNonQuery();
        }
        var legacy = clients.Search(legacyCode).Single();
        using (var form = new ClientEditForm(legacy))
        {
            var layout = form.Controls.OfType<TableLayoutPanel>().Single();
            var codeField = (TextBox)layout.GetControlFromPosition(1, 0)!;
            Check(codeField.ReadOnly && codeField.Text == legacyCode, "Ancien code tronqué dans la fiche.");
            var save = typeof(ClientEditForm).GetMethod("Save", BindingFlags.Instance | BindingFlags.NonPublic)!;
            save.Invoke(form, null);
            Check(form.Client?.Code == legacyCode, "Ancien code non conservé à l'enregistrement.");
        }
        legacy.Name = "Modifié";
        clients.Save(legacy);
        Check(clients.Search(legacyCode).Single().Name == "Modifié", "Fiche existante non modifiable.");

        using var newForm = new ClientEditForm();
        var newLayout = newForm.Controls.OfType<TableLayoutPanel>().Single();
        var newCode = (TextBox)newLayout.GetControlFromPosition(1, 0)!;
        Check(newCode.MaxLength == 13 && !newCode.ReadOnly, "Limite du champ client incorrecte.");
    }

    private static void VerifyForm()
    {
        using var form = new ClientEditForm(new Client { Code = "FORM", VatNumber = "FR12345678901" });
        var layout = form.Controls.OfType<TableLayoutPanel>().Single();
        Check(layout.GetControlFromPosition(0, 5)?.Text == "SIRET"
            && layout.GetControlFromPosition(0, 6)?.Text == "N° TVA", "Champ TVA mal placé.");
        var field = (TextBox?)layout.GetControlFromPosition(1, 6)
            ?? throw new InvalidOperationException("Champ TVA introuvable.");
        Check(field.Text == "FR12345678901", "Champ TVA non chargé.");
        field.Text = "";
        var save = typeof(ClientEditForm).GetMethod("Save", BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("Enregistrement du formulaire introuvable.");
        save.Invoke(form, null);
        Check(form.Client is not null && form.Client.VatNumber == "", "La TVA vide doit être acceptée.");
    }

    private static T CreateRepository<T>(Func<SqliteConnection> open) where T : class =>
        (T)(Activator.CreateInstance(typeof(T), BindingFlags.Instance | BindingFlags.NonPublic,
            binder: null, args: [open], culture: null)
            ?? throw new InvalidOperationException("Repository de test introuvable."));

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
