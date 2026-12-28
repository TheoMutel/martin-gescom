using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace OxygeneUsbImport;

internal sealed record ExportBatch(string DirectoryPath, DateTime LastWriteTime)
{
    public override string ToString() =>
        $"{Path.GetFileName(DirectoryPath)}  -  {LastWriteTime:dd/MM/yyyy HH:mm}";
}

internal static class OxygeneTransfer
{
    public const string SourceFileName = "ECRIT.CSV";
    public const string AccountsFileName = "CARACTERISTIQUES_COMPTES.CSV";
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
                    || !File.Exists(Path.Combine(directory, SourceFileName)))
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

    public static string GetCsvPath(string sourceDirectory)
    {
        if (!Directory.Exists(sourceDirectory))
            throw new DirectoryNotFoundException("Le dossier d'export de la clé USB est introuvable.");
        var sourceFile = Path.Combine(sourceDirectory, SourceFileName);
        if (!File.Exists(sourceFile))
            throw new FileNotFoundException("Le dossier ne contient pas ECRIT.CSV.", sourceFile);
        if (File.Exists(Path.Combine(sourceDirectory, DoneMarker)))
            throw new InvalidOperationException("Ce lot a déjà été envoyé à Oxygène.");
        return sourceFile;
    }

    public static string? GetAccountsCsvPath(string sourceDirectory)
    {
        if (!Directory.Exists(sourceDirectory))
            return null;
        var path = Path.Combine(sourceDirectory, AccountsFileName);
        return File.Exists(path) ? path : null;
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
