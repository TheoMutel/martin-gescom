using GestionMsDos.Domain;

namespace GestionMsDos.Services;

internal static class CommercialDocumentTitleFormatter
{
    public static string GetInvoiceTitle(CommercialDocument document)
    {
        var number = document.Number;
        var separatorIndex = number.LastIndexOf('-');
        if (separatorIndex >= 0 && separatorIndex < number.Length - 1)
        {
            number = number[(separatorIndex + 1)..];
        }

        return document.IsValidated
            ? $"FACTURE N° {number}"
            : $"FACTURE BROUILLON N° {number}";
    }
}
