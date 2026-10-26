using GestionMsDos.Domain;
using Microsoft.Data.Sqlite;

namespace GestionMsDos.Data;

public sealed class ClientRepository
{
    public List<Client> Search(string search)
    {
        using var connection = Database.OpenConnection();
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT Code, Name, Address, PostalCode, City, Siret, Email, Phone, Fax,
                   Contact, Iban, ShowPrices, MobilePhone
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
                MobilePhone = reader.GetString(12)
            });
        }

        return clients;
    }

    public void Save(Client client)
    {
        using var connection = Database.OpenConnection();
        using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO Clients
                (Code, Name, Address, PostalCode, City, Siret, Email, Phone, Fax,
                 Contact, Iban, ShowPrices, MobilePhone)
            VALUES
                ($code, $name, $address, $postalCode, $city, $siret, $email, $phone,
                 $fax, $contact, $iban, $showPrices, $mobilePhone)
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
                MobilePhone = excluded.MobilePhone;
            """;
        command.Parameters.AddWithValue("$code", client.Code.Trim());
        command.Parameters.AddWithValue("$name", client.Name.Trim());
        command.Parameters.AddWithValue("$address", client.Address.Trim());
        command.Parameters.AddWithValue("$postalCode", client.PostalCode.Trim());
        command.Parameters.AddWithValue("$city", client.City.Trim());
        command.Parameters.AddWithValue("$siret", client.Siret.Trim());
        command.Parameters.AddWithValue("$email", client.Email.Trim());
        command.Parameters.AddWithValue("$phone", client.Phone.Trim());
        command.Parameters.AddWithValue("$fax", client.Fax.Trim());
        command.Parameters.AddWithValue("$contact", client.Contact.Trim());
        command.Parameters.AddWithValue("$iban", client.Iban.Trim());
        command.Parameters.AddWithValue("$showPrices", client.ShowPrices ? 1 : 0);
        command.Parameters.AddWithValue("$mobilePhone", client.MobilePhone.Trim());
        command.ExecuteNonQuery();
    }

    public void Delete(string code)
    {
        using var connection = Database.OpenConnection();
        using var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM Clients WHERE Code = $code;";
        command.Parameters.AddWithValue("$code", code);
        command.ExecuteNonQuery();
    }
}
