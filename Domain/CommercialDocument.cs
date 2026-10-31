namespace GestionMsDos.Domain;

public enum CommercialDocumentType
{
    DeliveryNote,
    Invoice,
    CreditNote,
    Quote
}

public sealed class CommercialDocumentLine
{
    public string ArticleCode { get; set; } = string.Empty;
    public string FamilyCode { get; set; } = string.Empty;
    public string Designation { get; set; } = string.Empty;
    public decimal Quantity { get; set; } = 1;
    public decimal UnitPriceHt { get; set; }
    public decimal VatRate { get; set; } = 20;

    public decimal TotalHt => decimal.Round(Quantity * UnitPriceHt, 2, MidpointRounding.AwayFromZero);
    public decimal TotalVat => decimal.Round(TotalHt * VatRate / 100, 2, MidpointRounding.AwayFromZero);
    public decimal TotalTtc => TotalHt + TotalVat;
}

public sealed class CommercialDocument
{
    public int Id { get; set; }
    public CommercialDocumentType Type { get; set; }
    public string Number { get; set; } = string.Empty;
    public DateTime Date { get; set; } = DateTime.Today;
    public Client Client { get; set; } = new();
    public string PaymentTerms { get; set; } = string.Empty;
    public List<CommercialDocumentLine> Lines { get; set; } = [];
    public List<string> DeliveryNoteNumbers { get; set; } = [];
    public bool IsValidated { get; set; }
    public decimal BillingFeeHt { get; set; }
    public decimal FeeVatRate { get; set; } = 20;

    public decimal AmountSign => Type == CommercialDocumentType.CreditNote ? -1 : 1;
    public decimal TotalHt => AmountSign * (Lines.Sum(line => line.TotalHt) + BillingFeeHt);
    public decimal TotalVat => AmountSign * (
        Lines.Sum(line => line.TotalVat)
        + decimal.Round(BillingFeeHt * FeeVatRate / 100, 2, MidpointRounding.AwayFromZero));
    public decimal TotalTtc => TotalHt + TotalVat;

    public string VatRateLabel
    {
        get
        {
            var rates = Lines.Select(line => line.VatRate).Distinct().ToList();
            if (BillingFeeHt > 0 && !rates.Contains(FeeVatRate))
            {
                rates.Add(FeeVatRate);
            }
            return rates.Count == 1
                ? $"{rates[0]:0.##} %"
                : "Plusieurs taux";
        }
    }
}

public sealed class CommercialDocumentSummary
{
    public int Id { get; init; }
    public CommercialDocumentType Type { get; init; }
    public string TypeLabel => Type switch
    {
        CommercialDocumentType.Invoice => IsValidated ? "Facture" : IsInvoiceFromDeliveryNotes
            ? "Facture issue des BL" : "Facture brouillon",
        CommercialDocumentType.CreditNote => "Avoir",
        CommercialDocumentType.Quote => "Devis",
        _ => "Bon de livraison"
    };
    public string Number { get; init; } = string.Empty;
    public DateTime Date { get; init; }
    public string ClientCode { get; init; } = string.Empty;
    public string ClientName { get; init; } = string.Empty;
    public string ClientDisplay => $"{ClientCode} - {ClientName}";
    public decimal TotalHt { get; init; }
    public decimal TotalVat { get; init; }
    public decimal TotalTtc => TotalHt + TotalVat;
    public bool IsValidated { get; init; }
    public bool IsInvoiced { get; init; }
    public bool HasDraftInvoice { get; init; }
    public bool IsInvoiceFromDeliveryNotes { get; init; }
    public string StatusLabel => Type == CommercialDocumentType.Invoice
        ? IsValidated ? "Validée" : "Brouillon"
        : Type == CommercialDocumentType.DeliveryNote
            ? !IsValidated ? "Brouillon" : IsInvoiced ? "Validé" : HasDraftInvoice ? "Validé" : "Validé"
            : IsValidated ? "Validé" : "Brouillon";
}
