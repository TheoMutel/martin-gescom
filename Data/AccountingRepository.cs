using GestionMsDos.Domain;
using Microsoft.Data.Sqlite;

namespace GestionMsDos.Data;

public sealed class AccountingRepository
{
    public List<FamilyAccount> GetFamilyAccounts()
    {
        using var connection = Database.OpenConnection();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT FamilyCode, Account FROM FamilyAccounts ORDER BY FamilyCode;";
        using var reader = command.ExecuteReader();
        var result = new List<FamilyAccount>();
        while (reader.Read())
        {
            result.Add(new FamilyAccount { FamilyCode = reader.GetString(0), Account = reader.GetString(1) });
        }

        return result;
    }

    // Codes famille connus (articles et lignes de documents), pour proposer leur affectation.
    public List<string> GetKnownFamilyCodes()
    {
        using var connection = Database.OpenConnection();
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT DISTINCT FamilyCode FROM Articles WHERE trim(FamilyCode) <> ''
            UNION
            SELECT DISTINCT FamilyCode FROM DocumentLines WHERE trim(FamilyCode) <> ''
            UNION
            SELECT FamilyCode FROM FamilyAccounts
            ORDER BY 1 COLLATE NOCASE;
            """;
        using var reader = command.ExecuteReader();
        var result = new List<string>();
        while (reader.Read())
        {
            result.Add(reader.GetString(0));
        }

        return result;
    }

    public void SaveFamilyAccounts(IEnumerable<FamilyAccount> accounts)
    {
        var list = accounts.ToList();
        if (list.Any(item => !string.IsNullOrWhiteSpace(item.Account)
            && SalesAccount.All.All(account => account.Code != item.Account)))
        {
            throw new ArgumentException("Compte de vente inconnu.", nameof(accounts));
        }

        using var connection = Database.OpenConnection();
        using var transaction = connection.BeginTransaction();
        using (var clear = connection.CreateCommand())
        {
            clear.Transaction = transaction;
            clear.CommandText = "DELETE FROM FamilyAccounts;";
            clear.ExecuteNonQuery();
        }

        using var insert = connection.CreateCommand();
        insert.Transaction = transaction;
        insert.CommandText = "INSERT INTO FamilyAccounts (FamilyCode, Account) VALUES ($family, $account);";
        var family = insert.Parameters.Add("$family", SqliteType.Text);
        var account = insert.Parameters.Add("$account", SqliteType.Text);
        foreach (var item in list.Where(item => !string.IsNullOrWhiteSpace(item.Account)))
        {
            family.Value = item.FamilyCode.Trim();
            account.Value = item.Account;
            insert.ExecuteNonQuery();
        }

        transaction.Commit();
    }

    // Famille utilisée pour une ligne : celle de la ligne, sinon celle de l'article.
    public string GetArticleFamily(string articleCode)
    {
        using var connection = Database.OpenConnection();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT FamilyCode FROM Articles WHERE Code = $code;";
        command.Parameters.AddWithValue("$code", articleCode);
        return Convert.ToString(command.ExecuteScalar()) ?? string.Empty;
    }

    public List<(int Id, DateTime ExportedAt)> GetExports()
    {
        using var connection = Database.OpenConnection();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT DocumentId, ExportedAt FROM AccountingExports;";
        using var reader = command.ExecuteReader();
        var result = new List<(int, DateTime)>();
        while (reader.Read())
        {
            result.Add((reader.GetInt32(0), DateTime.Parse(reader.GetString(1),
                System.Globalization.CultureInfo.InvariantCulture)));
        }

        return result;
    }

    public List<CommercialDocumentSummary> GetValidatedSalesDocuments(
        DateTime from, DateTime to, bool onlyNotExported)
    {
        var all = new CommercialDocumentRepository().Search(string.Empty);
        var exported = onlyNotExported ? GetExports().Select(item => item.Id).ToHashSet() : [];
        return all
            .Where(document => document.IsValidated
                && document.Type is CommercialDocumentType.Invoice or CommercialDocumentType.CreditNote
                && document.Date.Date >= from.Date && document.Date.Date <= to.Date
                && !exported.Contains(document.Id))
            .OrderBy(document => document.Date)
            .ThenBy(document => document.Number, StringComparer.Ordinal)
            .ToList();
    }

    public void MarkExported(IEnumerable<int> documentIds)
    {
        using var connection = Database.OpenConnection();
        using var transaction = connection.BeginTransaction();
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            INSERT OR REPLACE INTO AccountingExports (DocumentId, ExportedAt)
            VALUES ($id, strftime('%Y-%m-%dT%H:%M:%S', 'now', 'localtime'));
            """;
        var id = command.Parameters.Add("$id", SqliteType.Integer);
        foreach (var documentId in documentIds)
        {
            id.Value = documentId;
            command.ExecuteNonQuery();
        }

        transaction.Commit();
    }
}
