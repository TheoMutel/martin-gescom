namespace GestionMsDos.Domain;

public enum ClientCategory
{
    Unspecified,
    Artisan,
    Particulier
}

public sealed class Client
{
    public const int MaxNewCodeLength = 13;

    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Address { get; set; } = string.Empty;
    public string PostalCode { get; set; } = string.Empty;
    public string City { get; set; } = string.Empty;
    public string Siret { get; set; } = string.Empty;
    public string VatNumber { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string Phone { get; set; } = string.Empty;
    public string MobilePhone { get; set; } = string.Empty;
    public string Fax { get; set; } = string.Empty;
    public string Contact { get; set; } = string.Empty;
    public string Iban { get; set; } = string.Empty;
    public bool ShowPrices { get; set; } = true;
    public ClientCategory Category { get; set; }
}
