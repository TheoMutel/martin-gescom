using GestionMsDos.Data;

namespace GestionMsDos.Services;

public static class UsbBackupService
{
    public static DriveInfo? FindReadyUsbDrive()
    {
        foreach (var drive in DriveInfo.GetDrives())
        {
            if (drive.DriveType == DriveType.Removable && drive.IsReady)
            {
                return drive;
            }
        }

        return null;
    }

    public static string CreateBackup(DriveInfo drive)
    {
        if (drive.DriveType != DriveType.Removable || !drive.IsReady)
        {
            throw new IOException("La clé USB n'est plus disponible.");
        }

        var directoryName = $"Sauvegarde_{DateTime.Now:yyyy-MM-dd_HH-mm-ss-fff}";
        var backupDirectory = Path.Combine(drive.RootDirectory.FullName, directoryName);
        Directory.CreateDirectory(backupDirectory);
        Database.BackupTo(Path.Combine(backupDirectory, "gestion.db"));
        return backupDirectory;
    }
}
