using GestionMsDos.Domain;
using Microsoft.Data.Sqlite;

namespace GestionMsDos.Data;

public sealed class VatRateRepository
{
    private readonly Func<SqliteConnection> _openConnection;
    public VatRateRepository() : this(Database.OpenConnection) { }
    internal VatRateRepository(Func<SqliteConnection> openConnection) => _openConnection = openConnection;

    public List<VatRateSetting> GetAll()
    {
        using var connection = _openConnection();
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT Slot, Rate, AccountingAccount
            FROM VatRateSettings
            ORDER BY Slot;
            """;
        using var reader = command.ExecuteReader();
        var settings = new List<VatRateSetting>();
        while (reader.Read())
        {
            settings.Add(new VatRateSetting
            {
                Slot = reader.GetInt32(0),
                Rate = Convert.ToDecimal(reader.GetValue(1)),
                AccountingAccount = reader.GetString(2)
            });
        }

        if (settings.Count != 4)
        {
            throw new InvalidOperationException("La configuration doit contenir exactement quatre taux de TVA.");
        }

        return settings;
    }

    public void Save(IReadOnlyCollection<VatRateSetting> settings)
    {
        if (settings.Count != 4
            || settings.Select(setting => setting.Slot).Order().SequenceEqual([1, 2, 3, 4]) is false
            || settings.Any(setting =>
                setting.Rate is < 0 or > 100
                || string.IsNullOrWhiteSpace(setting.AccountingAccount)
                || setting.AccountingAccount.Length > 20))
        {
            throw new ArgumentException("Renseignez les quatre taux entre 0 et 100 % et leur compte comptable.", nameof(settings));
        }

        using var connection = _openConnection();
        using var transaction = connection.BeginTransaction();
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            UPDATE VatRateSettings
            SET Rate = $rate, AccountingAccount = $account
            WHERE Slot = $slot;
            """;
        var slot = command.Parameters.Add("$slot", SqliteType.Integer);
        var rate = command.Parameters.Add("$rate", SqliteType.Real);
        var account = command.Parameters.Add("$account", SqliteType.Text);
        foreach (var setting in settings.OrderBy(setting => setting.Slot))
        {
            slot.Value = setting.Slot;
            rate.Value = setting.Rate;
            account.Value = setting.AccountingAccount.Trim();
            if (command.ExecuteNonQuery() != 1)
            {
                throw new InvalidOperationException($"Le taux de TVA {setting.Slot} n'existe pas.");
            }
        }

        transaction.Commit();
    }
}
