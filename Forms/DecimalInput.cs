using System.Globalization;

namespace GestionMsDos.Forms;

internal static class DecimalInput
{
    public static bool TryParse(TextBox input, out decimal value)
    {
        var text = input.Text
            .Replace(" ", string.Empty, StringComparison.Ordinal)
            .Replace("\u00a0", string.Empty, StringComparison.Ordinal)
            .Replace("\u202f", string.Empty, StringComparison.Ordinal)
            .Trim();
        if (text.Length == 0)
        {
            value = 0;
            return true;
        }

        var commaIndex = text.LastIndexOf(',');
        var dotIndex = text.LastIndexOf('.');
        if (commaIndex >= 0 && dotIndex >= 0)
        {
            var decimalSeparator = commaIndex > dotIndex ? ',' : '.';
            var groupingSeparator = decimalSeparator == ',' ? '.' : ',';
            text = text.Replace(groupingSeparator.ToString(), string.Empty, StringComparison.Ordinal)
                .Replace(decimalSeparator, '.');
        }
        else
        {
            text = text.Replace(',', '.');
        }

        return decimal.TryParse(
            text,
            NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
            CultureInfo.InvariantCulture,
            out value);
    }

    public static string Format(decimal value) =>
        value.ToString("0.##", CultureInfo.CurrentCulture);
}
