namespace GestionMsDos.Domain;

public sealed class DocumentOutputSettings
{
    public string FontFamily { get; set; } = "Arial";
    public decimal FontSize { get; set; } = 10;
    public Dictionary<string, DocumentTextStyle> Elements { get; set; } = new();
}

public sealed class DocumentTextStyle
{
    public string? Text { get; set; }
    public string? FontFamily { get; set; }
    public double? FontSize { get; set; }
    public bool? Bold { get; set; }
    public double OffsetX { get; set; }
    public double OffsetY { get; set; }
}
