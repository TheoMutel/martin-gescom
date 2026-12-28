using GestionMsDos.Domain;
using System.Text.Json;
using Microsoft.Data.Sqlite;

namespace GestionMsDos.Data;

public sealed class DocumentOutputSettingsRepository
{
    private readonly Func<SqliteConnection> _openConnection;
    public DocumentOutputSettingsRepository() : this(Database.OpenConnection) { }
    internal DocumentOutputSettingsRepository(Func<SqliteConnection> openConnection) => _openConnection = openConnection;

    public DocumentOutputSettings Get()
    {
        using var connection = _openConnection();
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT FontFamily, FontSize, ElementsJson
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
            FontSize = Convert.ToDecimal(reader.GetValue(1)),
            Elements = JsonSerializer.Deserialize<Dictionary<string, DocumentTextStyle>>(reader.GetString(2))
                ?? throw new InvalidDataException("Les réglages du modèle PDF sont invalides.")
        };
    }

    public void Save(DocumentOutputSettings settings)
    {
        if (string.IsNullOrWhiteSpace(settings.FontFamily) || settings.FontSize is < 7 or > 16)
        {
            throw new ArgumentException("Choisissez une police et une taille comprise entre 7 et 16 points.", nameof(settings));
        }
        foreach (var style in settings.Elements.Values)
        {
            if (style is null || (style.FontSize is double size && (size < 5 || size > 36 || !double.IsFinite(size)))
                || !double.IsFinite(style.OffsetX) || !double.IsFinite(style.OffsetY)
                || Math.Abs(style.OffsetX) > 800 || Math.Abs(style.OffsetY) > 1100
                || (style.FontFamily is not null && string.IsNullOrWhiteSpace(style.FontFamily)))
            {
                throw new ArgumentException("Les réglages du modèle contiennent une valeur invalide.", nameof(settings));
            }
        }

        using var connection = _openConnection();
        using var command = connection.CreateCommand();
        command.CommandText = """
            UPDATE DocumentOutputSettings
            SET FontFamily = $fontFamily, FontSize = $fontSize, ElementsJson = $elements
            WHERE Id = 1;
            """;
        command.Parameters.AddWithValue("$fontFamily", settings.FontFamily.Trim());
        command.Parameters.AddWithValue("$fontSize", settings.FontSize);
        command.Parameters.AddWithValue("$elements", JsonSerializer.Serialize(settings.Elements));
        if (command.ExecuteNonQuery() != 1)
        {
            throw new InvalidOperationException("Les paramètres de mise en page des documents ne sont pas initialisés.");
        }
    }
}
