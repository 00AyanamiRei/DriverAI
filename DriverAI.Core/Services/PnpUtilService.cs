using System.Diagnostics;
using System.Text;
using System.Xml.Linq;
using DriverAI.Core.Models;

namespace DriverAI.Core.Services;

public sealed class PnpUtilService
{
    public async Task<IReadOnlyList<DriverPackageInfo>> GetThirdPartyDriversAsync(CancellationToken ct = default)
    {
        using var process = new Process
        {
            StartInfo = new ProcessStartInfo
            {
                FileName = "pnputil.exe",
                Arguments = "/enum-drivers /format xml",
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
                StandardOutputEncoding = Encoding.UTF8
            }
        };

        process.Start();
        var xmlOutput = await process.StandardOutput.ReadToEndAsync(ct);
        await process.WaitForExitAsync(ct);

        if (process.ExitCode != 0 || string.IsNullOrWhiteSpace(xmlOutput))
            return [];

        return ParseDriversXml(xmlOutput);
    }

    public static IReadOnlyList<DriverPackageInfo> ParseDriversXml(string xmlContent)
    {
        var doc = XDocument.Parse(xmlContent);
        var drivers = new List<DriverPackageInfo>();

        foreach (var node in doc.Descendants("Driver"))
        {
            var publishedName = node.Element("PublishedName")?.Value?.Trim() ?? string.Empty;
            if (string.IsNullOrEmpty(publishedName))
                continue;

            drivers.Add(new DriverPackageInfo(
                PublishedName: publishedName,
                OriginalName: node.Element("OriginalName")?.Value?.Trim() ?? string.Empty,
                ProviderName: node.Element("ProviderName")?.Value?.Trim() ?? string.Empty,
                ClassName: node.Element("ClassName")?.Value?.Trim() ?? string.Empty,
                Version: node.Element("Version")?.Value?.Trim() ?? string.Empty,
                SignerName: node.Element("SignerName")?.Value?.Trim() ?? string.Empty));
        }

        return drivers;
    }
}