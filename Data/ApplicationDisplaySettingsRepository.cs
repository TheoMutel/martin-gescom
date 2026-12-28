using Microsoft.Data.Sqlite;

namespace GestionMsDos.Data;

public sealed class ApplicationDisplaySettingsRepository
{
    private readonly Func<SqliteConnection> _openConnection;

    public ApplicationDisplaySettingsRepository() : this(Database.OpenConnection) { }
    internal ApplicationDisplaySettingsRepository(Func<SqliteConnection> openConnection) => _openConnection = openConnection;

    public int? GetFontSize()
    {
        using var connection = _openConnection();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT FontSize FROM ApplicationDisplaySettings WHERE Id = 1;";
        var value = command.ExecuteScalar();
        if (value is null)
            return null;
        var size = Convert.ToInt32(value);
        if (size is < 8 or > 24)
            throw new InvalidDataException("La taille de police enregistrée doit être comprise entre 8 et 24.");
        return size;
    }

    public void SaveFontSize(int? size)
    {
        if (size is < 8 or > 24)
            throw new ArgumentOutOfRangeException(nameof(size), "La taille doit être comprise entre 8 et 24.");
        using var connection = _openConnection();
        using var command = connection.CreateCommand();
        if (size is null)
        {
            command.CommandText = "DELETE FROM ApplicationDisplaySettings WHERE Id = 1;";
        }
        else
        {
            command.CommandText = """
                INSERT INTO ApplicationDisplaySettings (Id, FontSize) VALUES (1, $size)
                ON CONFLICT(Id) DO UPDATE SET FontSize = excluded.FontSize;
                """;
            command.Parameters.AddWithValue("$size", size.Value);
        }
        command.ExecuteNonQuery();
    }
}
