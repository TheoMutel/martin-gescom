using System.Globalization;
using GestionMsDos.Domain;
using Microsoft.Data.Sqlite;

namespace GestionMsDos.Data;

public sealed class CommercialDocumentRepository
{
    public List<CommercialDocumentSummary> Search(string search)
    {
        using var connection = Database.OpenConnection();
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
                   CASE WHEN d.DocumentType = 'Invoice' AND EXISTS (
                       SELECT 1
                       FROM InvoiceDeliveryLinks link
                       WHERE link.InvoiceDocumentId = d.Id
                   ) THEN 1 ELSE 0 END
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
                IsInvoiceFromDeliveryNotes = reader.GetInt64(11) != 0
            });
        }

        return documents;
    }

    public CommercialDocument GetById(int id)
    {
        using var connection = Database.OpenConnection();
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT Id, DocumentType, Number, DocumentDate, ClientCode, ClientName,
                   ClientAddress, ClientPostalCode, ClientCity, ClientSiret,
                   ClientMobilePhone, ClientShowPrices, PaymentTerms, IsValidated,
                   BillingFeeHt, FeeVatRate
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
        using var connection = Database.OpenConnection();
        using var transaction = connection.BeginTransaction();
        var id = InsertDocument(connection, transaction, document);
        InsertLines(connection, transaction, id, document.Lines);
        transaction.Commit();
        return id;
    }

    public void UpdateDraftDocument(CommercialDocument document)
    {
        if (document.Id <= 0 || document.IsValidated)
        {
            throw new ArgumentException("Seul un document brouillon existant peut être modifié.", nameof(document));
        }

        ValidateDocument(document);
        using var connection = Database.OpenConnection();
        using var transaction = connection.BeginTransaction();
        var current = LoadDocument(connection, transaction, document.Id);
        if (current.IsValidated || current.Type != document.Type)
        {
            throw new InvalidOperationException("Le document n'existe plus en brouillon ou son type ne correspond pas.");
        }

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
                    ClientShowPrices = $showPrices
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
            update.Parameters.AddWithValue("$id", document.Id);
            if (update.ExecuteNonQuery() != 1)
            {
                throw new InvalidOperationException("Le document n'existe plus en brouillon.");
            }
        }
        document.Number = string.IsNullOrWhiteSpace(document.Number) ? current.Number : document.Number.Trim();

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
        if (string.IsNullOrWhiteSpace(suffix) || suffix.Length > 20 || suffix.Any(character => !char.IsAsciiDigit(character)))
        {
            throw new ArgumentException("Le suffixe du numéro doit contenir uniquement des chiffres.", nameof(suffix));
        }

        using var connection = Database.OpenConnection();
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

        using var connection = Database.OpenConnection();
        using var transaction = connection.BeginTransaction();
        var deliveries = ids.Select(id => LoadDocument(connection, transaction, id)).ToList();
        if (deliveries.Any(delivery =>
                delivery.Type != CommercialDocumentType.DeliveryNote || !delivery.IsValidated))
        {
            throw new InvalidOperationException("Seuls les bons de livraison validés peuvent être ajoutés à une facture.");
        }

        if (deliveries.Select(delivery => delivery.Client.Code)
                .Distinct(StringComparer.OrdinalIgnoreCase).Count() != 1)
        {
            throw new InvalidOperationException("Tous les bons sélectionnés doivent appartenir au même client.");
        }

        var invoice = GetOrCreateDraftInvoice(connection, transaction, deliveries[0]);
        foreach (var delivery in deliveries)
        {
            AddDeliveryToInvoice(connection, transaction, invoice, delivery);
        }

        transaction.Commit();
        return invoice.Id;
    }

    public string ValidateDocument(int documentId)
    {
        using var connection = Database.OpenConnection();
        using var transaction = connection.BeginTransaction();
        var document = LoadDocument(connection, transaction, documentId);
        ValidateDocument(document);
        if (document.IsValidated)
        {
            throw new InvalidOperationException("Ce document est déjà validé et verrouillé.");
        }

        FinalizeDocument(connection, transaction, document, isValidated: true);
        if (document.Type == CommercialDocumentType.DeliveryNote)
        {
            AddDeliveryToDraftInvoice(connection, transaction, document);
        }
        transaction.Commit();
        return document.Number;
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
                   BillingFeeHt, FeeVatRate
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
            SELECT ArticleCode, FamilyCode, Designation, Quantity, UnitPriceHt, VatRate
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
                Quantity = Convert.ToDecimal(reader.GetValue(3)),
                UnitPriceHt = Convert.ToDecimal(reader.GetValue(4)),
                VatRate = Convert.ToDecimal(reader.GetValue(5))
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
            SELECT delivery.Number
            FROM InvoiceDeliveryLinks link
            JOIN Documents delivery ON delivery.Id = link.DeliveryDocumentId
            WHERE link.InvoiceDocumentId = $id
            ORDER BY delivery.DocumentDate, delivery.Id;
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
                 BillingFeeHt, FeeVatRate)
            VALUES
                ($type, $number, $date, $clientCode, $clientName, $address,
                 $postalCode, $city, $siret, $mobilePhone, $showPrices,
                 $paymentTerms, 0, $billingFee, $feeVatRate);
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
        return document.Id;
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
                (DocumentId, Position, ArticleCode, FamilyCode, Designation, Quantity, UnitPriceHt, VatRate)
            VALUES
                ($documentId, $position, $articleCode, $familyCode, $designation, $quantity, $unitPrice, $vatRate);
            """;
        command.Parameters.AddWithValue("$documentId", documentId);
        var positionParameter = command.Parameters.Add("$position", SqliteType.Integer);
        var codeParameter = command.Parameters.Add("$articleCode", SqliteType.Text);
        var familyParameter = command.Parameters.Add("$familyCode", SqliteType.Text);
        var designationParameter = command.Parameters.Add("$designation", SqliteType.Text);
        var quantityParameter = command.Parameters.Add("$quantity", SqliteType.Real);
        var priceParameter = command.Parameters.Add("$unitPrice", SqliteType.Real);
        var vatParameter = command.Parameters.Add("$vatRate", SqliteType.Real);

        for (var position = 0; position < lines.Count; position++)
        {
            var line = lines[position];
            positionParameter.Value = startingPosition + position;
            codeParameter.Value = line.ArticleCode;
            familyParameter.Value = line.FamilyCode;
            designationParameter.Value = line.Designation;
            quantityParameter.Value = line.Quantity;
            priceParameter.Value = line.UnitPriceHt;
            vatParameter.Value = line.VatRate;
            command.ExecuteNonQuery();
        }
    }

    private static void AddDeliveryToDraftInvoice(
        SqliteConnection connection,
        SqliteTransaction transaction,
        CommercialDocument delivery)
    {
        var invoice = GetOrCreateDraftInvoice(connection, transaction, delivery);
        AddDeliveryToInvoice(connection, transaction, invoice, delivery);
    }

    private static CommercialDocument GetOrCreateDraftInvoice(
        SqliteConnection connection,
        SqliteTransaction transaction,
        CommercialDocument delivery)
    {
        using (var findCommand = connection.CreateCommand())
        {
            findCommand.Transaction = transaction;
            findCommand.CommandText = """
                SELECT Id
                FROM Documents
                WHERE DocumentType = 'Invoice'
                  AND ClientCode = $clientCode COLLATE NOCASE
                  AND IsValidated = 0
                  AND EXISTS (
                      SELECT 1
                      FROM InvoiceDeliveryLinks link
                      WHERE link.InvoiceDocumentId = Documents.Id
                  )
                LIMIT 1;
                """;
            findCommand.Parameters.AddWithValue("$clientCode", delivery.Client.Code);
            if (findCommand.ExecuteScalar() is long invoiceId)
            {
                return LoadDocument(connection, transaction, checked((int)invoiceId));
            }
        }

        var invoice = new CommercialDocument
        {
            Type = CommercialDocumentType.Invoice,
            Date = DateTime.Today,
            Client = delivery.Client,
            IsValidated = false
        };
        InsertDocument(connection, transaction, invoice);
        return invoice;
    }

    private static void AddDeliveryToInvoice(
        SqliteConnection connection,
        SqliteTransaction transaction,
        CommercialDocument invoice,
        CommercialDocument delivery)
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
            InsertLines(connection, transaction, invoice.Id, delivery.Lines, position);
        }

        using var linkCommand = connection.CreateCommand();
        linkCommand.Transaction = transaction;
        linkCommand.CommandText = """
            INSERT INTO InvoiceDeliveryLinks (InvoiceDocumentId, DeliveryDocumentId)
            VALUES ($invoiceId, $deliveryId);
            """;
        linkCommand.Parameters.AddWithValue("$invoiceId", invoice.Id);
        linkCommand.Parameters.AddWithValue("$deliveryId", delivery.Id);
        linkCommand.ExecuteNonQuery();
    }

    private static void FinalizeDocument(
        SqliteConnection connection,
        SqliteTransaction transaction,
        CommercialDocument document,
        bool isValidated)
    {
        var number = AssignNextNumber(connection, transaction, document.Type, document.Date.Year);
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            UPDATE Documents
            SET Number = $number, IsValidated = $isValidated
            WHERE Id = $id AND IsValidated = 0;
            """;
        command.Parameters.AddWithValue("$number", number);
        command.Parameters.AddWithValue("$isValidated", isValidated ? 1 : 0);
        command.Parameters.AddWithValue("$id", document.Id);
        if (command.ExecuteNonQuery() != 1)
        {
            throw new InvalidOperationException("Le document n'existe pas ou a déjà été validé.");
        }

        document.Number = number;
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
                VALUES ($type, 0, $lastNumber)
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
        return Math.Max(
            GetHighestInvoiceSequenceNumber(connection, transaction),
            GetHighestUsedInvoiceNumber(connection, transaction)) + 1;
    }

    private static int GetHighestInvoiceSequenceNumber(
        SqliteConnection connection,
        SqliteTransaction? transaction)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            SELECT COALESCE(MAX(LastNumber), 0)
            FROM DocumentSequences
            WHERE DocumentType = 'Invoice';
            """;
        return Convert.ToInt32(command.ExecuteScalar());
    }

    private static int GetHighestUsedInvoiceNumber(
        SqliteConnection connection,
        SqliteTransaction? transaction)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            SELECT Number
            FROM Documents
            WHERE DocumentType = 'Invoice' AND IsValidated = 1;
            """;
        using var reader = command.ExecuteReader();
        var highest = 0;
        while (reader.Read())
        {
            highest = Math.Max(highest, ParseInvoiceNumber(reader.GetString(0)));
        }
        return highest;
    }

    private static int ParseInvoiceNumber(string number)
    {
        var parts = number.Split('-');
        var suffix = parts.Length == 2 && parts[0] == "FA"
            ? parts[1]
            : parts.Length == 3 && parts[0] == "FA" && parts[1].Length == 4
                ? parts[2]
                : string.Empty;
        return int.TryParse(suffix, NumberStyles.None, CultureInfo.InvariantCulture, out var value)
            ? value
            : 0;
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
                MobilePhone = reader.GetString(10),
                ShowPrices = reader.GetInt64(11) != 0
            },
            PaymentTerms = reader.GetString(12),
            IsValidated = reader.GetInt64(13) != 0,
            BillingFeeHt = Convert.ToDecimal(reader.GetValue(14)),
            FeeVatRate = Convert.ToDecimal(reader.GetValue(15))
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
                || line.Quantity <= 0
                || line.UnitPriceHt < 0
                || line.VatRate is < 0 or > 100))
        {
            throw new ArgumentException("Les lignes doivent avoir une désignation, une quantité positive et des montants valides.", nameof(lines));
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
