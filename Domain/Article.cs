namespace GestionMsDos.Domain;

public sealed class Article
{
    public string Code { get; set; } = string.Empty;
    public string FamilyCode { get; set; } = string.Empty;
    public string Barcode { get; set; } = string.Empty;
    public string Designation { get; set; } = string.Empty;
    public string Notes { get; set; } = string.Empty;
    public decimal Price0 { get; set; }
    public decimal Price1 { get; set; }
    public decimal Price2 { get; set; }
    public decimal Price3 { get; set; }
    public decimal Price4 { get; set; }
    public decimal Price5 { get; set; }
}
