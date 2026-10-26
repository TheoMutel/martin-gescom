namespace GestionMsDos.Domain;

public sealed class VatRateSetting
{
    public int Slot { get; set; }
    public decimal Rate { get; set; }
    public string AccountingAccount { get; set; } = "0";

    public override string ToString() => $"TVA {Slot} - {Rate:0.##} %";
}
