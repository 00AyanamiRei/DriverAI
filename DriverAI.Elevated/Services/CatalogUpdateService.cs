using System.Diagnostics;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using DriverAI.Core.Models;
using OperationProgress = DriverAI.Core.Ipc.OperationProgress;

namespace DriverAI.Elevated.Services;

[SupportedOSPlatform("windows")]
public sealed class CatalogUpdateService
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromMinutes(5) };

    public async Task<UpdateInstallResult> InstallFromCatalogAsync(
        DriverUpdateInfo update,
        IProgress<OperationProgress>? progress = null,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(update.DownloadUrl) ||
            !Uri.TryCreate(update.DownloadUrl, UriKind.Absolute, out var uri) ||
            uri.Scheme != Uri.UriSchemeHttps)
        {
            return new UpdateInstallResult(update.UpdateId, false, false, "Invalid or non-HTTPS download URL.");
        }

        var workDir = Path.Combine(Path.GetTempPath(), $"DriverAI_Cat_{Guid.NewGuid():N}");
        var cabPath = Path.Combine(workDir, "update.cab");
        var extractDir = Path.Combine(workDir, "extracted");

        try
        {
            Directory.CreateDirectory(workDir);
            Directory.CreateDirectory(extractDir);

            // 1. Завантаження .cab
            progress?.Report(new OperationProgress(15, $"Downloading {update.Title} from Catalog..."));
            await using (var responseStream = await Http.GetStreamAsync(uri, ct))
            await using (var fileStream = File.Create(cabPath))
            {
                await responseStream.CopyToAsync(fileStream, ct);
            }

            // 2. Перевірка SHA-256 (якщо задано)
            if (!string.IsNullOrWhiteSpace(update.ExpectedSha256))
            {
                progress?.Report(new OperationProgress(35, "Verifying SHA-256 checksum..."));
                await using var fs = File.OpenRead(cabPath);
                var hashBytes = await SHA256.HashDataAsync(fs, ct);
                var actualSha256 = Convert.ToHexString(hashBytes);

                if (!string.Equals(actualSha256, update.ExpectedSha256.Trim(), StringComparison.OrdinalIgnoreCase))
                {
                    return new UpdateInstallResult(update.UpdateId, false, false, "SHA-256 checksum mismatch.");
                }
            }

            // 3. Розпакування .cab через expand.exe
            progress?.Report(new OperationProgress(50, "Extracting .cab package..."));
            var (expandCode, _, expandErr) = await RunProcessAsync(
                "expand.exe",
                $"\"{cabPath}\" -F:* \"{extractDir}\"",
                ct);

            if (expandCode != 0)
            {
                return new UpdateInstallResult(update.UpdateId, false, false, $"CAB extraction failed: {expandErr}");
            }

            // 4. Перевірка .cat файлу та його підпису
            progress?.Report(new OperationProgress(65, "Verifying .cat digital signature..."));
            var catFiles = Directory.GetFiles(extractDir, "*.cat", SearchOption.AllDirectories);
            if (catFiles.Length == 0)
            {
                return new UpdateInstallResult(update.UpdateId, false, false, "No .cat catalog file found in package.");
            }

            if (!HasValidSignature(catFiles[0]))
            {
                return new UpdateInstallResult(update.UpdateId, false, false, "Catalog (.cat) signature is missing or invalid.");
            }

            // 5. Інсталяція через pnputil /add-driver
            progress?.Report(new OperationProgress(80, "Installing driver via pnputil..."));
            var infPattern = Path.Combine(extractDir, "*.inf");
            var (pnpCode, pnpOut, pnpErr) = await RunProcessAsync(
                "pnputil.exe",
                $"/add-driver \"{infPattern}\" /subdirs /install",
                ct);

            var rebootRequired = pnpCode == 3010 ||
                                 pnpOut.Contains("reboot", StringComparison.OrdinalIgnoreCase);

            var success = pnpCode is 0 or 3010;
            progress?.Report(new OperationProgress(100, success ? "Driver installed." : "Installation failed."));

            return success
                ? new UpdateInstallResult(update.UpdateId, true, rebootRequired)
                : new UpdateInstallResult(update.UpdateId, false, false, string.IsNullOrWhiteSpace(pnpErr) ? pnpOut : pnpErr);
        }
        finally
        {
            try
            {
                if (Directory.Exists(workDir))
                    Directory.Delete(workDir, recursive: true);
            }
            catch
            {
                // Ігноруємо помилки очищення тимчасової папки
            }
        }
    }

    private static bool HasValidSignature(string catFilePath)
    {
        try
        {
#pragma warning disable SYSLIB0057
            using var cert = new X509Certificate2(X509Certificate.CreateFromSignedFile(catFilePath));
#pragma warning restore SYSLIB0057
            using var chain = new X509Chain();
            chain.ChainPolicy.RevocationMode = X509RevocationMode.Online;
            return chain.Build(cert);
        }
        catch
        {
            return false;
        }
    }

    private static async Task<(int ExitCode, string Output, string Error)> RunProcessAsync(
        string fileName,
        string arguments,
        CancellationToken ct)
    {
        using var process = new Process
        {
            StartInfo = new ProcessStartInfo
            {
                FileName = fileName,
                Arguments = arguments,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
                StandardOutputEncoding = Encoding.UTF8
            }
        };

        process.Start();
        var output = await process.StandardOutput.ReadToEndAsync(ct);
        var error = await process.StandardError.ReadToEndAsync(ct);
        await process.WaitForExitAsync(ct);

        return (process.ExitCode, output.Trim(), error.Trim());
    }

    public async Task<IReadOnlyList<DriverUpdateInfo>> SearchCatalogAsync(
        string query,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(query))
            return [];

        var searchUrl = $"https://www.catalog.update.microsoft.com/Search.aspx?q={Uri.EscapeDataString(query)}";
        var html = await Http.GetStringAsync(searchUrl, ct);

        // Витягуємо (UpdateId, Title) з рядків результатів
        var rowMatches = System.Text.RegularExpressions.Regex.Matches(
            html,
            @"goToDetails\([""']([a-f0-9-]{36})[""']\)\s*;[^>]*>([^<]+)<",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase);

        var results = new List<DriverUpdateInfo>();
        foreach (System.Text.RegularExpressions.Match match in rowMatches.Take(5))
        {
            ct.ThrowIfCancellationRequested();
            var updateId = match.Groups[1].Value;
            var title = System.Net.WebUtility.HtmlDecode(match.Groups[2].Value.Trim());

            var downloadUrl = await ResolveCabUrlAsync(updateId, ct);
            if (downloadUrl is null)
                continue;

            results.Add(new DriverUpdateInfo(
                UpdateId: updateId,
                Title: title,
                DriverManufacturer: null,
                DriverModel: null,
                DriverVersion: null,
                DriverDate: null,
                HardwareId: query,
                SizeBytes: null,
                Source: UpdateSource.MicrosoftUpdateCatalog,
                DownloadUrl: downloadUrl));
        }

        return results;
    }

    private static async Task<string?> ResolveCabUrlAsync(string updateId, CancellationToken ct)
    {
        var payload = $"[{{\"size\":0,\"languages\":\"\",\"uidInfo\":\"{updateId}\",\"updateID\":\"{updateId}\"}}]";
        using var content = new FormUrlEncodedContent([new KeyValuePair<string, string>("updateIDs", payload)]);

        using var response = await Http.PostAsync("https://www.catalog.update.microsoft.com/DownloadDialog.aspx", content, ct);
        if (!response.IsSuccessStatusCode)
            return null;

        var dialogHtml = await response.Content.ReadAsStringAsync(ct);
        var urlMatch = System.Text.RegularExpressions.Regex.Match(
            dialogHtml,
            @"downloadInformation\[\d+\]\.files\[\d+\]\.url\s*=\s*'([^']+\.cab)'",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase);

        return urlMatch.Success ? urlMatch.Groups[1].Value : null;
    }
}