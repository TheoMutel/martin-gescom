using System.Globalization;
using GestionMsDos.Domain;
using GestionMsDos.Services;
using Microsoft.Data.Sqlite;

namespace GestionMsDos.Data;

public sealed class CommercialDocumentRepository
{
    private const int FirstInvoiceNumber = 22975;
    private readonly Func<SqliteConnection> _openConnection;

    public CommercialDocumentRepository() : this(Database.OpenConnection) { }

    internal CommercialDocumentRepository(Func<SqliteConnection> openConnection) => _openConnection = openConnection;

    public List<CommercialDocumentSummary> Search(string search)
    {
        using var connection = _openConnection();
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT d.Id, d.DocumentType, d.Number, d.DocumentDate, d.ClientCode, d.ClientName,
                   CASE WHEN d.DocumentType = 'CreditNote' THEN -1 ELSE 1 END *
                       (COALESCE(SUM(ROUND(l.Quantity * l.UnitPriceHt, 2)), 0) + d.BillingFeeHt),
                   CASE WHEN d.DocumentType = 'CreditNote' THEN -1 ELSE 1 END *
                       (COALESCE(SUM(ROUND(ROUND(l.Quantity * l.UnitPriceHt, 2) * l.VatRate / 100, 2)), 0)
                        + ROUND(d.BillingFeeHt * d.FeeVatRate / 100, 2)),
                   d.IsValidated,
                   CASE WHEN d.DocumentType = 'DeliveryNote' AND EXISTS (
                       SELECT 1
                       FROM InvoiceDeliveryLinks link
                       JOIN Documents invoice ON invoice.Id = link.InvoiceDocumentId
                       WHERE link.DeliveryDocumentId = d.Id
                         AND invoice.IsValidated = 1
                   ) THEN 1 ELSE 0 END,
                   CASE WHEN d.DocumentType = 'DeliveryNote' AND EXISTS (
                       SELECT 1
                       FROM InvoiceDeliveryLinks link
                       JOIN Documents invoice ON invoice.Id = link.InvoiceDocumentId
                       WHERE link.DeliveryDocumentId = d.Id
                         AND invoice.IsValidated = 0
                   ) THEN 1 ELSE 0 END,
                   CASE WHEN d.DocumentType = 'Invoice' AND COALESCE(d.InvoiceFromDeliveryNotes, EXISTS (
                       SELECT 1
                       FROM InvoiceDeliveryLinks link
                       WHERE link.InvoiceDocumentId = d.Id
                   )) THEN 1 ELSE 0 END,
                   d.IsAccepted
            FROM Documents d
            LEFT JOIN DocumentLines l ON l.DocumentId = d.Id
            WHERE $search = ''
               OR d.Number LIKE $pattern
               OR d.ClientName LIKE $pattern
               OR d.ClientCode LIKE $pattern
               OR EXISTS (
                   SELECT 1
                   FROM DocumentLines familyLine
                   LEFT JOIN Articles article ON article.Code = familyLine.ArticleCode
                   WHERE familyLine.DocumentId = d.Id
                     AND COALESCE(NULLIF(familyLine.FamilyCode, ''), article.FamilyCode) LIKE $pattern
               )
            GROUP BY d.Id
            ORDER BY d.DocumentDate DESC, d.Id DESC;
            """;
        command.Parameters.AddWithValue("$search", search.Trim());
        command.Parameters.AddWithValue("$pattern", $"%{search.Trim()}%");

        using var reader = command.ExecuteReader();
        var documents = new List<CommercialDocumentSummary>();
        while (reader.Read())
        {
            documents.Add(new CommercialDocumentSummary
            {
                Id = reader.GetInt32(0),
                Type = ParseType(reader.GetString(1)),
                Number = reader.GetString(2),
                Date = ParseDate(reader.GetString(3)),
                ClientCode = reader.GetString(4),
                ClientName = reader.GetString(5),
                TotalHt = Convert.ToDecimal(reader.GetValue(6)),
                TotalVat = Convert.ToDecimal(reader.GetValue(7)),
                IsValidated = reader.GetInt64(8) != 0,
                IsInvoiced = reader.GetInt64(9) != 0,
                HasDraftInvoice = reader.GetInt64(10) != 0,
                IsInvoiceFromDeliveryNotes = reader.GetInt64(11) != 0,
                IsAccepted = reader.GetInt64(12) != 0
            });
        }

        return documents;
    }

    public CommercialDocument GetById(int id)
    {
        using var connection = _openConnection();
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT Id, DocumentType, Number, DocumentDate, ClientCode, ClientName,
                   ClientAddress, ClientPostalCode, ClientCity, ClientSiret,
                   ClientMobilePhone, ClientShowPrices, PaymentTerms, IsValidated,
                   BillingFeeHt, FeeVatRate, IsAccepted,
                   COALESCE((SELECT VatNumber FROM DocumentVatNumbers WHERE DocumentId = Documents.Id), ''),
                   CASE WHEN DocumentType = 'Invoice' THEN COALESCE(InvoiceFromDeliveryNotes,
                       EXISTS (SELECT 1 FROM InvoiceDeliveryLinks WHERE InvoiceDocumentId = Documents.Id))
                       ELSE 0 END
            FROM Documents
            WHERE Id = $id;
            """;
        command.Parameters.AddWithValue("$id", id);

        using var reader = command.ExecuteReader();
        if (!reader.Read())
        {
            throw new InvalidOperationException($"Le document {id} n'existe pas.");
        }

        var document = ReadDocument(reader);
        reader.Close();
        LoadLines(connection, null, document);
        LoadDeliveryNoteNumbers(connection, null, document);
        return document;
    }

    public int SaveDeliveryNote(CommercialDocument document)
    {
        if (document.Type != CommercialDocumentType.DeliveryNote)
        {
            throw new ArgumentException("Le document à enregistrer doit être un bon de livraison.", nameof(document));
        }

        return SaveDraftDocument(document);
    }

    public int SaveDraftDocument(CommercialDocument document)
    {
        if (document.Type is not (CommercialDocumentType.DeliveryNote
            or CommercialDocumentType.Invoice
            or CommercialDocumentType.Quote
            or CommercialDocumentType.CreditNote))
        {
            throw new ArgumentException("Type de document brouillon non pris en charge.", nameof(document));
        }

        ValidateDocument(document);
        using var connection = _openConnection();
        using var transaction = connection.BeginTransaction();
        var id = InsertDocument(connection, transaction, document);
        InsertLines(connection, transaction, id, document.Lines);
        transaction.Commit();
        return id;
    }

    public void CompleteCashSale(CommercialDocument document)
    {
        if (document.Type != CommercialDocumentType.Invoice || document.Id != 0 || document.IsValidated)
        {
            throw new ArgumentException("La vente comptant doit être une nouvelle facture.", nameof(document));
        }

        ValidateDocument(document);
        using var connection = _openConnection();
        using var transaction = connection.BeginTransaction();
        InsertDocument(connection, transaction, document);
        InsertLines(connection, transaction, document.Id, document.Lines);
        DeleteDocumentRecord(connection, transaction, document.Id);
        transaction.Commit();
        document.Number = string.Empty;
        document.IsValidated = true;
    }

    public void UpdateDraftDocument(CommercialDocument document, IReadOnlyDictionary<string, string>? deliveryNumberChanges = null,
        bool? invoiceFromDeliveryNotes = null)
    {
        if (document.Id <= 0 || document.IsValidated)
        {
            throw new ArgumentException("Seul un document brouillon existant peut être modifié.", nameof(document));
        }

        ValidateDocument(document);
        using var connection = _openConnection();
        using var transaction = connection.BeginTransaction();
        var current = LoadDocument(connection, transaction, document.Id);
        if (current.IsValidated || current.Type != document.Type)
        {
            throw new InvalidOperationException("Le document n'existe plus en brouillon ou son type ne correspond pas.");
        }
        if (invoiceFromDeliveryNotes.HasValue && current.Type != CommercialDocumentType.Invoice)
            throw new InvalidOperationException("Seule une facture brouillon peut changer de catégorie.");

        if (current.Type == CommercialDocumentType.Invoice && current.DeliveryNoteNumbers.Count > 0
            && !string.Equals(current.Client.Code, document.Client.Code, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("Le client d'une facture regroupant des bons de livraison ne peut pas être changé.");
        }

        using (var update = connection.CreateCommand())
        {
            update.Transaction = transaction;
            update.CommandText = """
                UPDATE Documents
                SET Number = $number,
                    DocumentDate = $date,
                    ClientCode = $clientCode,
                    ClientName = $clientName,
                    ClientAddress = $address,
                    ClientPostalCode = $postalCode,
                    ClientCity = $city,
                    ClientSiret = $siret,
                    ClientMobilePhone = $mobilePhone,
                    ClientShowPrices = $showPrices,
                    InvoiceFromDeliveryNotes = COALESCE($invoiceFromDeliveryNotes, InvoiceFromDeliveryNotes),
                    IsAccepted = 0
                WHERE Id = $id AND IsValidated = 0;
                """;
            update.Parameters.AddWithValue("$number", string.IsNullOrWhiteSpace(document.Number)
                ? current.Number
                : document.Number.Trim());
            update.Parameters.AddWithValue("$date", document.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
            update.Parameters.AddWithValue("$clientCode", document.Client.Code);
            update.Parameters.AddWithValue("$clientName", document.Client.Name);
            update.Parameters.AddWithValue("$address", document.Client.Address);
            update.Parameters.AddWithValue("$postalCode", document.Client.PostalCode);
            update.Parameters.AddWithValue("$city", document.Client.City);
            update.Parameters.AddWithValue("$siret", document.Client.Siret);
            update.Parameters.AddWithValue("$mobilePhone", document.Client.MobilePhone);
            update.Parameters.AddWithValue("$showPrices", document.Client.ShowPrices ? 1 : 0);
            update.Parameters.AddWithValue("$invoiceFromDeliveryNotes",
                invoiceFromDeliveryNotes is bool category ? (object)(category ? 1 : 0) : DBNull.Value);
            update.Parameters.AddWithValue("$id", document.Id);
            if (update.ExecuteNonQuery() != 1)
            {
                throw new InvalidOperationException("Le document n'existe plus en brouillon.");
            }
        }
        document.Number = string.IsNullOrWhiteSpace(document.Number) ? current.Number : document.Number.Trim();
        document.IsAccepted = false;
        SaveDocumentVatNumber(connection, transaction, document.Id, document.Client.VatNumber);

        if (deliveryNumberChanges is not null)
        {
            foreach (var (oldNumber, newNumber) in deliveryNumberChanges)
            {
                if (current.Type != CommercialDocumentType.Invoice
                    || string.IsNullOrWhiteSpace(newNumber)
                    || !current.DeliveryNoteNumbers.Contains(oldNumber))
                    throw new InvalidOperationException("La référence du bon de livraison est invalide.");
                using var updateLink = connection.CreateCommand();
                updateLink.Transaction = transaction;
                updateLink.CommandText = """
                    UPDATE InvoiceDeliveryLinks SET DeliveryNoteNumber = $newNumber
                    WHERE InvoiceDocumentId = $id AND DeliveryNoteNumber = $oldNumber;
                    """;
                updateLink.Parameters.AddWithValue("$newNumber", newNumber.Trim());
                updateLink.Parameters.AddWithValue("$oldNumber", oldNumber);
                updateLink.Parameters.AddWithValue("$id", document.Id);
                if (updateLink.ExecuteNonQuery() != 1)
                    throw new InvalidOperationException("Le bon de livraison n'est plus associé à cette facture.");
            }
        }

        using (var deleteLines = connection.CreateCommand())
        {
            deleteLines.Transaction = transaction;
            deleteLines.CommandText = "DELETE FROM DocumentLines WHERE DocumentId = $id;";
            deleteLines.Parameters.AddWithValue("$id", document.Id);
            deleteLines.ExecuteNonQuery();
        }

        InsertLines(connection, transaction, document.Id, document.Lines);
        transaction.Commit();
    }

    public void UpdateDraftDocumentNumber(int documentId, string suffix)
    {
        if (documentId <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(documentId));
        }
        if (string.IsNullOrWhiteSpace(suffix)
            || suffix.Length > 20
            || !suffix.All(character => char.IsAsciiLetterOrDigit(character))
            || !suffix.Any(char.IsAsciiDigit)
            || !suffix.Any(char.IsAsciiLetter))
        {
            throw new ArgumentException("Le suffixe doit contenir des lettres et des chiffres uniquement.", nameof(suffix));
        }

        using var connection = _openConnection();
        using var transaction = connection.BeginTransaction();
        using var currentCommand = connection.CreateCommand();
        currentCommand.Transaction = transaction;
        currentCommand.CommandText = """
            SELECT Number
            FROM Documents
            WHERE Id = $id AND IsValidated = 0;
            """;
        currentCommand.Parameters.AddWithValue("$id", documentId);
        var currentNumber = currentCommand.ExecuteScalar()?.ToString();
        if (string.IsNullOrEmpty(currentNumber))
        {
            throw new InvalidOperationException("Le document n'existe plus en brouillon.");
        }

        var separatorIndex = currentNumber.LastIndexOf('-');
        if (separatorIndex < 0)
        {
            throw new InvalidOperationException("Le numéro de brouillon n'a pas le format attendu.");
        }
        var newNumber = $"{currentNumber[..(separatorIndex + 1)]}{suffix}";

        using var update = connection.CreateCommand();
        update.Transaction = transaction;
        update.CommandText = """
            UPDATE Documents
            SET Number = $number
            WHERE Id = $id AND IsValidated = 0;
            """;
        update.Parameters.AddWithValue("$number", newNumber);
        update.Parameters.AddWithValue("$id", documentId);
        if (update.ExecuteNonQuery() != 1)
        {
            throw new InvalidOperationException("Le document n'existe plus en brouillon.");
        }
        transaction.Commit();
    }

    public int AddDeliveryNotesToDraftInvoice(IReadOnlyCollection<int> deliveryNoteIds)
    {
        var ids = deliveryNoteIds.Distinct().ToList();
        if (ids.Count == 0 || ids.Any(id => id <= 0))
        {
            throw new ArgumentException("Sélectionnez au moins un bon de livraison valide.", nameof(deliveryNoteIds));
        }

        using var connection = _openConnection();
        using var transaction = connection.BeginTransaction();
        var deliveries = ids.Select(id => LoadDocument(connection, transaction, id)).ToList();
        if (deliveries.Any(delivery => delivery.Type != CommercialDocumentType.DeliveryNote))
        {
            throw new InvalidOperationException("Seuls les bons de livraison peuvent être regroupés.");
        }

        foreach (var delivery in deliveries)
        {
            ValidateDocument(delivery);
        }

        if (deliveries.Select(delivery => delivery.Client.Code)
                .Distinct(StringComparer.OrdinalIgnoreCase).Count() != 1)
        {
            throw new InvalidOperationException("Tous les bons sélectionnés doivent appartenir au même client.");
        }

        var invoice = CreateDraftInvoice(connection, transaction, deliveries[0].Client);
        foreach (var delivery in deliveries)
        {
            var displayedNumber = CommercialDocumentTitleFormatter.GetDraftDocumentNumber(delivery);
            AddDeliveryToInvoice(connection, transaction, invoice, delivery, displayedNumber);
            DeleteDeliveryNote(connection, transaction, delivery, displayedNumber);
        }

        transaction.Commit();
        return invoice.Id;
    }

    public string ValidateDocument(int documentId)
    {
        using var connection = _openConnection();
        using var transaction = connection.BeginTransaction();
        var document = LoadDocument(connection, transaction, documentId);
        if (document.Type == CommercialDocumentType.Quote)
        {
            throw new InvalidOperationException("Un devis peut être accepté, mais ne peut pas être validé définitivement.");
        }
        ValidateDocument(document);
        if (document.IsValidated)
        {
            throw new InvalidOperationException("Ce document est déjà validé et verrouillé.");
        }

        var deliveryNumber = document.Type == CommercialDocumentType.DeliveryNote
            ? CommercialDocumentTitleFormatter.GetDraftDocumentNumber(document) : null;
        FinalizeDocument(connection, transaction, document, isValidated: true);
        if (document.Type == CommercialDocumentType.DeliveryNote)
        {
            var invoice = CreateDraftInvoice(connection, transaction, document.Client);
            AddDeliveryToInvoice(connection, transaction, invoice, document, deliveryNumber!);
            DeleteDeliveryNote(connection, transaction, document, deliveryNumber!);
        }
        transaction.Commit();
        return deliveryNumber ?? document.Number;
    }

    public void AcceptQuote(int documentId)
    {
        using var connection = _openConnection();
        using var command = connection.CreateCommand();
        command.CommandText = """
            UPDATE Documents
            SET IsAccepted = 1
            WHERE Id = $id AND DocumentType = 'Quote' AND IsValidated = 0;
            """;
        command.Parameters.AddWithValue("$id", documentId);
        if (command.ExecuteNonQuery() != 1)
        {
            throw new InvalidOperationException("Le devis n'existe plus ou n'est plus modifiable.");
        }
    }

    public CommercialDocumentType ConvertQuote(int documentId, CommercialDocumentType targetType)
    {
        if (targetType is not (CommercialDocumentType.Invoice or CommercialDocumentType.DeliveryNote))
        {
            throw new ArgumentOutOfRangeException(nameof(targetType), "Un devis peut être transformé en facture ou en bon de livraison.");
        }

        using var connection = _openConnection();
        using var transaction = connection.BeginTransaction();
        var quote = LoadDocument(connection, transaction, documentId);
        if (quote.Type != CommercialDocumentType.Quote || quote.IsValidated)
        {
            throw new InvalidOperationException("Seul un devis modifiable peut être transformé.");
        }

        using var update = connection.CreateCommand();
        update.Transaction = transaction;
        update.CommandText = """
            UPDATE Documents
            SET DocumentType = $type,
                Number = $number,
                IsAccepted = 0
            WHERE Id = $id AND DocumentType = 'Quote' AND IsValidated = 0;
            """;
        update.Parameters.AddWithValue("$type", targetType.ToString());
        update.Parameters.AddWithValue("$number", $"BROUILLON-{GetPrefix(targetType)}-{quote.Id:D6}");
        update.Parameters.AddWithValue("$id", documentId);
        if (update.ExecuteNonQuery() != 1)
        {
            throw new InvalidOperationException("Le devis n'existe plus ou a déjà été transformé.");
        }

        transaction.Commit();
        return targetType;
    }

    public void DeleteDocument(int documentId)
    {
        using var connection = _openConnection();
        using var transaction = connection.BeginTransaction();
        var document = LoadDocument(connection, transaction, documentId);
        if (document.Type is not (CommercialDocumentType.Invoice or CommercialDocumentType.DeliveryNote or CommercialDocumentType.Quote))
        {
            throw new InvalidOperationException("Seules les factures, les bons de livraison et les devis peuvent être supprimés depuis cette liste.");
        }

        if (document.Type == CommercialDocumentType.DeliveryNote)
        {
            using var linkedDelivery = connection.CreateCommand();
            linkedDelivery.Transaction = transaction;
            linkedDelivery.CommandText = """
                SELECT EXISTS (
                    SELECT 1 FROM InvoiceDeliveryLinks WHERE DeliveryDocumentId = $id
                );
                """;
            linkedDelivery.Parameters.AddWithValue("$id", documentId);
            if (Convert.ToInt64(linkedDelivery.ExecuteScalar()) != 0)
            {
                throw new InvalidOperationException("Ce bon de livraison est lié à une facture. Supprimez d'abord la facture associée.");
            }
        }

        DeleteDocumentRecord(connection, transaction, documentId);
        transaction.Commit();
    }

    private static CommercialDocument LoadDocument(
        SqliteConnection connection,
        SqliteTransaction transaction,
        int id)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            SELECT Id, DocumentType, Number, DocumentDate, ClientCode, ClientName,
                   ClientAddress, ClientPostalCode, ClientCity, ClientSiret,
                   ClientMobilePhone, ClientShowPrices, PaymentTerms, IsValidated,
                   BillingFeeHt, FeeVatRate, IsAccepted,
                   COALESCE((SELECT VatNumber FROM DocumentVatNumbers WHERE DocumentId = Documents.Id), ''),
                   CASE WHEN DocumentType = 'Invoice' THEN COALESCE(InvoiceFromDeliveryNotes,
                       EXISTS (SELECT 1 FROM InvoiceDeliveryLinks WHERE InvoiceDocumentId = Documents.Id))
                       ELSE 0 END
            FROM Documents
            WHERE Id = $id;
            """;
        command.Parameters.AddWithValue("$id", id);
        using var reader = command.ExecuteReader();
        if (!reader.Read())
        {
            throw new InvalidOperationException($"Le document {id} n'existe pas.");
        }

        var document = ReadDocument(reader);
        reader.Close();
        LoadLines(connection, transaction, document);
        LoadDeliveryNoteNumbers(connection, transaction, document);
        return document;
    }

    private static void LoadLines(
        SqliteConnection connection,
        SqliteTransaction? transaction,
        CommercialDocument document)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            SELECT ArticleCode, FamilyCode, Designation, Quantity, UnitPriceHt, VatRate, DeliveryNoteNumber
            FROM DocumentLines
            WHERE DocumentId = $id
            ORDER BY Position;
            """;
        command.Parameters.AddWithValue("$id", document.Id);
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            document.Lines.Add(new CommercialDocumentLine
            {
                ArticleCode = reader.GetString(0),
                FamilyCode = reader.GetString(1),
                Designation = reader.GetString(2),
                Quantity = reader.IsDBNull(3) ? null : Convert.ToDecimal(reader.GetValue(3)),
                UnitPriceHt = reader.IsDBNull(4) ? null : Convert.ToDecimal(reader.GetValue(4)),
                VatRate = reader.IsDBNull(5) ? null : Convert.ToDecimal(reader.GetValue(5)),
                DeliveryNoteNumber = reader.GetString(6)
            });
        }
    }

    private static void LoadDeliveryNoteNumbers(
        SqliteConnection connection,
        SqliteTransaction? transaction,
        CommercialDocument document)
    {
        if (document.Type != CommercialDocumentType.Invoice)
        {
            return;
        }

        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            SELECT COALESCE(NULLIF(link.DeliveryNoteNumber, ''), delivery.Number)
            FROM InvoiceDeliveryLinks link
            LEFT JOIN Documents delivery ON delivery.Id = link.DeliveryDocumentId
            WHERE link.InvoiceDocumentId = $id
            ORDER BY COALESCE(delivery.DocumentDate, ''), link.DeliveryNoteNumber;
            """;
        command.Parameters.AddWithValue("$id", document.Id);
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            document.DeliveryNoteNumbers.Add(reader.GetString(0));
        }
    }

    private static int InsertDocument(
        SqliteConnection connection,
        SqliteTransaction transaction,
        CommercialDocument document)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            INSERT INTO Documents
                (DocumentType, Number, DocumentDate, ClientCode, ClientName,
                 ClientAddress, ClientPostalCode, ClientCity, ClientSiret,
                 ClientMobilePhone, ClientShowPrices, PaymentTerms, IsValidated,
                 BillingFeeHt, FeeVatRate, IsAccepted)
            VALUES
                ($type, $number, $date, $clientCode, $clientName, $address,
                 $postalCode, $city, $siret, $mobilePhone, $showPrices,
                 $paymentTerms, 0, $billingFee, $feeVatRate, 0);
            """;
        command.Parameters.AddWithValue("$type", document.Type.ToString());
        command.Parameters.AddWithValue("$number", $"TEMP-{Guid.NewGuid():N}");
        command.Parameters.AddWithValue("$date", document.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        command.Parameters.AddWithValue("$clientCode", document.Client.Code);
        command.Parameters.AddWithValue("$clientName", document.Client.Name);
        command.Parameters.AddWithValue("$address", document.Client.Address);
        command.Parameters.AddWithValue("$postalCode", document.Client.PostalCode);
        command.Parameters.AddWithValue("$city", document.Client.City);
        command.Parameters.AddWithValue("$siret", document.Client.Siret);
        command.Parameters.AddWithValue("$mobilePhone", document.Client.MobilePhone);
        command.Parameters.AddWithValue("$showPrices", document.Client.ShowPrices ? 1 : 0);
        command.Parameters.AddWithValue("$paymentTerms", document.PaymentTerms);
        command.Parameters.AddWithValue("$billingFee", document.BillingFeeHt);
        command.Parameters.AddWithValue("$feeVatRate", document.FeeVatRate);
        command.ExecuteNonQuery();

        using var idCommand = connection.CreateCommand();
        idCommand.Transaction = transaction;
        idCommand.CommandText = "SELECT last_insert_rowid();";
        document.Id = Convert.ToInt32(idCommand.ExecuteScalar());
        document.Number = string.IsNullOrWhiteSpace(document.Number)
            ? $"BROUILLON-{GetPrefix(document.Type)}-{document.Id:D6}"
            : document.Number.Trim();
        using var numberCommand = connection.CreateCommand();
        numberCommand.Transaction = transaction;
        numberCommand.CommandText = "UPDATE Documents SET Number = $number WHERE Id = $id;";
        numberCommand.Parameters.AddWithValue("$number", document.Number);
        numberCommand.Parameters.AddWithValue("$id", document.Id);
        numberCommand.ExecuteNonQuery();
        SaveDocumentVatNumber(connection, transaction, document.Id, document.Client.VatNumber);
        return document.Id;
    }

    private static void SaveDocumentVatNumber(
        SqliteConnection connection, SqliteTransaction transaction, int documentId, string vatNumber)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        if (string.IsNullOrWhiteSpace(vatNumber))
        {
            command.CommandText = "DELETE FROM DocumentVatNumbers WHERE DocumentId = $id;";
        }
        else
        {
            command.CommandText = """
                INSERT INTO DocumentVatNumbers (DocumentId, VatNumber) VALUES ($id, $vatNumber)
                ON CONFLICT(DocumentId) DO UPDATE SET VatNumber = excluded.VatNumber;
                """;
            command.Parameters.AddWithValue("$vatNumber", vatNumber.Trim());
        }
        command.Parameters.AddWithValue("$id", documentId);
        command.ExecuteNonQuery();
    }

    private static void InsertLines(
        SqliteConnection connection,
        SqliteTransaction transaction,
        int documentId,
        IReadOnlyList<CommercialDocumentLine> lines,
        int startingPosition = 0)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            INSERT INTO DocumentLines
                (DocumentId, Position, ArticleCode, FamilyCode, Designation, Quantity, UnitPriceHt, VatRate, DeliveryNoteNumber)
            VALUES
                ($documentId, $position, $articleCode, $familyCode, $designation, $quantity, $unitPrice, $vatRate, $deliveryNumber);
            """;
        command.Parameters.AddWithValue("$documentId", documentId);
        var positionParameter = command.Parameters.Add("$position", SqliteType.Integer);
        var codeParameter = command.Parameters.Add("$articleCode", SqliteType.Text);
        var familyParameter = command.Parameters.Add("$familyCode", SqliteType.Text);
        var designationParameter = command.Parameters.Add("$designation", SqliteType.Text);
        var quantityParameter = command.Parameters.Add("$quantity", SqliteType.Real);
        var priceParameter = command.Parameters.Add("$unitPrice", SqliteType.Real);
        var vatParameter = command.Parameters.Add("$vatRate", SqliteType.Real);
        var deliveryParameter = command.Parameters.Add("$deliveryNumber", SqliteType.Text);

        for (var position = 0; position < lines.Count; position++)
        {
            var line = lines[position];
            positionParameter.Value = startingPosition + position;
            codeParameter.Value = line.ArticleCode;
            familyParameter.Value = line.FamilyCode;
            designationParameter.Value = line.Designation;
            quantityParameter.Value = line.Quantity ?? (object)DBNull.Value;
            priceParameter.Value = line.UnitPriceHt ?? (object)DBNull.Value;
            vatParameter.Value = line.VatRate ?? (object)DBNull.Value;
            deliveryParameter.Value = line.DeliveryNoteNumber;
            command.ExecuteNonQuery();
        }
    }

    private static CommercialDocument CreateDraftInvoice(
        SqliteConnection connection,
        SqliteTransaction transaction,
        Client client)
    {
        using (var findExisting = connection.CreateCommand())
        {
            findExisting.Transaction = transaction;
            findExisting.CommandText = """
                SELECT invoice.Id
                FROM Documents invoice
                WHERE invoice.DocumentType = 'Invoice'
                  AND invoice.IsValidated = 0
                  AND invoice.ClientCode = $clientCode COLLATE NOCASE
                  AND COALESCE(invoice.InvoiceFromDeliveryNotes, EXISTS (
                      SELECT 1
                      FROM InvoiceDeliveryLinks link
                      WHERE link.InvoiceDocumentId = invoice.Id
                  )) = 1
                ORDER BY invoice.Id DESC
                LIMIT 1;
                """;
            findExisting.Parameters.AddWithValue("$clientCode", client.Code);
            if (findExisting.ExecuteScalar() is long existingInvoiceId)
            {
                return LoadDocument(connection, transaction, checked((int)existingInvoiceId));
            }
        }

        var invoice = new CommercialDocument
        {
            Type = CommercialDocumentType.Invoice,
            Date = DateTime.Today,
            Client = client,
            IsValidated = false
        };
        InsertDocument(connection, transaction, invoice);
        return invoice;
    }

    private static void AddDeliveryToInvoice(
        SqliteConnection connection,
        SqliteTransaction transaction,
        CommercialDocument invoice,
        CommercialDocument delivery,
        string deliveryNumber)
    {
        using (var existingLink = connection.CreateCommand())
        {
            existingLink.Transaction = transaction;
            existingLink.CommandText = """
                SELECT InvoiceDocumentId
                FROM InvoiceDeliveryLinks
                WHERE DeliveryDocumentId = $deliveryId;
                """;
            existingLink.Parameters.AddWithValue("$deliveryId", delivery.Id);
            if (existingLink.ExecuteScalar() is long existingInvoiceId)
            {
                if (checked((int)existingInvoiceId) == invoice.Id)
                {
                    return;
                }
                throw new InvalidOperationException(
                    $"Le bon de livraison {delivery.Number} est déjà rattaché à une autre facture.");
            }
        }

        using (var positionCommand = connection.CreateCommand())
        {
            positionCommand.Transaction = transaction;
            positionCommand.CommandText = """
                SELECT COALESCE(MAX(Position) + 1, 0)
                FROM DocumentLines
                WHERE DocumentId = $invoiceId;
                """;
            positionCommand.Parameters.AddWithValue("$invoiceId", invoice.Id);
            var position = Convert.ToInt32(positionCommand.ExecuteScalar());
            foreach (var line in delivery.Lines)
            {
                line.DeliveryNoteNumber = deliveryNumber;
            }
            InsertLines(connection, transaction, invoice.Id, delivery.Lines, position);
        }

        using var linkCommand = connection.CreateCommand();
        linkCommand.Transaction = transaction;
        linkCommand.CommandText = """
            INSERT INTO InvoiceDeliveryLinks
                (InvoiceDocumentId, DeliveryDocumentId, DeliveryNoteNumber)
            VALUES ($invoiceId, $deliveryId, $deliveryNumber);
            """;
        linkCommand.Parameters.AddWithValue("$invoiceId", invoice.Id);
        linkCommand.Parameters.AddWithValue("$deliveryId", delivery.Id);
        linkCommand.Parameters.AddWithValue("$deliveryNumber", deliveryNumber);
        linkCommand.ExecuteNonQuery();
    }

    private static void DeleteDeliveryNote(
        SqliteConnection connection,
        SqliteTransaction transaction,
        CommercialDocument delivery,
        string deliveryNumber)
    {
        using (var preserveNumber = connection.CreateCommand())
        {
            preserveNumber.Transaction = transaction;
            preserveNumber.CommandText = """
                UPDATE InvoiceDeliveryLinks
                SET DeliveryNoteNumber = $number
                WHERE DeliveryDocumentId = $id;
                """;
            preserveNumber.Parameters.AddWithValue("$number", deliveryNumber);
            preserveNumber.Parameters.AddWithValue("$id", delivery.Id);
            if (preserveNumber.ExecuteNonQuery() != 1)
            {
                throw new InvalidOperationException(
                    $"Le bon de livraison {delivery.Number} n'est pas rattaché à sa facture brouillon.");
            }
        }

        DeleteDocumentRecord(connection, transaction, delivery.Id);
    }

    private static void DeleteDocumentRecord(
        SqliteConnection connection,
        SqliteTransaction transaction,
        int documentId)
    {
        using (var authorize = connection.CreateCommand())
        {
            authorize.Transaction = transaction;
            authorize.CommandText = "INSERT INTO DocumentDeletionRequests (DocumentId) VALUES ($id);";
            authorize.Parameters.AddWithValue("$id", documentId);
            authorize.ExecuteNonQuery();
        }

        using (var delete = connection.CreateCommand())
        {
            delete.Transaction = transaction;
            delete.CommandText = "DELETE FROM Documents WHERE Id = $id;";
            delete.Parameters.AddWithValue("$id", documentId);
            if (delete.ExecuteNonQuery() != 1)
            {
                throw new InvalidOperationException("Le document n'existe plus.");
            }
        }

        using var revoke = connection.CreateCommand();
        revoke.Transaction = transaction;
        revoke.CommandText = "DELETE FROM DocumentDeletionRequests WHERE DocumentId = $id;";
        revoke.Parameters.AddWithValue("$id", documentId);
        revoke.ExecuteNonQuery();
    }

    private static void FinalizeDocument(
        SqliteConnection connection,
        SqliteTransaction transaction,
        CommercialDocument document,
        bool isValidated)
    {
        var validationDate = DateTime.Today;
        var number = document.Type == CommercialDocumentType.DeliveryNote
            ? document.Number
            : AssignNextNumber(connection, transaction, document.Type, validationDate.Year);
        if (document.Type == CommercialDocumentType.Invoice)
        {
            var duplicateIds = new List<int>();
            using (var duplicates = connection.CreateCommand())
            {
                duplicates.Transaction = transaction;
                duplicates.CommandText = """
                    SELECT Id FROM Documents
                    WHERE DocumentType = 'Invoice' AND IsValidated = 1 AND Number = $number AND Id <> $id;
                    """;
                duplicates.Parameters.AddWithValue("$number", number);
                duplicates.Parameters.AddWithValue("$id", document.Id);
                using var reader = duplicates.ExecuteReader();
                while (reader.Read())
                    duplicateIds.Add(reader.GetInt32(0));
            }

            foreach (var duplicateId in duplicateIds)
                DeleteDocumentRecord(connection, transaction, duplicateId);
        }

        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            UPDATE Documents
            SET Number = $number, DocumentDate = $date, IsValidated = $isValidated
            WHERE Id = $id AND IsValidated = 0;
            """;
        command.Parameters.AddWithValue("$number", number);
        command.Parameters.AddWithValue("$date",
            validationDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        command.Parameters.AddWithValue("$isValidated", isValidated ? 1 : 0);
        command.Parameters.AddWithValue("$id", document.Id);
        if (command.ExecuteNonQuery() != 1)
        {
            throw new InvalidOperationException("Le document n'existe pas ou a déjà été validé.");
        }

        document.Number = number;
        document.Date = validationDate;
        document.IsValidated = isValidated;
    }

    private static string AssignNextNumber(
        SqliteConnection connection,
        SqliteTransaction transaction,
        CommercialDocumentType type,
        int year)
    {
        if (type == CommercialDocumentType.Invoice)
        {
            var nextInvoiceNumber = GetNextInvoiceNumber(connection, transaction);
            using var invoiceSequence = connection.CreateCommand();
            invoiceSequence.Transaction = transaction;
            invoiceSequence.CommandText = """
                INSERT INTO DocumentSequences (DocumentType, CalendarYear, LastNumber)
                VALUES ($type, -1, $lastNumber)
                ON CONFLICT(DocumentType, CalendarYear)
                DO UPDATE SET LastNumber = excluded.LastNumber;
                """;
            invoiceSequence.Parameters.AddWithValue("$type", type.ToString());
            invoiceSequence.Parameters.AddWithValue("$lastNumber", nextInvoiceNumber);
            invoiceSequence.ExecuteNonQuery();
            return $"{GetPrefix(type)}-{nextInvoiceNumber:D5}";
        }

        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            INSERT INTO DocumentSequences (DocumentType, CalendarYear, LastNumber)
            VALUES ($type, $year, 1)
            ON CONFLICT(DocumentType, CalendarYear)
            DO UPDATE SET LastNumber = LastNumber + 1;
            """;
        command.Parameters.AddWithValue("$type", type.ToString());
        command.Parameters.AddWithValue("$year", year);
        command.ExecuteNonQuery();
        var next = GetHighestSequenceNumber(connection, transaction, type, year);
        return $"{GetPrefix(type)}-{year}-{next:D5}";
    }

    private static int GetNextInvoiceNumber(
        SqliteConnection connection,
        SqliteTransaction? transaction)
    {
        return Math.Max(FirstInvoiceNumber - 1,
            GetHighestSequenceNumber(connection, transaction, CommercialDocumentType.Invoice, -1)) + 1;
    }

    private static int GetNextNumber(
        SqliteConnection connection,
        SqliteTransaction? transaction,
        CommercialDocumentType type,
        int year)
    {
        return Math.Max(
            GetHighestSequenceNumber(connection, transaction, type, year),
            GetHighestUsedNumber(connection, transaction, type, year)) + 1;
    }

    private static int GetHighestSequenceNumber(
        SqliteConnection connection,
        SqliteTransaction? transaction,
        CommercialDocumentType type,
        int year)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            SELECT COALESCE(LastNumber, 0)
            FROM DocumentSequences
            WHERE DocumentType = $type AND CalendarYear = $year;
            """;
        command.Parameters.AddWithValue("$type", type.ToString());
        command.Parameters.AddWithValue("$year", year);
        var value = command.ExecuteScalar();
        return value is null ? 0 : Convert.ToInt32(value);
    }

    private static int GetHighestUsedNumber(
        SqliteConnection connection,
        SqliteTransaction? transaction,
        CommercialDocumentType type,
        int year)
    {
        var prefix = $"{GetPrefix(type)}-{year}-";
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            SELECT COALESCE(MAX(CAST(substr(Number, $suffixStart) AS INTEGER)), 0)
            FROM Documents
            WHERE DocumentType = $type
              AND IsValidated = 1
              AND Number LIKE $prefix;
            """;
        command.Parameters.AddWithValue("$suffixStart", prefix.Length + 1);
        command.Parameters.AddWithValue("$type", type.ToString());
        command.Parameters.AddWithValue("$prefix", $"{prefix}%");
        return Convert.ToInt32(command.ExecuteScalar());
    }

    private static CommercialDocument ReadDocument(SqliteDataReader reader)
    {
        return new CommercialDocument
        {
            Id = reader.GetInt32(0),
            Type = ParseType(reader.GetString(1)),
            Number = reader.GetString(2),
            Date = ParseDate(reader.GetString(3)),
            Client = new Client
            {
                Code = reader.GetString(4),
                Name = reader.GetString(5),
                Address = reader.GetString(6),
                PostalCode = reader.GetString(7),
                City = reader.GetString(8),
                Siret = reader.GetString(9),
                VatNumber = reader.GetString(17),
                MobilePhone = reader.GetString(10),
                ShowPrices = reader.GetInt64(11) != 0
            },
            PaymentTerms = reader.GetString(12),
            IsValidated = reader.GetInt64(13) != 0,
            BillingFeeHt = Convert.ToDecimal(reader.GetValue(14)),
            FeeVatRate = Convert.ToDecimal(reader.GetValue(15)),
            IsAccepted = reader.GetInt64(16) != 0,
            IsInvoiceFromDeliveryNotes = reader.GetInt64(18) != 0
        };
    }

    private static void ValidateDocument(CommercialDocument document)
    {
        ValidateLines(document.Lines);
        if (document.BillingFeeHt < 0 || document.FeeVatRate is < 0 or > 100)
        {
            throw new ArgumentException("Les frais et le taux de TVA doivent être positifs et valides.", nameof(document));
        }
    }

    private static void ValidateLines(IEnumerable<CommercialDocumentLine> lines)
    {
        var list = lines.ToList();
        if (list.Count == 0)
        {
            throw new ArgumentException("Un document doit contenir au moins une ligne.", nameof(lines));
        }
        if (list.Any(line =>
                string.IsNullOrWhiteSpace(line.Designation)
                || line.Quantity is 0
                || line.UnitPriceHt is < 0
                || line.VatRate is < 0 or > 100
                || line.Quantity is decimal quantity
                    && quantity != decimal.Round(quantity, 3, MidpointRounding.ToZero)))
        {
            throw new ArgumentException("Les lignes doivent avoir une désignation et, si elles sont renseignées, des quantités, montants et taux de TVA valides.", nameof(lines));
        }
    }

    private static CommercialDocumentType ParseType(string value)
    {
        return Enum.Parse<CommercialDocumentType>(value, ignoreCase: false);
    }

    private static DateTime ParseDate(string value)
    {
        return DateTime.ParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture);
    }

    private static string GetPrefix(CommercialDocumentType type)
    {
        return type switch
        {
            CommercialDocumentType.Invoice => "FA",
            CommercialDocumentType.CreditNote => "AV",
            CommercialDocumentType.Quote => "DV",
            _ => "BL"
        };
    }
}
