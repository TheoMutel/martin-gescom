using System.Globalization;
using System.Text;
using System.Text.Json;
using GestionMsDos.Data;
using GestionMsDos.Domain;

namespace GestionMsDos.Services;

public sealed class AccountingExportResult
{
    public string Directory { get; init; } = string.Empty;
    public int DocumentCount { get; init; }
    public int EntryCount { get; init; }
}

public sealed class AccountingExportService
{
    public const string FolderPrefix = "Compta_";
    public const string EntriesFileName = "ECRIT.CSV";
    public const string FecFileName = "FEC.CSV";
    public const string AccountsFileName = "COMPT.CSV";
    public const string ManifestFileName = "manifest.json";

    private static readonly string[] CsvHeaders =
    [
        "CODSOC", "CODAGE", "NUMJL", "MONNAIE_IDENT", "NUMCP", "COURS", "CSECT", "DTOPE",
        "NPIEC", "LIBEC", "MTDEB", "MTCRE", "RELET", "NIPIE", "LIBAUTO", "CB1", "CR1",
        "DE1", "ME1", "CB2", "CR2", "DE2", "ME2", "CB3", "CR3", "DE3", "ME3", "CB4",
        "CR4", "DE4", "ME4", "CB5", "CR5", "DE5", "ME5", "NIDENT", "NUMCP2"
    ];
    private static readonly string[] AccountHeaders =
    [
        "NUMCP", "CODCP", "LIBCP", "JLTRT", "CTRED", "SDFIN", "LETMA", "RABQE",
        "GQTE1", "GQTE2", "PXMQ1", "PXMQ2", "UNITE", "CRAPP", "TPTVA", "OBSCP",
        "CTYEC", "CTYPR", "ADRE1", "ADRE2", "CPOCP", "VILCP", "TELCP", "FAXCP",
        "BQECP", "AGECP", "ETABL", "GUICP", "NBQCP", "RIBCP", "COTVA", "RGPAY",
        "CDEVI", "CPOST", "CSECT", "CCRIT", "CCTRA", "CAISC", "SAANA",
        "MONNAIE_IDENT", "LIAISON_GEST", "PIBAN", "IBAN", "BIC", "NUCEE", "TYOPE",
        "NUMCP2", "LIBCP2", "REGION", "PAYS", "MOBILE", "EMAIL", "WEBCP", "COMMUNE",
        "CODE_COMMUNE", "PARTICU"
    ];
    private static readonly string[] FecHeaders =
    [
        "JournalCode", "JournalLib", "EcritureNum", "EcritureDate", "CompteNum", "CompteLib",
        "CompAuxNum", "CompAuxLib", "PieceRef", "PieceDate", "EcritureLib", "Debit", "Credit",
        "EcritureLet", "DateLet", "ValidDate", "Montantdevise", "Idevise"
    ];
    private readonly AccountingRepository _accounting = new();
    private readonly CommercialDocumentRepository _documents = new();
    private readonly VatRateRepository _vatRates = new();

    public static string ClientAccount(string clientCode)
    {
        var suffix = new string(clientCode.Trim()
            .Where(character => !char.IsWhiteSpace(character) && character is not ';' and not '\t'
                and not '\r' and not '\n').ToArray()).ToUpperInvariant();
        return suffix.StartsWith("411", StringComparison.OrdinalIgnoreCase) ? suffix : "411" + suffix;
    }

    // Écritures d'un document validé : client au débit (TTC), ventes et TVA au crédit ; inverse pour un avoir.
    public List<AccountingEntry> BuildEntries(
        CommercialDocument document,
        IReadOnlyDictionary<string, string> familyAccounts,
        IReadOnlyList<VatRateSetting> vatRates)
    {
        var sales = new SortedDictionary<string, decimal>(StringComparer.Ordinal);
        var vat = new SortedDictionary<string, decimal>(StringComparer.Ordinal);
        var missingFamilies = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var line in document.Lines)
        {
            if (line.TotalHt is not decimal totalHt)
            {
                continue;
            }

            var family = line.FamilyCode.Trim();
            if (family.Length == 0 && line.ArticleCode.Length > 0)
            {
                family = _accounting.GetArticleFamily(line.ArticleCode).Trim();
            }

            if (!familyAccounts.TryGetValue(family, out var salesAccount))
            {
                missingFamilies.Add(family.Length == 0 ? "(sans famille)" : family);
                continue;
            }

            Add(sales, salesAccount, totalHt);
            AddVat(vat, vatRates, line.VatRate ?? 0, line.TotalVat ?? 0, document.Number);
        }

        if (missingFamilies.Count > 0)
        {
            throw new InvalidOperationException(
                $"Document {document.Number} : aucun compte de vente pour la famille {string.Join(", ", missingFamilies)}.");
        }

        if (document.BillingFeeHt != 0)
        {
            Add(sales, SalesAccount.BillingFeeAccount, document.BillingFeeHt);
            AddVat(vat, vatRates, document.FeeVatRate,
                decimal.Round(document.BillingFeeHt * document.FeeVatRate / 100, 2, MidpointRounding.AwayFromZero),
                document.Number);
        }

        var isCredit = document.Type == CommercialDocumentType.CreditNote;
        var label = string.IsNullOrWhiteSpace(document.Client.Name)
            ? PieceReference(document)
            : document.Client.Name.Trim();
        var entries = new List<AccountingEntry>();
        var total = sales.Values.Sum() + vat.Values.Sum();

        entries.Add(Entry(document, ClientAccount(document.Client.Code), label, total,
            debitSide: !isCredit, isThirdParty: true));
        foreach (var (account, amount) in sales.Where(item => item.Value != 0))
        {
            entries.Add(Entry(document, account, label, amount, debitSide: isCredit));
        }

        foreach (var (account, amount) in vat.Where(item => item.Value != 0))
        {
            entries.Add(Entry(document, account, label, amount, debitSide: isCredit));
        }

        if (entries.Sum(entry => entry.Debit) != entries.Sum(entry => entry.Credit))
        {
            throw new InvalidOperationException($"Document {document.Number} : écritures déséquilibrées.");
        }

        return entries;
    }

    public AccountingExportResult Export(IReadOnlyCollection<int> documentIds, string destinationRoot)
    {
        if (documentIds.Count == 0)
        {
            throw new InvalidOperationException("Aucun document à exporter.");
        }

        var familyAccounts = _accounting.GetFamilyAccounts()
            .ToDictionary(item => item.FamilyCode, item => item.Account, StringComparer.OrdinalIgnoreCase);
        var vatRates = _vatRates.GetAll();

        var documents = documentIds.Select(_documents.GetById).OrderBy(d => d.Date).ThenBy(d => d.Number).ToList();
        var entries = new List<AccountingEntry>();
        foreach (var document in documents)
        {
            entries.AddRange(BuildEntries(document, familyAccounts, vatRates));
        }

        var directory = Path.Combine(destinationRoot, $"{FolderPrefix}{DateTime.Now:yyyy-MM-dd_HH-mm-ss}");
        System.IO.Directory.CreateDirectory(directory);
        var encoding = Encoding.Latin1;
        File.WriteAllText(Path.Combine(directory, EntriesFileName), FormatOxygeneCsv(entries), encoding);
        File.WriteAllText(Path.Combine(directory, FecFileName), FormatFec(entries), encoding);
        File.WriteAllText(Path.Combine(directory, AccountsFileName),
            FormatAccountCharacteristics(documents, entries), encoding);
        File.WriteAllText(Path.Combine(directory, ManifestFileName), JsonSerializer.Serialize(new
        {
            createdAt = DateTime.Now,
            format = "FEC + Oxygène CSV",
            files = new[] { FecFileName, EntriesFileName, AccountsFileName },
            documents = documents.Count,
            entries = entries.Count,
            from = documents.Min(d => d.Date),
            to = documents.Max(d => d.Date)
        }), Encoding.UTF8);

        _accounting.MarkExported(documentIds);
        return new AccountingExportResult
        {
            Directory = directory,
            DocumentCount = documents.Count,
            EntryCount = entries.Count
        };
    }

    public static string FormatEntries(IEnumerable<AccountingEntry> entries) => FormatOxygeneCsv(entries);

    public static string FormatFec(IEnumerable<AccountingEntry> entries)
    {
        var builder = new StringBuilder(string.Join('|', FecHeaders)).Append("\r\n");
        foreach (var entry in entries)
        {
            var row = Enumerable.Repeat(string.Empty, FecHeaders.Length).ToArray();
            row[0] = CleanFec(entry.Journal);
            row[1] = "Ventes";
            row[2] = entry.InternalPiece > 0
                ? entry.InternalPiece.ToString(CultureInfo.InvariantCulture)
                : CleanFec(entry.Piece);
            row[3] = entry.Date.ToString("yyyyMMdd", CultureInfo.InvariantCulture);
            row[4] = CleanFec(entry.Account);
            row[5] = CleanFec(FecAccountLabel(entry));
            row[8] = CleanFec(entry.Piece);
            row[9] = row[3];
            row[10] = CleanFec(entry.Label);
            row[11] = FecAmount(entry.Debit);
            row[12] = FecAmount(entry.Credit);
            row[15] = row[3];
            builder.Append(string.Join('|', row)).Append("\r\n");
        }
        return builder.ToString();
    }

    private static string FecAccountLabel(AccountingEntry entry)
    {
        if (entry.IsThirdParty)
            return entry.Label;
        if (entry.Account.StartsWith("445", StringComparison.Ordinal))
            return "TVA collectée";
        return SalesAccount.All.FirstOrDefault(account => account.Code == entry.Account)?.Label ?? entry.Account;
    }

    public static string FormatAccountCharacteristics(
        IEnumerable<CommercialDocument> documents,
        IEnumerable<AccountingEntry>? entries = null)
    {
        var clients = documents.Select(document => document.Client)
            .Where(client => !string.IsNullOrWhiteSpace(client.Code))
            .GroupBy(client => ClientAccount(client.Code), StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal);
        var accounts = entries?
            .Select(entry => entry.Account)
            .Concat(clients.Keys)
            .Where(account => !string.IsNullOrWhiteSpace(account))
            .Distinct(StringComparer.Ordinal)
            .OrderBy(account => account, StringComparer.Ordinal)
            .ToList() ?? clients.Keys.OrderBy(account => account, StringComparer.Ordinal).ToList();

        var builder = new StringBuilder(string.Join(';', AccountHeaders)).Append("\r\n");
        foreach (var account in accounts)
        {
            var label = clients.TryGetValue(account, out var client)
                ? client.Name
                : SalesAccount.All.FirstOrDefault(item => item.Code == account)?.Label
                    ?? (account.StartsWith("445", StringComparison.Ordinal) ? "TVA collectée" : account);
            var row = Enumerable.Repeat(string.Empty, AccountHeaders.Length).ToArray();
            row[0] = Clean(account);
            row[1] = Clean(label.Length <= 15 ? label : label[..15]);
            row[2] = Clean(label);
            row[4] = "N";
            row[5] = "N";
            row[36] = "N";
            if (client is not null)
            {
                row[6] = "O";
                row[18] = Clean(client.Address);
                row[20] = Clean(client.PostalCode);
                row[21] = Clean(client.City);
                row[22] = Clean(client.Phone);
                row[23] = Clean(client.Fax);
                row[42] = Clean(client.Iban);
                row[44] = Clean(client.VatNumber);
                row[50] = Clean(client.MobilePhone);
                row[51] = Clean(client.Email);
            }
            builder.Append(string.Join(';', row)).Append("\r\n");
        }
        return builder.ToString();
    }

    public static string FormatOxygeneCsv(IEnumerable<AccountingEntry> entries)
    {
        var builder = new StringBuilder(string.Join(';', CsvHeaders)).Append("\r\n");
        foreach (var entry in entries)
        {
            var row = Enumerable.Repeat(string.Empty, CsvHeaders.Length).ToArray();
            row[2] = Clean(entry.Journal);
            row[3] = "EUR";
            row[4] = Clean(entry.Account);
            row[5] = Amount(1);
            row[7] = entry.Date.ToString("yyyyMMdd", CultureInfo.InvariantCulture);
            row[8] = Clean(entry.Piece);
            row[9] = Clean(entry.Label);
            row[10] = Amount(entry.Debit);
            row[11] = Amount(entry.Credit);
            row[13] = entry.InternalPiece > 0 ? entry.InternalPiece.ToString(CultureInfo.InvariantCulture) : string.Empty;
            if (entry.IsThirdParty)
            {
                row[17] = (entry.DueDate ?? entry.Date).ToString("yyyyMMdd", CultureInfo.InvariantCulture);
                row[18] = Amount(entry.Debit + entry.Credit);
            }
            builder.Append(string.Join(';', row)).Append("\r\n");
        }

        return builder.ToString();
    }

    private static AccountingEntry Entry(
        CommercialDocument document, string account, string label, decimal amount, bool debitSide,
        bool isThirdParty = false) => new()
    {
        Journal = "VE",
        Date = document.Date,
        Piece = PieceReference(document),
        Account = account,
        Label = label,
        Debit = debitSide == (amount >= 0) ? Math.Abs(amount) : 0,
        Credit = debitSide != (amount >= 0) ? Math.Abs(amount) : 0,
        IsThirdParty = isThirdParty,
        InternalPiece = document.Id,
        DueDate = new DateTime(document.Date.Year, document.Date.Month, 1).AddMonths(2).AddDays(-1)
    };

    private static void Add(SortedDictionary<string, decimal> totals, string account, decimal amount)
    {
        totals[account] = totals.GetValueOrDefault(account) + amount;
    }

    private static void AddVat(
        SortedDictionary<string, decimal> vat,
        IReadOnlyList<VatRateSetting> vatRates,
        decimal rate,
        decimal amount,
        string number)
    {
        if (amount == 0)
        {
            return;
        }

        var setting = vatRates.FirstOrDefault(item => item.Rate == rate && item.AccountingAccount != "0");
        if (setting is null)
        {
            throw new InvalidOperationException(
                $"Document {number} : aucun compte de TVA configuré pour le taux {rate:0.##} % (F6).");
        }

        Add(vat, setting.AccountingAccount, amount);
    }

    private static string PieceReference(CommercialDocument document)
    {
        var number = document.Number.Trim();
        var parts = number.Split('-', StringSplitOptions.RemoveEmptyEntries);
        var suffix = parts.Length > 0 ? parts[^1] : number;
        return document.Type switch
        {
            CommercialDocumentType.Invoice when parts.FirstOrDefault() is { } prefix
                && prefix.Equals("FA", StringComparison.OrdinalIgnoreCase) => suffix,
            CommercialDocumentType.CreditNote when parts.FirstOrDefault() is { } prefix
                && prefix.Equals("AV", StringComparison.OrdinalIgnoreCase) => "AV" + string.Concat(parts.Skip(1)),
            _ => number
        };
    }

    private static string Amount(decimal value) =>
        value.ToString("#,0.00", CultureInfo.GetCultureInfo("fr-FR"))
            .Replace('\u00A0', ' ').Replace('\u202F', ' ');

    private static string FecAmount(decimal value) =>
        value.ToString("0.00", CultureInfo.InvariantCulture);

    private static string Clean(string value) =>
        value.Replace(';', ',').Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ').Trim();

    private static string CleanFec(string value) =>
        value.Replace('|', '/').Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ').Trim();
}
