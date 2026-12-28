using System.Diagnostics;
using System.IO.Compression;
using System.Net.Http.Headers;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace GestionMsDos.Services;

public sealed record ApplicationUpdateInfo(
    Version CurrentVersion,
    Version AvailableVersion,
    string ReleaseName,
    string ReleaseNotes,
    string ReleaseUrl,
    string AssetUrl,
    string AssetName,
    string? ChecksumUrl,
    string? Sha256);

public sealed class ApplicationUpdateService : IDisposable
{
    public const string RepositoryOwner = "TheoMutel";
    public const string RepositoryName = "martin-gescom";
    private const string WindowsAssetName = "MARTIN-GESCOM-win-x64.zip";
    private const string ReleaseApiUrl =
        $"https://api.github.com/repos/{RepositoryOwner}/{RepositoryName}/releases/latest";

    private readonly HttpClient _http = new();

    public ApplicationUpdateService()
    {
        _http.DefaultRequestHeaders.UserAgent.Add(
            new ProductInfoHeaderValue("MARTIN-GESCOM", CurrentVersion.ToString()));
        _http.DefaultRequestHeaders.Accept.Add(
            new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        _http.Timeout = TimeSpan.FromSeconds(20);
    }

    public static Version CurrentVersion =>
        Assembly.GetExecutingAssembly().GetName().Version ?? new Version(0, 0, 0, 0);

    public async Task<ApplicationUpdateInfo?> CheckAsync(CancellationToken cancellationToken = default)
    {
        using var response = await _http.GetAsync(ReleaseApiUrl, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            throw new HttpRequestException(
                $"GitHub a refusé la recherche de mise à jour ({(int)response.StatusCode}).");
        }

        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        var release = await JsonSerializer.DeserializeAsync<GitHubRelease>(
            stream, cancellationToken: cancellationToken)
            ?? throw new InvalidDataException("La réponse GitHub ne contient pas de version.");
        var version = ParseReleaseVersion(release.TagName);
        if (version <= CurrentVersion)
            return null;

        var asset = release.Assets.FirstOrDefault(item =>
            string.Equals(item.Name, WindowsAssetName, StringComparison.OrdinalIgnoreCase));
        var checksum = release.Assets.FirstOrDefault(item =>
            string.Equals(item.Name, $"{WindowsAssetName[..^4]}.sha256",
                StringComparison.OrdinalIgnoreCase));
        if (asset is null || string.IsNullOrWhiteSpace(asset.DownloadUrl))
        {
            throw new FileNotFoundException(
                $"La version {version} ne contient pas l'archive {WindowsAssetName}.");
        }

        var digest = NormalizeSha256(asset.Digest);
        return new ApplicationUpdateInfo(
            CurrentVersion,
            version,
            release.Name ?? release.TagName,
            release.Body ?? "Aucune note de version.",
            release.HtmlUrl ?? $"https://github.com/{RepositoryOwner}/{RepositoryName}/releases/latest",
            asset.DownloadUrl,
            asset.Name,
            checksum?.DownloadUrl,
            digest);
    }

    public async Task<string> PrepareAndLaunchAsync(
        ApplicationUpdateInfo update,
        CancellationToken cancellationToken = default)
    {
        var executable = Environment.ProcessPath
            ?? throw new InvalidOperationException("Le chemin de l'application est introuvable.");
        var applicationDirectory = Path.GetDirectoryName(executable)
            ?? throw new InvalidOperationException("Le dossier de l'application est introuvable.");
        EnsureWritableDirectory(applicationDirectory);

        var staging = Path.Combine(Path.GetTempPath(),
            $"martin-gescom-update-{update.AvailableVersion}-{Guid.NewGuid():N}");
        Directory.CreateDirectory(staging);
        try
        {
            var archivePath = Path.Combine(staging, update.AssetName);
            await DownloadAsync(update.AssetUrl, archivePath, cancellationToken);
            var expectedDigest = update.Sha256;
            if (string.IsNullOrWhiteSpace(expectedDigest) && !string.IsNullOrWhiteSpace(update.ChecksumUrl))
                expectedDigest = NormalizeSha256(await _http.GetStringAsync(
                    update.ChecksumUrl, cancellationToken));
            if (string.IsNullOrWhiteSpace(expectedDigest))
            {
                throw new InvalidDataException(
                    "La version publiée ne contient pas d'empreinte SHA-256 valide.");
            }
            await using var archiveStream = File.OpenRead(archivePath);
            var actualDigest = Convert.ToHexString(await SHA256.HashDataAsync(
                archiveStream, cancellationToken));
            if (!string.Equals(actualDigest, expectedDigest, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidDataException(
                    "Le fichier téléchargé a échoué au contrôle d'intégrité SHA-256.");
            }

            var extracted = Path.Combine(staging, "application");
            ZipFile.ExtractToDirectory(archivePath, extracted);
            var newExecutable = Directory.EnumerateFiles(
                    extracted, "MARTIN GESCOM.exe", SearchOption.AllDirectories)
                .SingleOrDefault();
            if (newExecutable is null)
            {
                throw new FileNotFoundException(
                    "L'archive de mise à jour ne contient pas MARTIN GESCOM.exe.");
            }

            var script = CreateUpdaterScript(staging, executable, newExecutable);
            Process.Start(new ProcessStartInfo("cmd.exe", $"/c \"\"{script}\"\"")
            {
                WorkingDirectory = staging,
                UseShellExecute = false,
                CreateNoWindow = true
            });
            return staging;
        }
        catch
        {
            TryDeleteDirectory(staging);
            throw;
        }
    }

    private async Task DownloadAsync(
        string url, string destination, CancellationToken cancellationToken)
    {
        using var response = await _http.GetAsync(
            url, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        response.EnsureSuccessStatusCode();
        await using var source = await response.Content.ReadAsStreamAsync(cancellationToken);
        await using var target = new FileStream(
            destination, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, true);
        await source.CopyToAsync(target, cancellationToken);
    }

    internal static Version ParseReleaseVersion(string tag)
    {
        var value = tag.Trim();
        if (value.StartsWith('v') || value.StartsWith('V'))
            value = value[1..];
        return Version.TryParse(value, out var version)
            ? version
            : throw new InvalidDataException($"La version GitHub « {tag} » est invalide.");
    }

    internal static string? NormalizeSha256(string? digest)
    {
        if (string.IsNullOrWhiteSpace(digest))
            return null;
        var value = digest.Trim().Split((char[]?)null,
            StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? string.Empty;
        if (value.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase))
            value = value[7..];
        return value.Length == 64 && value.All(Uri.IsHexDigit) ? value.ToUpperInvariant() : null;
    }

    private static string CreateUpdaterScript(
        string staging, string executable, string newExecutable)
    {
        var backupDirectory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "GestionMsDos", "update-backup");
        var scriptPath = Path.Combine(staging, "update.cmd");
        var backupExecutable = Path.Combine(backupDirectory, "MARTIN GESCOM.exe");
        var pid = Environment.ProcessId;
        var content = $$"""
            @echo off
            setlocal EnableExtensions
            set "PID={{pid}}"
            set "TARGET={{EscapeBatchValue(executable)}}"
            set "UPDATE={{EscapeBatchValue(newExecutable)}}"
            set "BACKUP={{EscapeBatchValue(backupExecutable)}}"
            set "BACKUPDIR={{EscapeBatchValue(backupDirectory)}}"

            :wait
            tasklist /FI "PID eq %PID%" /NH 2>nul | find "%PID%" >nul
            if not errorlevel 1 (
              >nul timeout /t 1 /nobreak
              goto wait
            )

            if not exist "%UPDATE%" goto fail
            if not exist "%BACKUPDIR%" mkdir "%BACKUPDIR%"
            if exist "%BACKUP%" del /q "%BACKUP%" >nul 2>&1
            copy /y "%TARGET%" "%BACKUP%" >nul
            copy /y "%UPDATE%" "%TARGET%.new" >nul
            if errorlevel 1 goto fail
            move /y "%TARGET%.new" "%TARGET%" >nul
            if errorlevel 1 goto fail
            start "" "%TARGET%"
            >nul timeout /t 5 /nobreak
            tasklist /FI "IMAGENAME eq MARTIN GESCOM.exe" /NH 2>nul | find /I "MARTIN GESCOM.exe" >nul
            if errorlevel 1 goto rollback
            rd /s /q "{{EscapeBatchValue(staging)}}" >nul 2>&1
            exit /b 0

            :rollback
            if exist "%BACKUP%" (
              copy /y "%BACKUP%" "%TARGET%" >nul
              start "" "%TARGET%"
            )
            msg * "La mise à jour de MARTIN GESCOM a échoué. L’ancienne version a été restaurée."
            exit /b 1

            :fail
            if exist "%BACKUP%" if not exist "%TARGET%" copy /y "%BACKUP%" "%TARGET%" >nul
            msg * "La mise à jour de MARTIN GESCOM a échoué. L’ancienne version est conservée dans le dossier de sauvegarde."
            exit /b 1
            """;
        File.WriteAllText(scriptPath, content, Encoding.Latin1);
        return scriptPath;
    }

    private static string EscapeBatchValue(string value) =>
        value.Replace("\"", "\"\"", StringComparison.Ordinal);

    private static void EnsureWritableDirectory(string directory)
    {
        var probe = Path.Combine(directory, $".update-probe-{Guid.NewGuid():N}");
        try
        {
            File.WriteAllText(probe, string.Empty);
        }
        catch (Exception exception) when (
            exception is IOException or UnauthorizedAccessException)
        {
            throw new InvalidOperationException(
                "Le dossier de l'application n'autorise pas la mise à jour automatique. " +
                "Déplacez l'application dans un dossier utilisateur modifiable ou lancez-la avec les droits requis.",
                exception);
        }
        finally
        {
            if (File.Exists(probe))
                File.Delete(probe);
        }
    }

    private static void TryDeleteDirectory(string path)
    {
        try
        {
            if (Directory.Exists(path))
                Directory.Delete(path, recursive: true);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    public void Dispose() => _http.Dispose();

    private sealed class GitHubRelease
    {
        [JsonPropertyName("tag_name")]
        public string TagName { get; init; } = string.Empty;
        [JsonPropertyName("name")]
        public string? Name { get; init; }
        [JsonPropertyName("body")]
        public string? Body { get; init; }
        [JsonPropertyName("html_url")]
        public string? HtmlUrl { get; init; }
        [JsonPropertyName("assets")]
        public List<GitHubAsset> Assets { get; init; } = [];
    }

    private sealed class GitHubAsset
    {
        [JsonPropertyName("name")]
        public string Name { get; init; } = string.Empty;
        [JsonPropertyName("browser_download_url")]
        public string DownloadUrl { get; init; } = string.Empty;
        [JsonPropertyName("digest")]
        public string? Digest { get; init; }
    }
}
