using System.Diagnostics;
using System.Globalization;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.Json;

namespace FireDrop.Core;

public sealed record GitHubRelease(
    string Version,
    string AssetName,
    string DownloadUrl,
    long Size,
    string ExpectedSha256);

/// <summary>Checks the official GitHub release and downloads only checksum-verified builds.</summary>
public static class GitHubUpdate
{
    private const string LatestReleaseUrl = "https://api.github.com/repos/ArhonTs/FireDrop/releases/latest";

    private static readonly HttpClient Http = CreateClient();

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromMinutes(30) };
        client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("FireDrop-Windows", TransferServer.Version));
        client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        client.DefaultRequestHeaders.Add("X-GitHub-Api-Version", "2022-11-28");
        return client;
    }

    public static Version? ParseVersion(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var value = text.Trim();
        if (value.StartsWith('v') || value.StartsWith('V')) value = value[1..];
        var suffix = value.IndexOfAny(new[] { '-', '+' });
        if (suffix >= 0) value = value[..suffix];
        var segments = value.Split('.');
        if (segments.Length is < 2 or > 4) return null;

        var parts = new int[4];
        for (var i = 0; i < segments.Length; i++)
        {
            if (!int.TryParse(segments[i], NumberStyles.None, CultureInfo.InvariantCulture, out parts[i]))
                return null;
        }
        return new Version(parts[0], parts[1], parts[2], parts[3]);
    }

    public static bool IsNewer(string? candidate, string? current)
    {
        var candidateVersion = ParseVersion(candidate);
        var currentVersion = ParseVersion(current);
        return candidateVersion is not null && currentVersion is not null && candidateVersion > currentVersion;
    }

    public static string? ParseSha256Sums(string text, string assetName)
    {
        foreach (var rawLine in text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = rawLine.Trim().Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 2) continue;
            var name = parts[^1].TrimStart('*');
            if (!name.Equals(assetName, StringComparison.OrdinalIgnoreCase)) continue;
            return IsSha256(parts[0]) ? parts[0].ToLowerInvariant() : null;
        }
        return null;
    }

    public static async Task<GitHubRelease?> FindLatestAsync(
        string currentVersion,
        string assetName,
        CancellationToken cancellationToken)
    {
        using var response = await Http.GetAsync(LatestReleaseUrl, cancellationToken);
        response.EnsureSuccessStatusCode();
        await using var body = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var json = await JsonDocument.ParseAsync(body, cancellationToken: cancellationToken);
        var root = json.RootElement;
        var version = root.GetProperty("tag_name").GetString() ?? string.Empty;
        if (!IsNewer(version, currentVersion)) return null;

        var assets = root.GetProperty("assets").EnumerateArray().ToArray();
        JsonElement? selected = null;
        JsonElement? sums = null;
        foreach (var asset in assets)
        {
            var name = asset.GetProperty("name").GetString() ?? string.Empty;
            if (name.Equals(assetName, StringComparison.OrdinalIgnoreCase)) selected = asset;
            if (name.Equals("SHA256SUMS.txt", StringComparison.OrdinalIgnoreCase)) sums = asset;
        }
        if (selected is null) throw new InvalidDataException($"Release asset not found: {assetName}");

        var assetValue = selected.Value;
        var expectedHash = NormalizeDigest(assetValue.TryGetProperty("digest", out var digest)
            ? digest.GetString()
            : null);
        if (expectedHash is null && sums is not null)
        {
            var sumsUrl = sums.Value.GetProperty("browser_download_url").GetString();
            if (!string.IsNullOrWhiteSpace(sumsUrl))
            {
                var sumsText = await Http.GetStringAsync(sumsUrl, cancellationToken);
                expectedHash = ParseSha256Sums(sumsText, assetName);
            }
        }
        if (expectedHash is null) throw new InvalidDataException("Release checksum is missing");

        var parsedVersion = ParseVersion(version);
        var normalizedVersion = parsedVersion is null
            ? version.TrimStart('v', 'V')
            : parsedVersion.Revision != 0 ? parsedVersion.ToString(4) : parsedVersion.ToString(3);
        return new GitHubRelease(
            normalizedVersion,
            assetName,
            assetValue.GetProperty("browser_download_url").GetString() ?? throw new InvalidDataException("Download URL is missing"),
            assetValue.TryGetProperty("size", out var size) ? size.GetInt64() : 0,
            expectedHash);
    }

    public static async Task<string> DownloadAsync(
        GitHubRelease release,
        IProgress<(long Received, long Total)>? progress,
        CancellationToken cancellationToken)
    {
        var directory = Path.Combine(AppPaths.DataDirectory, "updates");
        Directory.CreateDirectory(directory);
        var finalPath = Path.Combine(directory, release.AssetName);
        var partialPath = finalPath + ".download";
        File.Delete(partialPath);

        try
        {
            using var response = await Http.GetAsync(release.DownloadUrl, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            response.EnsureSuccessStatusCode();
            await using var source = await response.Content.ReadAsStreamAsync(cancellationToken);
            await using var target = new FileStream(partialPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1024 * 128, true);
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            var buffer = new byte[1024 * 128];
            long received = 0;
            while (true)
            {
                var read = await source.ReadAsync(buffer, cancellationToken);
                if (read == 0) break;
                await target.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
                hash.AppendData(buffer, 0, read);
                received += read;
                progress?.Report((received, release.Size));
            }

            await target.FlushAsync(cancellationToken);
            target.Dispose();
            if (release.Size > 0 && received != release.Size)
                throw new InvalidDataException($"Unexpected download size: {received} instead of {release.Size}");
            var actualHash = Convert.ToHexString(hash.GetHashAndReset()).ToLowerInvariant();
            if (!actualHash.Equals(release.ExpectedSha256, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Downloaded file checksum does not match the release");

            File.Delete(finalPath);
            File.Move(partialPath, finalPath);
            return finalPath;
        }
        catch
        {
            try { File.Delete(partialPath); } catch { }
            throw;
        }
    }

    public static void StartWindowsInstaller(string downloadedFile, string version)
    {
        var target = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(target) || !target.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("The running executable path is unavailable");

        var directory = Path.GetDirectoryName(downloadedFile) ?? throw new InvalidOperationException("Update directory is unavailable");
        var scriptPath = Path.Combine(directory, $"apply-{version}.ps1");
        File.WriteAllText(scriptPath, InstallerScript);
        var start = new ProcessStartInfo
        {
            FileName = "powershell.exe",
            UseShellExecute = false,
            CreateNoWindow = true,
            WindowStyle = ProcessWindowStyle.Hidden,
            WorkingDirectory = directory,
        };
        foreach (var argument in new[]
                 {
                     "-NoProfile", "-ExecutionPolicy", "Bypass", "-File", scriptPath,
                     "-ProcessId", Environment.ProcessId.ToString(CultureInfo.InvariantCulture),
                     "-Source", downloadedFile, "-Target", target,
                 })
        {
            start.ArgumentList.Add(argument);
        }
        if (Process.Start(start) is null)
            throw new InvalidOperationException("Could not start the update helper");
    }

    private static string? NormalizeDigest(string? digest)
    {
        if (string.IsNullOrWhiteSpace(digest)) return null;
        var value = digest.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase) ? digest[7..] : digest;
        return IsSha256(value) ? value.ToLowerInvariant() : null;
    }

    private static bool IsSha256(string value) =>
        value.Length == 64 && value.All(Uri.IsHexDigit);

    private const string InstallerScript = @"param(
    [int]$ProcessId,
    [string]$Source,
    [string]$Target
)
$ErrorActionPreference = 'Stop'
try { Wait-Process -Id $ProcessId -Timeout 120 -ErrorAction SilentlyContinue } catch {}
$backup = $Target + '.firedrop-backup'
for ($attempt = 0; $attempt -lt 60; $attempt++) {
    try {
        if (Test-Path -LiteralPath $Target) {
            Copy-Item -LiteralPath $Target -Destination $backup -Force
        }
        Copy-Item -LiteralPath $Source -Destination $Target -Force
        Start-Process -FilePath $Target
        Remove-Item -LiteralPath $backup -Force -ErrorAction SilentlyContinue
        Remove-Item -LiteralPath $Source -Force -ErrorAction SilentlyContinue
        Remove-Item -LiteralPath $MyInvocation.MyCommand.Path -Force -ErrorAction SilentlyContinue
        exit 0
    } catch {
        Start-Sleep -Seconds 1
    }
}
try {
    if (Test-Path -LiteralPath $backup) {
        Copy-Item -LiteralPath $backup -Destination $Target -Force
    }
} catch {}
exit 1
";
}
