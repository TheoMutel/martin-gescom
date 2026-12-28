using GestionMsDos.Domain;

namespace GestionMsDos.Services;

internal static class CommercialDocumentTitleFormatter
{
    public static string CreatePreviewDraftNumber(CommercialDocumentType type)
    {
        var prefix = type switch
        {
            CommercialDocumentType.Invoice => "FA",
            CommercialDocumentType.DeliveryNote => "BL",
            CommercialDocumentType.CreditNote => "AV",
            CommercialDocumentType.Quote => "DV",
            _ => throw new ArgumentOutOfRangeException(nameof(type))
        };
        return $"BROUILLON-{prefix}-P{Guid.NewGuid():N}";
    }

    private static bool IsPreviewDraftNumber(CommercialDocument document) =>
        !document.IsValidated && document.Number.StartsWith("BROUILLON-", StringComparison.OrdinalIgnoreCase)
        && document.Number.Split('-') is [_, _, var suffix]
        && suffix.Length == 33 && suffix[0] == 'P'
        && Guid.TryParseExact(suffix[1..], "N", out _);

    public static string GetDraftDocumentNumber(CommercialDocument document)
    {
        if (document.IsValidated || IsPreviewDraftNumber(document))
        {
            return document.Number;
        }

        var typePrefix = document.Type switch
        {
            CommercialDocumentType.DeliveryNote => "BL",
            CommercialDocumentType.CreditNote => "AV",
            CommercialDocumentType.Quote => "DV",
            _ => null
        };
        var draftPrefix = typePrefix is null ? null : $"BROUILLON-{typePrefix}-";
        return draftPrefix is not null
               && document.Number.StartsWith(draftPrefix, StringComparison.OrdinalIgnoreCase)
            ? document.Number[draftPrefix.Length..]
            : document.Number;
    }

    public static string GetInvoiceTitle(CommercialDocument document)
    {
        var number = document.Number;
        if (IsPreviewDraftNumber(document))
        {
            return $"FACTURE N° {number}";
        }
        var separatorIndex = number.LastIndexOf('-');
        if (separatorIndex >= 0 && separatorIndex < number.Length - 1)
        {
            number = number[(separatorIndex + 1)..];
        }

        return $"FACTURE N° {number}";
    }
}
