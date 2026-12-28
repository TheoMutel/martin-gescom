using System.Diagnostics;

// ComptaLink : à lancer sur le PC compta. Détecte une clé USB contenant des dossiers Compta_*
// créés par MARTIN GESCOM, les copie vers le dossier d'import d'Oxygène et les marque comme traités.
//
// Usage : ComptaLink [--dest <dossier>] [--run <commande avec {file}>] [--once]
//   --dest  dossier d'import (défaut : Documents\ImportOxygene)
//   --run   commande lancée pour ECRIT.CSV ({file} = chemin complet)
//   --once  traite les clés présentes puis quitte (sinon surveillance continue)

const string Prefix = "Compta_";
const string DoneMarker = ".traite";

var destination = Path.Combine(
    Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "ImportOxygene");
string? runCommand = null;
var once = false;
for (var i = 0; i < args.Length; i++)
{
    switch (args[i])
    {
        case "--dest" when i + 1 < args.Length:
            destination = args[++i];
            break;
        case "--run" when i + 1 < args.Length:
            runCommand = args[++i];
            break;
        case "--once":
            once = true;
            break;
        default:
            Console.Error.WriteLine("Argument inconnu : " + args[i]);
            return 2;
    }
}

Directory.CreateDirectory(destination);
Console.WriteLine($"ComptaLink - dossier d'import : {destination}");

do
{
    try
    {
        ProcessDrives();
    }
    catch (Exception exception)
    {
        Console.Error.WriteLine("Erreur : " + exception.Message);
    }

    if (!once)
    {
        Thread.Sleep(3000);
    }
}
while (!once);

return 0;

void ProcessDrives()
{
    foreach (var drive in DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Removable && d.IsReady))
    {
        foreach (var source in Directory.GetDirectories(drive.RootDirectory.FullName, Prefix + "*"))
        {
            if (File.Exists(Path.Combine(source, DoneMarker))
                || FindEntriesFile(source) is null)
            {
                continue;
            }

            Import(source);
        }
    }
}

void Import(string source)
{
    var target = Path.Combine(destination, Path.GetFileName(source));
    Directory.CreateDirectory(target);
    foreach (var file in Directory.GetFiles(source))
    {
        if (Path.GetFileName(file) != DoneMarker)
        {
            File.Copy(file, Path.Combine(target, Path.GetFileName(file)), overwrite: true);
        }
    }

    var sourceEntries = FindEntriesFile(source)
        ?? throw new FileNotFoundException("Aucun fichier ECRIT compatible dans " + source);
    var entries = Path.Combine(target, Path.GetFileName(sourceEntries));
    if (new FileInfo(entries).Length != new FileInfo(sourceEntries).Length)
    {
        throw new IOException("Copie incomplète de " + source);
    }

    if (!string.IsNullOrWhiteSpace(runCommand))
    {
        var command = runCommand.Replace("{file}", entries);
        using var process = Process.Start(new ProcessStartInfo("cmd.exe", "/c " + command)
        {
            UseShellExecute = false
        });
        process?.WaitForExit();
        if (process is { ExitCode: not 0 })
        {
            throw new InvalidOperationException($"La commande d'import a échoué (code {process.ExitCode}).");
        }
    }

    File.WriteAllText(Path.Combine(source, DoneMarker), DateTime.Now.ToString("s"));
    Console.WriteLine($"{DateTime.Now:T} importé : {Path.GetFileName(source)} -> {target}");
}

string? FindEntriesFile(string source)
{
    return new[] { "ECRIT.CSV", "ecritures.csv" }
        .Select(name => Path.Combine(source, name))
        .FirstOrDefault(File.Exists);
}
