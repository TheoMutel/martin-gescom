using GestionMsDos.Domain;
using Microsoft.Data.Sqlite;

namespace GestionMsDos.Data;

public sealed class ClientRepository
{
    private readonly Func<SqliteConnection> _openConnection;

    public ClientRepository() : this(Database.OpenConnection) { }

    internal ClientRepository(Func<SqliteConnection> openConnection) => _openConnection = openConnection;

    public List<Client> Search(string search)
    {
        using var connection = _openConnection();
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT Code, Name, Address, PostalCode, City, Siret, Email, Phone, Fax,
                   Contact, Iban, ShowPrices, MobilePhone, ClientCategory, VatNumber
            FROM Clients
            WHERE $search = ''
               OR Code LIKE $pattern
               OR Name LIKE $pattern
               OR City LIKE $pattern
               OR Phone LIKE $pattern
               OR MobilePhone LIKE $pattern
            ORDER BY Code COLLATE NOCASE;
            """;
        command.Parameters.AddWithValue("$search", search.Trim());
        command.Parameters.AddWithValue("$pattern", $"%{search.Trim()}%");

        return ReadClients(command);
    }

    public List<Client> SearchByCodeAndName(string code, string name)
    {
        using var connection = _openConnection();
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT Code, Name, Address, PostalCode, City, Siret, Email, Phone, Fax,
                   Contact, Iban, ShowPrices, MobilePhone, ClientCategory, VatNumber
            FROM Clients
            WHERE ($code = '' OR Code LIKE $codePattern)
              AND ($name = '' OR Name LIKE $namePattern)
            ORDER BY Code COLLATE NOCASE;
            """;
        command.Parameters.AddWithValue("$code", code.Trim());
        command.Parameters.AddWithValue("$codePattern", $"%{code.Trim()}%");
        command.Parameters.AddWithValue("$name", name.Trim());
        command.Parameters.AddWithValue("$namePattern", $"%{name.Trim()}%");

        return ReadClients(command);
    }

    private static List<Client> ReadClients(SqliteCommand command)
    {
        using var reader = command.ExecuteReader();
        var clients = new List<Client>();
        while (reader.Read())
        {
            clients.Add(new Client
            {
                Code = reader.GetString(0),
                Name = reader.GetString(1),
                Address = reader.GetString(2),
                PostalCode = reader.GetString(3),
                City = reader.GetString(4),
                Siret = reader.GetString(5),
                Email = reader.GetString(6),
                Phone = reader.GetString(7),
                Fax = reader.GetString(8),
                Contact = reader.GetString(9),
                Iban = reader.GetString(10),
                ShowPrices = reader.GetInt64(11) != 0,
                MobilePhone = reader.GetString(12),
                VatNumber = reader.GetString(14),
                Category = reader.GetString(13) switch
                {
                    "Artisan" => ClientCategory.Artisan,
                    "Particulier" => ClientCategory.Particulier,
                    _ => ClientCategory.Unspecified
                }
            });
        }

        return clients;
    }

    public void Save(Client client)
    {
        var code = client.Code.Trim();
        if (string.IsNullOrWhiteSpace(code))
        {
            throw new ArgumentException("Le code client est obligatoire.", nameof(client));
        }

        using var connection = _openConnection();
        using var transaction = connection.BeginTransaction();
        if (code.Length > Client.MaxNewCodeLength)
        {
            using var existing = connection.CreateCommand();
            existing.Transaction = transaction;
            existing.CommandText = "SELECT EXISTS(SELECT 1 FROM Clients WHERE Code = $code);";
            existing.Parameters.AddWithValue("$code", code);
            if (Convert.ToInt64(existing.ExecuteScalar()) == 0)
            {
                throw new ArgumentException(
                    $"Le code client doit comporter au maximum {Client.MaxNewCodeLength} caractères.", nameof(client));
            }
        }
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            INSERT INTO Clients
                (Code, Name, Address, PostalCode, City, Siret, Email, Phone, Fax,
                 Contact, Iban, ShowPrices, MobilePhone, ClientCategory, VatNumber)
            VALUES
                ($code, $name, $address, $postalCode, $city, $siret, $email, $phone,
                 $fax, $contact, $iban, $showPrices, $mobilePhone, $clientCategory, $vatNumber)
            ON CONFLICT(Code) DO UPDATE SET
                Name = excluded.Name,
                Address = excluded.Address,
                PostalCode = excluded.PostalCode,
                City = excluded.City,
                Siret = excluded.Siret,
                Email = excluded.Email,
                Phone = excluded.Phone,
                Fax = excluded.Fax,
                Contact = excluded.Contact,
                Iban = excluded.Iban,
                ShowPrices = excluded.ShowPrices,
                MobilePhone = excluded.MobilePhone,
                ClientCategory = excluded.ClientCategory,
                VatNumber = excluded.VatNumber;
            """;
        command.Parameters.AddWithValue("$code", code);
        command.Parameters.AddWithValue("$name", client.Name.Trim());
        command.Parameters.AddWithValue("$address", client.Address.Trim());
        command.Parameters.AddWithValue("$postalCode", client.PostalCode.Trim());
        command.Parameters.AddWithValue("$city", client.City.Trim());
        command.Parameters.AddWithValue("$siret", client.Siret.Trim());
        command.Parameters.AddWithValue("$vatNumber", client.VatNumber.Trim());
        command.Parameters.AddWithValue("$email", client.Email.Trim());
        command.Parameters.AddWithValue("$phone", client.Phone.Trim());
        command.Parameters.AddWithValue("$fax", client.Fax.Trim());
        command.Parameters.AddWithValue("$contact", client.Contact.Trim());
        command.Parameters.AddWithValue("$iban", client.Iban.Trim());
        command.Parameters.AddWithValue("$showPrices", client.ShowPrices ? 1 : 0);
        command.Parameters.AddWithValue("$mobilePhone", client.MobilePhone.Trim());
        command.Parameters.AddWithValue("$clientCategory", client.Category switch
        {
            ClientCategory.Artisan => "Artisan",
            ClientCategory.Particulier => "Particulier",
            _ => string.Empty
        });
        command.ExecuteNonQuery();
        if (!string.IsNullOrWhiteSpace(client.VatNumber))
        {
            using var backfill = connection.CreateCommand();
            backfill.Transaction = transaction;
            backfill.CommandText = """
                INSERT INTO DocumentVatNumbers (DocumentId, VatNumber)
                SELECT Id, $vatNumber FROM Documents
                WHERE ClientCode = $code COLLATE NOCASE
                  AND NOT EXISTS (
                      SELECT 1 FROM DocumentVatNumbers WHERE DocumentId = Documents.Id
                  );
                """;
            backfill.Parameters.AddWithValue("$code", code);
            backfill.Parameters.AddWithValue("$vatNumber", client.VatNumber.Trim());
            backfill.ExecuteNonQuery();
        }
        transaction.Commit();
    }

    public void Delete(string code)
    {
        using var connection = _openConnection();
        using var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM Clients WHERE Code = $code;";
        command.Parameters.AddWithValue("$code", code);
        command.ExecuteNonQuery();
    }
}
