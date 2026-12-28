using Microsoft.Data.Sqlite;

namespace GestionMsDos.Data;

public static class Database
{
    private static readonly string DataDirectory = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "GestionMsDos");

    private static readonly string DatabasePath = Path.Combine(DataDirectory, "gestion.db");

    public static SqliteConnection OpenConnection()
    {
        var connection = new SqliteConnection($"Data Source={DatabasePath}");
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "PRAGMA foreign_keys = ON;";
        command.ExecuteNonQuery();
        return connection;
    }

    public static void BackupTo(string destinationPath)
    {
        using var source = OpenConnection();
        using var destination = new SqliteConnection(
            new SqliteConnectionStringBuilder
            {
                DataSource = destinationPath,
                Mode = SqliteOpenMode.ReadWriteCreate,
                Pooling = false
            }.ToString());
        destination.Open();
        source.BackupDatabase(destination);
    }

    public static void RestoreFrom(string sourcePath)
    {
        using var source = new SqliteConnection(
            new SqliteConnectionStringBuilder
            {
                DataSource = sourcePath,
                Mode = SqliteOpenMode.ReadOnly,
                Pooling = false
            }.ToString());
        source.Open();

        using (var validation = source.CreateCommand())
        {
            validation.CommandText = """
                PRAGMA integrity_check;
                """;
            var integrityResult = Convert.ToString(validation.ExecuteScalar());
            if (!string.Equals(integrityResult, "ok", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidDataException(
                    $"La sauvegarde est endommagée ou invalide ({integrityResult}).");
            }

            validation.CommandText = """
                SELECT COUNT(*)
                FROM sqlite_master
                WHERE type = 'table'
                    AND name IN ('Clients', 'Articles', 'Documents', 'DocumentLines');
                """;
            if (Convert.ToInt32(validation.ExecuteScalar()) != 4)
            {
                throw new InvalidDataException(
                    "Le fichier sélectionné ne contient pas une sauvegarde MARTIN GESCOM valide.");
            }
        }

        using var destination = OpenConnection();
        source.BackupDatabase(destination);
    }

    public static void Initialize()
    {
        Directory.CreateDirectory(DataDirectory);

        using var connection = OpenConnection();
        Initialize(connection);
    }

    internal static void Initialize(SqliteConnection connection)
    {
        using var command = connection.CreateCommand();
        command.CommandText = """
            CREATE TABLE IF NOT EXISTS Clients (
                Code TEXT PRIMARY KEY COLLATE NOCASE,
                Name TEXT NOT NULL,
                Address TEXT NOT NULL DEFAULT '',
                PostalCode TEXT NOT NULL DEFAULT '',
                City TEXT NOT NULL DEFAULT '',
                Siret TEXT NOT NULL DEFAULT '',
                VatNumber TEXT NOT NULL DEFAULT '',
                Email TEXT NOT NULL DEFAULT '',
                Phone TEXT NOT NULL DEFAULT '',
                Fax TEXT NOT NULL DEFAULT '',
                Contact TEXT NOT NULL DEFAULT '',
                Iban TEXT NOT NULL DEFAULT '',
                ShowPrices INTEGER NOT NULL DEFAULT 1,
                MobilePhone TEXT NOT NULL DEFAULT '',
                ClientCategory TEXT NOT NULL DEFAULT ''
            );

            CREATE TABLE IF NOT EXISTS Articles (
                Code TEXT PRIMARY KEY COLLATE NOCASE,
                FamilyCode TEXT NOT NULL DEFAULT '',
                AlphaCode TEXT NOT NULL DEFAULT '',
                Barcode TEXT NOT NULL DEFAULT '',
                Designation TEXT NOT NULL,
                Notes TEXT NOT NULL DEFAULT '',
                Price0 NUMERIC NOT NULL DEFAULT 0,
                Price1 NUMERIC NOT NULL DEFAULT 0,
                Price2 NUMERIC NOT NULL DEFAULT 0,
                Price3 NUMERIC NOT NULL DEFAULT 0,
                Price4 NUMERIC NOT NULL DEFAULT 0,
                Price5 NUMERIC NOT NULL DEFAULT 0
            );

            CREATE INDEX IF NOT EXISTS IX_Articles_AlphaCode
                ON Articles(AlphaCode COLLATE NOCASE);
            CREATE INDEX IF NOT EXISTS IX_Articles_Barcode
                ON Articles(Barcode);

            CREATE TABLE IF NOT EXISTS ArticleSourceData (
                ArticleCode TEXT PRIMARY KEY COLLATE NOCASE
                    REFERENCES Articles(Code) ON DELETE CASCADE,
                SourceFile TEXT NOT NULL,
                SourceRowNumber INTEGER NOT NULL,
                DataJson TEXT NOT NULL,
                ImportedAt TEXT NOT NULL DEFAULT (strftime('%Y-%m-%dT%H:%M:%fZ', 'now'))
            );

            CREATE TABLE IF NOT EXISTS Documents (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                DocumentType TEXT NOT NULL CHECK (
                    DocumentType IN ('DeliveryNote', 'Invoice', 'CreditNote', 'Quote')
                ),
                Number TEXT NOT NULL,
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

            CREATE INDEX IF NOT EXISTS IX_Documents_ClientDate
                ON Documents(ClientCode, DocumentDate);

            CREATE TABLE IF NOT EXISTS DocumentSequences (
                DocumentType TEXT NOT NULL,
                CalendarYear INTEGER NOT NULL,
                LastNumber INTEGER NOT NULL,
                PRIMARY KEY (DocumentType, CalendarYear)
            );

            CREATE TABLE IF NOT EXISTS VatRateSettings (
                Slot INTEGER PRIMARY KEY CHECK (Slot BETWEEN 1 AND 4),
                Rate REAL NOT NULL CHECK (Rate BETWEEN 0 AND 100),
                AccountingAccount TEXT NOT NULL
            );

            CREATE TABLE IF NOT EXISTS FamilyAccounts (
                FamilyCode TEXT PRIMARY KEY COLLATE NOCASE,
                Account TEXT NOT NULL
            );

            CREATE TABLE IF NOT EXISTS AccountingExports (
                DocumentId INTEGER PRIMARY KEY REFERENCES Documents(Id) ON DELETE CASCADE,
                ExportedAt TEXT NOT NULL
            );

            CREATE TABLE IF NOT EXISTS DocumentOutputSettings (
                Id INTEGER PRIMARY KEY CHECK (Id = 1),
                FontFamily TEXT NOT NULL,
                FontSize REAL NOT NULL CHECK (FontSize BETWEEN 7 AND 16)
            );

            CREATE TABLE IF NOT EXISTS ApplicationDisplaySettings (
                Id INTEGER PRIMARY KEY CHECK (Id = 1),
                FontSize INTEGER NOT NULL CHECK (FontSize BETWEEN 8 AND 24)
            );

            CREATE TABLE IF NOT EXISTS DocumentLines (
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

            CREATE INDEX IF NOT EXISTS IX_DocumentLines_Document
                ON DocumentLines(DocumentId, Position);

            CREATE TABLE IF NOT EXISTS InvoiceDeliveryLinks (
                InvoiceDocumentId INTEGER NOT NULL REFERENCES Documents(Id) ON DELETE CASCADE,
                DeliveryDocumentId INTEGER UNIQUE REFERENCES Documents(Id) ON DELETE SET NULL,
                DeliveryNoteNumber TEXT NOT NULL DEFAULT '',
                PRIMARY KEY (InvoiceDocumentId, DeliveryNoteNumber)
            );

            CREATE TABLE IF NOT EXISTS DocumentDeletionRequests (
                DocumentId INTEGER PRIMARY KEY
            );
            """;
        command.ExecuteNonQuery();

        using (var seedOutputSettings = connection.CreateCommand())
        {
            seedOutputSettings.CommandText = """
                INSERT OR IGNORE INTO DocumentOutputSettings (Id, FontFamily, FontSize)
                VALUES (1, 'Arial', 10);
                """;
            seedOutputSettings.ExecuteNonQuery();
        }

        using (var seedVatRates = connection.CreateCommand())
        {
            seedVatRates.CommandText = """
                INSERT OR IGNORE INTO VatRateSettings (Slot, Rate, AccountingAccount)
                VALUES
                    (1, 20, '445710'),
                    (2, 10, '445712'),
                    (3, 0, '445700'),
                    (4, 0, '0');

                UPDATE VatRateSettings SET AccountingAccount = '445710'
                WHERE Slot = 1 AND Rate = 20 AND AccountingAccount = '445700';
                UPDATE VatRateSettings SET AccountingAccount = '445712'
                WHERE Slot = 2 AND Rate = 10 AND AccountingAccount = '445700';
                """;
            seedVatRates.ExecuteNonQuery();
        }

        EnsureColumn(connection, "Clients", "MobilePhone", "TEXT NOT NULL DEFAULT ''");
        EnsureColumn(connection, "Clients", "ClientCategory", "TEXT NOT NULL DEFAULT ''");
        EnsureColumn(connection, "Clients", "VatNumber", "TEXT NOT NULL DEFAULT ''");
        EnsureColumn(connection, "DocumentOutputSettings", "ElementsJson", "TEXT NOT NULL DEFAULT '{}'");
        EnsureColumn(connection, "Articles", "FamilyCode", "TEXT NOT NULL DEFAULT ''");
        EnsureColumn(connection, "Articles", "Notes", "TEXT NOT NULL DEFAULT ''");
        EnsureColumn(connection, "Documents", "ClientMobilePhone", "TEXT NOT NULL DEFAULT ''");
        EnsureColumn(connection, "Documents", "IsValidated", "INTEGER NOT NULL DEFAULT 1");
        EnsureColumn(connection, "Documents", "BillingFeeHt", "REAL NOT NULL DEFAULT 0");
        EnsureColumn(connection, "Documents", "FeeVatRate", "REAL NOT NULL DEFAULT 20");
        EnsureColumn(connection, "Documents", "IsAccepted", "INTEGER NOT NULL DEFAULT 0");

        using (var migrateArticles = connection.CreateCommand())
        {
            migrateArticles.CommandText = """
                UPDATE Articles
                SET FamilyCode = AlphaCode
                WHERE trim(FamilyCode) = '' AND trim(AlphaCode) <> '';
                """;
            migrateArticles.ExecuteNonQuery();
        }

        MigrateDocumentTypes(connection);
        MigrateInvoiceDeliveryLinks(connection);
        MigrateInvoiceNumberUniqueness(connection);
        EnsureColumn(connection, "Documents", "InvoiceFromDeliveryNotes", "INTEGER CHECK (InvoiceFromDeliveryNotes IN (0, 1))");
        using (var documentVatNumbers = connection.CreateCommand())
        {
            documentVatNumbers.CommandText = """
                CREATE TABLE IF NOT EXISTS DocumentVatNumbers (
                    DocumentId INTEGER PRIMARY KEY REFERENCES Documents(Id) ON DELETE CASCADE,
                    VatNumber TEXT NOT NULL
                );
                """;
            documentVatNumbers.ExecuteNonQuery();
        }
        EnsureColumn(connection, "DocumentLines", "FamilyCode", "TEXT NOT NULL DEFAULT ''");
        MigrateOptionalDocumentLineAmounts(connection);
        MigrateSignedDocumentQuantities(connection);
        using var indexes = connection.CreateCommand();
        indexes.CommandText = """
            CREATE INDEX IF NOT EXISTS IX_Articles_FamilyCode
                ON Articles(FamilyCode COLLATE NOCASE);
            CREATE INDEX IF NOT EXISTS IX_Documents_ClientDate
                ON Documents(ClientCode, DocumentDate);
            CREATE UNIQUE INDEX IF NOT EXISTS UX_Documents_NonInvoiceNumber
                ON Documents(Number)
                WHERE DocumentType <> 'Invoice' OR IsValidated = 0;
            CREATE INDEX IF NOT EXISTS IX_DocumentLines_Document
                ON DocumentLines(DocumentId, Position);
            CREATE INDEX IF NOT EXISTS IX_DocumentLines_FamilyCode
                ON DocumentLines(FamilyCode COLLATE NOCASE);
            DROP INDEX IF EXISTS UX_DraftInvoice_Client;
            CREATE INDEX IF NOT EXISTS IX_DraftInvoices_Client
                ON Documents(ClientCode COLLATE NOCASE)
                WHERE DocumentType = 'Invoice' AND IsValidated = 0;

            CREATE TRIGGER IF NOT EXISTS TR_Documents_LockValidatedUpdate
            BEFORE UPDATE ON Documents
            WHEN OLD.IsValidated = 1
            BEGIN
                SELECT RAISE(ABORT, 'Un document validé ne peut pas être modifié.');
            END;

            DROP TRIGGER IF EXISTS TR_Documents_LockValidatedDelete;
            CREATE TRIGGER TR_Documents_LockValidatedDelete
            BEFORE DELETE ON Documents
            WHEN OLD.IsValidated = 1
                 AND NOT EXISTS (
                     SELECT 1 FROM DocumentDeletionRequests WHERE DocumentId = OLD.Id
                 )
            BEGIN
                SELECT RAISE(ABORT, 'Un document validé ne peut pas être supprimé.');
            END;

            CREATE TRIGGER IF NOT EXISTS TR_DocumentLines_LockInsert
            BEFORE INSERT ON DocumentLines
            WHEN EXISTS (
                SELECT 1 FROM Documents WHERE Id = NEW.DocumentId AND IsValidated = 1
            )
            BEGIN
                SELECT RAISE(ABORT, 'Un document validé ne peut pas être modifié.');
            END;

            CREATE TRIGGER IF NOT EXISTS TR_DocumentLines_LockUpdate
            BEFORE UPDATE ON DocumentLines
            WHEN EXISTS (
                SELECT 1 FROM Documents WHERE Id = OLD.DocumentId AND IsValidated = 1
            )
            BEGIN
                SELECT RAISE(ABORT, 'Un document validé ne peut pas être modifié.');
            END;

            DROP TRIGGER IF EXISTS TR_DocumentLines_LockDelete;
            CREATE TRIGGER TR_DocumentLines_LockDelete
            BEFORE DELETE ON DocumentLines
            WHEN EXISTS (
                SELECT 1 FROM Documents WHERE Id = OLD.DocumentId AND IsValidated = 1
            )
            AND NOT EXISTS (
                SELECT 1 FROM DocumentDeletionRequests WHERE DocumentId = OLD.DocumentId
            )
            BEGIN
                SELECT RAISE(ABORT, 'Un document validé ne peut pas être modifié.');
            END;

            CREATE TRIGGER IF NOT EXISTS TR_InvoiceDeliveryLinks_LockInsert
            BEFORE INSERT ON InvoiceDeliveryLinks
            WHEN EXISTS (
                SELECT 1 FROM Documents WHERE Id = NEW.InvoiceDocumentId AND IsValidated = 1
            )
            BEGIN
                SELECT RAISE(ABORT, 'Une facture validée ne peut pas être modifiée.');
            END;

            CREATE TRIGGER IF NOT EXISTS TR_InvoiceDeliveryLinks_LockUpdate
            BEFORE UPDATE ON InvoiceDeliveryLinks
            WHEN EXISTS (
                SELECT 1 FROM Documents WHERE Id = OLD.InvoiceDocumentId AND IsValidated = 1
            )
            BEGIN
                SELECT RAISE(ABORT, 'Une facture validée ne peut pas être modifiée.');
            END;

            DROP TRIGGER IF EXISTS TR_InvoiceDeliveryLinks_LockDelete;
            CREATE TRIGGER TR_InvoiceDeliveryLinks_LockDelete
            BEFORE DELETE ON InvoiceDeliveryLinks
            WHEN EXISTS (
                SELECT 1 FROM Documents WHERE Id = OLD.InvoiceDocumentId AND IsValidated = 1
            )
            AND NOT EXISTS (
                SELECT 1 FROM DocumentDeletionRequests WHERE DocumentId = OLD.InvoiceDocumentId
            )
            BEGIN
                SELECT RAISE(ABORT, 'Une facture validée ne peut pas être modifiée.');
            END;
            """;
        indexes.ExecuteNonQuery();

            using var foreignKeyCheck = connection.CreateCommand();
            foreignKeyCheck.CommandText = "PRAGMA foreign_key_check;";
            using var violations = foreignKeyCheck.ExecuteReader();
            if (violations.Read())
            {
                throw new InvalidOperationException(
                    $"La migration de la base a révélé une relation invalide dans la table {violations.GetString(0)}.");
            }
    }

    private static void EnsureColumn(
        SqliteConnection connection,
        string table,
        string column,
        string definition)
    {
        using var command = connection.CreateCommand();
        command.CommandText = $"PRAGMA table_info({table});";
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            if (string.Equals(reader.GetString(1), column, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }
        }
        reader.Close();

        using var alter = connection.CreateCommand();
        alter.CommandText = $"ALTER TABLE {table} ADD COLUMN {column} {definition};";
        alter.ExecuteNonQuery();
    }

    private static void MigrateDocumentTypes(SqliteConnection connection)
    {
        using var schemaCommand = connection.CreateCommand();
        schemaCommand.CommandText = """
            SELECT sql FROM sqlite_master
            WHERE type = 'table' AND name = 'Documents';
            """;
        var schema = schemaCommand.ExecuteScalar()?.ToString() ?? string.Empty;
        if (schema.Contains("'CreditNote'", StringComparison.Ordinal)
            && schema.Contains("'Quote'", StringComparison.Ordinal))
        {
            return;
        }

        using (var foreignKeysOff = connection.CreateCommand())
        {
            foreignKeysOff.CommandText = "PRAGMA foreign_keys = OFF;";
            foreignKeysOff.ExecuteNonQuery();
        }

        try
        {
            using var transaction = connection.BeginTransaction();
            using var migrate = connection.CreateCommand();
            migrate.Transaction = transaction;
            migrate.CommandText = """
                CREATE TABLE Documents_New (
                    Id INTEGER PRIMARY KEY AUTOINCREMENT,
                    DocumentType TEXT NOT NULL CHECK (
                        DocumentType IN ('DeliveryNote', 'Invoice', 'CreditNote', 'Quote')
                    ),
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

                INSERT INTO Documents_New
                    (Id, DocumentType, Number, DocumentDate, ClientCode, ClientName,
                     ClientAddress, ClientPostalCode, ClientCity, ClientSiret,
                     ClientMobilePhone, ClientShowPrices, PaymentTerms, IsValidated,
                     BillingFeeHt, FeeVatRate, IsAccepted)
                SELECT Id, DocumentType, Number, DocumentDate, ClientCode, ClientName,
                       ClientAddress, ClientPostalCode, ClientCity, ClientSiret,
                       ClientMobilePhone, ClientShowPrices, PaymentTerms, IsValidated,
                       BillingFeeHt, FeeVatRate, IsAccepted
                FROM Documents;

                CREATE TABLE DocumentLines_New (
                    Id INTEGER PRIMARY KEY AUTOINCREMENT,
                    DocumentId INTEGER NOT NULL REFERENCES Documents_New(Id) ON DELETE CASCADE,
                    Position INTEGER NOT NULL,
                    ArticleCode TEXT NOT NULL DEFAULT '',
                    FamilyCode TEXT NOT NULL DEFAULT '',
                    Designation TEXT NOT NULL,
                    Quantity REAL NOT NULL CHECK (Quantity > 0),
                    UnitPriceHt REAL NOT NULL CHECK (UnitPriceHt >= 0),
                    VatRate REAL NOT NULL CHECK (VatRate >= 0)
                );
                INSERT INTO DocumentLines_New
                    (Id, DocumentId, Position, ArticleCode, FamilyCode, Designation, Quantity, UnitPriceHt, VatRate)
                SELECT Id, DocumentId, Position, ArticleCode,
                       '',
                       Designation, Quantity, UnitPriceHt, VatRate
                FROM DocumentLines;

                CREATE TABLE InvoiceDeliveryLinks_New (
                    InvoiceDocumentId INTEGER NOT NULL REFERENCES Documents_New(Id) ON DELETE CASCADE,
                    DeliveryDocumentId INTEGER UNIQUE REFERENCES Documents_New(Id) ON DELETE SET NULL,
                    DeliveryNoteNumber TEXT NOT NULL DEFAULT '',
                    PRIMARY KEY (InvoiceDocumentId, DeliveryNoteNumber)
                );
                INSERT INTO InvoiceDeliveryLinks_New
                    (InvoiceDocumentId, DeliveryDocumentId, DeliveryNoteNumber)
                SELECT link.InvoiceDocumentId, link.DeliveryDocumentId, delivery.Number
                FROM InvoiceDeliveryLinks link
                JOIN Documents delivery ON delivery.Id = link.DeliveryDocumentId;

                DROP TABLE InvoiceDeliveryLinks;
                DROP TABLE DocumentLines;
                DROP TABLE Documents;
                ALTER TABLE Documents_New RENAME TO Documents;
                ALTER TABLE DocumentLines_New RENAME TO DocumentLines;
                ALTER TABLE InvoiceDeliveryLinks_New RENAME TO InvoiceDeliveryLinks;
                """;
            migrate.ExecuteNonQuery();
            transaction.Commit();
        }
        finally
        {
            using var foreignKeysOn = connection.CreateCommand();
            foreignKeysOn.CommandText = "PRAGMA foreign_keys = ON;";
            foreignKeysOn.ExecuteNonQuery();
        }
    }

    private static void MigrateInvoiceNumberUniqueness(SqliteConnection connection)
    {
        using var schemaCommand = connection.CreateCommand();
        schemaCommand.CommandText = "SELECT sql FROM sqlite_master WHERE type = 'table' AND name = 'Documents';";
        var schema = Convert.ToString(schemaCommand.ExecuteScalar())
            ?? throw new InvalidOperationException("La table des documents est introuvable.");
        const string oldNumber = "Number TEXT NOT NULL UNIQUE";
        if (!schema.Contains(oldNumber, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        var objects = new List<string>();
        using (var objectCommand = connection.CreateCommand())
        {
            objectCommand.CommandText = """
                SELECT sql FROM sqlite_master
                WHERE tbl_name = 'Documents' AND type IN ('index', 'trigger') AND sql IS NOT NULL;
                """;
            using var reader = objectCommand.ExecuteReader();
            while (reader.Read())
                objects.Add(reader.GetString(0));
        }

        using (var setup = connection.CreateCommand())
        {
            setup.CommandText = "PRAGMA foreign_keys = OFF; PRAGMA legacy_alter_table = ON;";
            setup.ExecuteNonQuery();
        }
        try
        {
            using var transaction = connection.BeginTransaction();
            using var migrate = connection.CreateCommand();
            migrate.Transaction = transaction;
            migrate.CommandText = """
                CREATE TEMP TABLE InvoiceNumberMigrationSequence (Value INTEGER NOT NULL);
                INSERT INTO InvoiceNumberMigrationSequence
                    SELECT seq FROM sqlite_sequence WHERE name = 'Documents';
                ALTER TABLE Documents RENAME TO Documents_BeforeInvoiceNumberMigration;
                """;
            migrate.ExecuteNonQuery();
            migrate.CommandText = schema.Replace(oldNumber, "Number TEXT NOT NULL", StringComparison.OrdinalIgnoreCase);
            migrate.ExecuteNonQuery();
            migrate.CommandText = """
                INSERT INTO Documents SELECT * FROM Documents_BeforeInvoiceNumberMigration;
                DROP TABLE Documents_BeforeInvoiceNumberMigration;
                INSERT INTO sqlite_sequence (name, seq)
                    SELECT 'Documents', Value FROM InvoiceNumberMigrationSequence
                    WHERE NOT EXISTS (SELECT 1 FROM sqlite_sequence WHERE name = 'Documents');
                UPDATE sqlite_sequence
                SET seq = MAX(seq, COALESCE((SELECT Value FROM InvoiceNumberMigrationSequence), 0))
                WHERE name = 'Documents';
                DROP TABLE InvoiceNumberMigrationSequence;
                """;
            migrate.ExecuteNonQuery();
            foreach (var sql in objects)
            {
                migrate.CommandText = sql;
                migrate.ExecuteNonQuery();
            }
            migrate.CommandText = "PRAGMA foreign_key_check;";
            using (var violations = migrate.ExecuteReader())
            {
                if (violations.Read())
                    throw new InvalidOperationException(
                        $"La migration de la numérotation a révélé une relation invalide dans la table {violations.GetString(0)}.");
            }
            transaction.Commit();
        }
        finally
        {
            using var restore = connection.CreateCommand();
            restore.CommandText = "PRAGMA legacy_alter_table = OFF; PRAGMA foreign_keys = ON;";
            restore.ExecuteNonQuery();
        }
    }

    private static void MigrateInvoiceDeliveryLinks(SqliteConnection connection)
    {
        using var schemaCommand = connection.CreateCommand();
        schemaCommand.CommandText = """
            SELECT sql FROM sqlite_master
            WHERE type = 'table' AND name = 'InvoiceDeliveryLinks';
            """;
        var schema = schemaCommand.ExecuteScalar()?.ToString() ?? string.Empty;
        if (schema.Contains("DeliveryNoteNumber", StringComparison.OrdinalIgnoreCase)
            && schema.Contains("ON DELETE SET NULL", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        using (var foreignKeysOff = connection.CreateCommand())
        {
            foreignKeysOff.CommandText = "PRAGMA foreign_keys = OFF;";
            foreignKeysOff.ExecuteNonQuery();
        }

        try
        {
            using var transaction = connection.BeginTransaction();
            using var migrate = connection.CreateCommand();
            migrate.Transaction = transaction;
            migrate.CommandText = """
                CREATE TABLE InvoiceDeliveryLinks_New (
                    InvoiceDocumentId INTEGER NOT NULL REFERENCES Documents(Id) ON DELETE CASCADE,
                    DeliveryDocumentId INTEGER UNIQUE REFERENCES Documents(Id) ON DELETE SET NULL,
                    DeliveryNoteNumber TEXT NOT NULL DEFAULT '',
                    PRIMARY KEY (InvoiceDocumentId, DeliveryNoteNumber)
                );

                INSERT INTO InvoiceDeliveryLinks_New
                    (InvoiceDocumentId, DeliveryDocumentId, DeliveryNoteNumber)
                SELECT link.InvoiceDocumentId, link.DeliveryDocumentId, delivery.Number
                FROM InvoiceDeliveryLinks link
                JOIN Documents delivery ON delivery.Id = link.DeliveryDocumentId;

                DROP TABLE InvoiceDeliveryLinks;
                ALTER TABLE InvoiceDeliveryLinks_New RENAME TO InvoiceDeliveryLinks;
                """;
            migrate.ExecuteNonQuery();
            transaction.Commit();
        }
        finally
        {
            using var foreignKeysOn = connection.CreateCommand();
            foreignKeysOn.CommandText = "PRAGMA foreign_keys = ON;";
            foreignKeysOn.ExecuteNonQuery();
        }
    }

    private static void MigrateOptionalDocumentLineAmounts(SqliteConnection connection)
    {
        using var schemaCommand = connection.CreateCommand();
        schemaCommand.CommandText = "PRAGMA table_info(DocumentLines);";
        using var reader = schemaCommand.ExecuteReader();
        var requiredFields = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        while (reader.Read())
        {
            var columnName = reader.GetString(1);
            if ((columnName is "Quantity" or "UnitPriceHt" or "VatRate") && reader.GetInt64(3) != 0)
            {
                requiredFields.Add(columnName);
            }
        }
        reader.Close();
        if (requiredFields.Count == 0)
        {
            return;
        }

        using var transaction = connection.BeginTransaction();
        using var migrate = connection.CreateCommand();
        migrate.Transaction = transaction;
        migrate.CommandText = """
            CREATE TABLE DocumentLines_Optional (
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
            INSERT INTO DocumentLines_Optional
                (Id, DocumentId, Position, ArticleCode, FamilyCode, Designation,
                 Quantity, UnitPriceHt, VatRate)
            SELECT Id, DocumentId, Position, ArticleCode, FamilyCode, Designation,
                   Quantity, UnitPriceHt, VatRate
            FROM DocumentLines;
            DROP TABLE DocumentLines;
            ALTER TABLE DocumentLines_Optional RENAME TO DocumentLines;
            """;
        migrate.ExecuteNonQuery();
        transaction.Commit();
    }

    private static void MigrateSignedDocumentQuantities(SqliteConnection connection)
    {
        using var schemaCommand = connection.CreateCommand();
        schemaCommand.CommandText = "SELECT sql FROM sqlite_master WHERE type = 'table' AND name = 'DocumentLines';";
        var schema = schemaCommand.ExecuteScalar()?.ToString() ?? string.Empty;
        if (schema.Contains("DeliveryNoteNumber", StringComparison.OrdinalIgnoreCase)
            && schema.Contains("Quantity <> 0", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        EnsureColumn(connection, "DocumentLines", "DeliveryNoteNumber", "TEXT NOT NULL DEFAULT ''");
        using var transaction = connection.BeginTransaction();
        using var migrate = connection.CreateCommand();
        migrate.Transaction = transaction;
        migrate.CommandText = """
            CREATE TABLE DocumentLines_Signed (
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
            INSERT INTO DocumentLines_Signed
                (Id, DocumentId, Position, ArticleCode, FamilyCode, Designation,
                 DeliveryNoteNumber, Quantity, UnitPriceHt, VatRate)
            SELECT Id, DocumentId, Position, ArticleCode, FamilyCode, Designation,
                   DeliveryNoteNumber, Quantity, UnitPriceHt, VatRate
            FROM DocumentLines;
            DROP TABLE DocumentLines;
            ALTER TABLE DocumentLines_Signed RENAME TO DocumentLines;
            """;
        migrate.ExecuteNonQuery();
        transaction.Commit();
    }
}
