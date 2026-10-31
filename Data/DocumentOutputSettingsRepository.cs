using GestionMsDos.Domain;

namespace GestionMsDos.Data;

public sealed class DocumentOutputSettingsRepository
{
    public DocumentOutputSettings Get()
    {
        using var connection = Database.OpenConnection();
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT FontFamily, FontSize
            FROM DocumentOutputSettings
            WHERE Id = 1;
            """;
        using var reader = command.ExecuteReader();
        if (!reader.Read())
        {
            throw new InvalidOperationException("Les paramètres de mise en page des documents sont introuvables.");
        }

        return new DocumentOutputSettings
        {
            FontFamily = reader.GetString(0),
            FontSize = Convert.ToDecimal(reader.GetValue(1))
        };
    }

    public void Save(DocumentOutputSettings settings)
    {
        if (string.IsNullOrWhiteSpace(settings.FontFamily) || settings.FontSize is < 7 or > 16)
        {
            throw new ArgumentException("Choisissez une police et une taille comprise entre 7 et 16 points.", nameof(settings));
        }

        using var connection = Database.OpenConnection();
        using var command = connection.CreateCommand();
        command.CommandText = """
            UPDATE DocumentOutputSettings
            SET FontFamily = $fontFamily, FontSize = $fontSize
            WHERE Id = 1;
            """;
        command.Parameters.AddWithValue("$fontFamily", settings.FontFamily.Trim());
        command.Parameters.AddWithValue("$fontSize", settings.FontSize);
        if (command.ExecuteNonQuery() != 1)
        {
            throw new InvalidOperationException("Les paramètres de mise en page des documents ne sont pas initialisés.");
        }
    }
}
