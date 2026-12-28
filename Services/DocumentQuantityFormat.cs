using System.Globalization;

namespace GestionMsDos.Services;

internal static class DocumentQuantityFormat
{
    public const string Pattern = "0.00##########################";
    public static readonly CultureInfo Culture = CultureInfo.InvariantCulture;

    public static string Format(decimal? quantity) =>
        quantity?.ToString(Pattern, Culture) ?? string.Empty;
}
