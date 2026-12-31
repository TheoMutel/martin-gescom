using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace OxygeneUsbImport;

internal sealed record ExportBatch(string DirectoryPath, DateTime LastWriteTime)
{
    public override string ToString() =>
        $"{Path.GetFileName(DirectoryPath)}  -  {LastWriteTime:dd/MM/yyyy HH:mm}";
}

internal static class OxygeneTransfer
{
    public const string SourceFileName = "FEC.CSV";
    public const string LegacySourceFileName = "ECRIT.CSV";
    public const string AccountsFileName = "COMPT.CSV";
    public const string DoneMarker = ".traite";

    public static List<ExportBatch> FindPendingExports(string executableDirectory)
    {
        var roots = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (Directory.Exists(executableDirectory))
            roots.Add(Path.GetFullPath(executableDirectory));
        var driveRoot = Path.GetPathRoot(Path.GetFullPath(executableDirectory));
        if (!string.IsNullOrWhiteSpace(driveRoot))
            roots.Add(driveRoot);
        var parent = Directory.GetParent(executableDirectory);
        if (parent is not null)
            roots.Add(parent.FullName);

        var batches = new List<ExportBatch>();
        foreach (var root in roots)
        {
            foreach (var directory in Directory.EnumerateDirectories(root, "Compta_*", SearchOption.TopDirectoryOnly))
            {
                if (File.Exists(Path.Combine(directory, DoneMarker))
                    || (!File.Exists(Path.Combine(directory, SourceFileName))
                        && !File.Exists(Path.Combine(directory, LegacySourceFileName))))
                    continue;
                var directoryPath = Path.GetFullPath(directory);
                batches.Add(new ExportBatch(directoryPath, Directory.GetLastWriteTime(directoryPath)));
            }
        }

        return batches
            .DistinctBy(batch => batch.DirectoryPath, StringComparer.OrdinalIgnoreCase)
            .OrderByDescending(batch => batch.LastWriteTime)
            .ToList();
    }

    public static string GetFecPath(string sourceDirectory)
    {
        if (!Directory.Exists(sourceDirectory))
            throw new DirectoryNotFoundException("Le dossier d'export de la clé USB est introuvable.");
        var sourceFile = Path.Combine(sourceDirectory, SourceFileName);
        if (File.Exists(Path.Combine(sourceDirectory, DoneMarker)))
            throw new InvalidOperationException("Ce lot a déjà été envoyé à Oxygène.");
        if (!File.Exists(sourceFile))
        {
            var legacyFile = Path.Combine(sourceDirectory, LegacySourceFileName);
            if (!File.Exists(legacyFile))
                throw new FileNotFoundException(
                    "Le dossier ne contient ni FEC.CSV ni ECRIT.CSV.", sourceFile);
            File.WriteAllText(sourceFile, ConvertLegacyCsvToFec(legacyFile), Encoding.Latin1);
        }
        return sourceFile;
    }

    public static string ConvertLegacyCsvToFec(string ecritPath)
    {
        var lines = File.ReadAllLines(ecritPath, Encoding.Latin1);
        if (lines.Length == 0)
            throw new InvalidDataException("ECRIT.CSV est vide.");
        var header = lines[0].Split(';');
        if (header.Length != 37)
            throw new InvalidDataException("ECRIT.CSV n'utilise pas le format Oxygène à 37 colonnes.");

        int Column(string name)
        {
            var index = Array.IndexOf(header, name);
            if (index < 0)
                throw new InvalidDataException($"La colonne {name} est absente de ECRIT.CSV.");
            return index;
        }

        var journal = Column("NUMJL");
        var account = Column("NUMCP");
        var date = Column("DTOPE");
        var piece = Column("NPIEC");
        var label = Column("LIBEC");
        var debit = Column("MTDEB");
        var credit = Column("MTCRE");
        var internalPiece = Column("NIPIE");
        var output = new StringBuilder(
            "JournalCode|JournalLib|EcritureNum|EcritureDate|CompteNum|CompteLib|CompAuxNum|" +
            "CompAuxLib|PieceRef|PieceDate|EcritureLib|Debit|Credit|EcritureLet|DateLet|" +
            "ValidDate|Montantdevise|Idevise\r\n");
        foreach (var line in lines.Skip(1))
        {
            if (string.IsNullOrWhiteSpace(line))
                continue;
            var source = line.Split(';');
            if (source.Length != 37)
                throw new InvalidDataException(
                    $"Une ligne de ECRIT.CSV contient {source.Length} colonnes au lieu de 37.");
            var row = Enumerable.Repeat(string.Empty, 18).ToArray();
            row[0] = Clean(source[journal]);
            row[1] = "Ventes";
            row[2] = Clean(string.IsNullOrWhiteSpace(source[internalPiece])
                ? source[piece] : source[internalPiece]);
            row[3] = ParseDate(source[date]);
            row[4] = Clean(source[account]);
            row[5] = Clean(source[account]);
            row[8] = Clean(source[piece]);
            row[9] = row[3];
            row[10] = Clean(source[label]);
            row[11] = FecAmount(source[debit]);
            row[12] = FecAmount(source[credit]);
            row[15] = row[3];
            output.Append(string.Join('|', row)).Append("\r\n");
        }
        return output.ToString();
    }

    private static string ParseDate(string value)
    {
        var text = value.Trim();
        if (DateTime.TryParseExact(text, "yyyyMMdd", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out var date))
            return date.ToString("yyyyMMdd", CultureInfo.InvariantCulture);
        throw new InvalidDataException($"Date invalide dans ECRIT.CSV : « {value} ».");
    }

    private static string FecAmount(string value)
    {
        var text = value.Trim().Replace(" ", string.Empty).Replace('\u00A0', ' ')
            .Replace(" ", string.Empty).Replace(',', '.');
        if (!decimal.TryParse(text, NumberStyles.Number, CultureInfo.InvariantCulture, out var amount))
            throw new InvalidDataException($"Montant invalide dans ECRIT.CSV : « {value} ».");
        return amount.ToString("0.00", CultureInfo.InvariantCulture);
    }

    private static string Clean(string value) =>
        value.Replace('|', '/').Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ').Trim();

    public static string? GetAccountsCsvPath(string sourceDirectory)
    {
        if (!Directory.Exists(sourceDirectory))
            return null;
        var path = Path.Combine(sourceDirectory, AccountsFileName);
        if (File.Exists(path))
            return path;
        var legacyPath = Path.Combine(sourceDirectory, "CARACTERISTIQUES_COMPTES.CSV");
        return File.Exists(legacyPath) ? legacyPath : null;
    }

    public static void MarkProcessed(string sourceDirectory)
    {
        var marker = Path.Combine(sourceDirectory, DoneMarker);
        var temporaryMarker = Path.Combine(
            sourceDirectory, $".{DoneMarker}.{Guid.NewGuid():N}.tmp");
        try
        {
            File.WriteAllText(temporaryMarker, DateTime.Now.ToString("O"));
            File.Move(temporaryMarker, marker);
        }
        finally
        {
            if (File.Exists(temporaryMarker))
                File.Delete(temporaryMarker);
        }
    }
}
