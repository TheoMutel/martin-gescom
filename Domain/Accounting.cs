namespace GestionMsDos.Domain;

public sealed record SalesAccount(string Code, string Label, decimal VatRate, string Note = "")
{
    public override string ToString() => $"{Code} - {Label} (TVA {VatRate:0.##} %)";

    public static readonly IReadOnlyList<SalesAccount> All =
    [
        new("706100", "M.oeuvre / livraison / pôle", 20),
        new("707000", "Matériaux", 20),
        new("707200", "Magasin", 20),
        new("707600", "Palettes consignées", 20),
        new("707700", "Palettes rendues", 20),
        new("70612", "Marchandises & travaux / matériaux", 10, "Facture avec encart spécial")
    ];

    public const string BillingFeeAccount = "706100";
}

public sealed class FamilyAccount
{
    public string FamilyCode { get; set; } = string.Empty;
    public string Account { get; set; } = string.Empty;
}

public sealed class AccountingEntry
{
    public string Journal { get; init; } = "VE";
    public DateTime Date { get; init; }
    public string Piece { get; init; } = string.Empty;
    public string Account { get; init; } = string.Empty;
    public string Label { get; init; } = string.Empty;
    public decimal Debit { get; init; }
    public decimal Credit { get; init; }
    public bool IsThirdParty { get; init; }
    public int InternalPiece { get; init; }
    public DateTime? DueDate { get; init; }
}
