using System.Diagnostics;
using System.Globalization;
using System.Text;
using DriverAI.Core.Models;

namespace DriverAI.Core.Services;

public sealed class DriverStoreService
{
    public async Task<IReadOnlyList<DriverStorePackage>> GetPackagesAsync(CancellationToken ct = default)
    {
        var output = await RunPnputilEnumAsync(ct);
        var parsed = ParsePnputilOutput(output);
        return MarkOutdatedDuplicates(parsed);
    }

    public static IReadOnlyList<DriverStorePackage> MarkOutdatedDuplicates(IEnumerable<DriverStorePackage> packages)
    {
        var result = new List<DriverStorePackage>();

        var groups = packages.GroupBy(
            p => $"{p.OriginalName.ToLowerInvariant()}|{p.ProviderName.ToLowerInvariant()}");

        foreach (var group in groups)
        {
            var ordered = group
                .OrderByDescending(p => p.DriverVersion ?? new Version(0, 0))
                .ThenByDescending(p => p.DriverDate ?? DateOnly.MinValue)
                .ToList();

            for (int i = 0; i < ordered.Count; i++)
            {
                // Індекс 0 — найновіший пакет у групі, усі інші — застарілі дублікати
                result.Add(ordered[i] with { IsOutdatedDuplicate = i > 0 });
            }
        }

        return result;
    }

    public static IReadOnlyList<DriverStorePackage> ParsePnputilOutput(string output)
    {
        var list = new List<DriverStorePackage>();
        var blocks = output.Split(["\r\n\r\n", "\n\n"], StringSplitOptions.RemoveEmptyEntries);

        foreach (var block in blocks)
        {
            string? published = null, original = null, provider = null, className = null, rawVer = null;
            DateOnly? date = null;

            foreach (var rawLine in block.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
            {
                var idx = rawLine.IndexOf(':');
                if (idx <= 0) continue;

                var key = rawLine[..idx].Trim();
                var val = rawLine[(idx + 1)..].Trim();

                if (key.Contains("Published Name", StringComparison.OrdinalIgnoreCase)) published = val;
                else if (key.Contains("Original Name", StringComparison.OrdinalIgnoreCase)) original = val;
                else if (key.Contains("Provider Name", StringComparison.OrdinalIgnoreCase)) provider = val;
                else if (key.Contains("Class Name", StringComparison.OrdinalIgnoreCase)) className = val;
                else if (key.Contains("Driver Version", StringComparison.OrdinalIgnoreCase))
                {
                    // Формат pnputil: "01/15/2025 31.0.15.5123"
                    var parts = val.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                    if (parts.Length >= 2)
                    {
                        if (DateOnly.TryParse(parts[0], CultureInfo.InvariantCulture, out var parsedDate))
                            date = parsedDate;
                        rawVer = parts[1];
                    }
                    else
                    {
                        rawVer = val;
                    }
                }
            }

            if (string.IsNullOrWhiteSpace(published) || !published.EndsWith(".inf", StringComparison.OrdinalIgnoreCase))
                continue;

            Version.TryParse(rawVer, out var version);
            list.Add(new DriverStorePackage(
                PublishedName: published,
                OriginalName: original ?? published,
                ProviderName: provider ?? "Unknown",
                ClassName: className ?? "Unknown",
                DriverVersion: version,
                RawVersion: rawVer ?? "0.0.0.0",
                DriverDate: date,
                IsOutdatedDuplicate: false));
        }

        return list;
    }

    private static async Task<string> RunPnputilEnumAsync(CancellationToken ct)
    {
        using var process = new Process
        {
            StartInfo = new ProcessStartInfo
            {
                FileName = "pnputil.exe",
                Arguments = "/enum-drivers",
                RedirectStandardOutput = true,
                UseShellExecute = false,
                CreateNoWindow = true,
                StandardOutputEncoding = Encoding.UTF8
            }
        };

        process.Start();
        var output = await process.StandardOutput.ReadToEndAsync(ct);
        await process.WaitForExitAsync(ct);
        return output;
    }
}