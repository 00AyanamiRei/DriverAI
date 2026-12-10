using System.Net;
using System.Text;
using System.Text.Json;
using DriverAI.Core.Models;

namespace DriverAI.Core.Services;

public sealed class InventoryExportService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true
    };

    public string ExportToJson(IReadOnlyList<DriverInfo> drivers)
    {
        var payload = new
        {
            GeneratedAtUtc = DateTimeOffset.UtcNow,
            TotalDrivers = drivers.Count,
            Drivers = drivers
        };
        return JsonSerializer.Serialize(payload, JsonOptions);
    }

    public string ExportToCsv(IReadOnlyList<DriverInfo> drivers)
    {
        var sb = new StringBuilder();
        sb.AppendLine("DeviceName,Manufacturer,Category,DriverVersion,DriverDate,InfName,IsSigned,IsDisconnected,ErrorCode,HardwareIds");

        foreach (var d in drivers)
        {
            var hwIds = d.HardwareIds is { Count: > 0 } ? string.Join(" | ", d.HardwareIds) : string.Empty;
            sb.AppendLine(string.Join(",",
                EscapeCsv(d.DeviceName),
                EscapeCsv(d.Manufacturer ?? string.Empty),
                EscapeCsv(d.Category.ToString()),
                EscapeCsv(d.DriverVersion ?? string.Empty),
                EscapeCsv(d.DriverDate?.ToString("yyyy-MM-dd") ?? string.Empty),
                EscapeCsv(d.InfName ?? string.Empty),
                d.IsSigned.ToString(),
                d.IsDisconnected.ToString(),
                (d.ErrorCode ?? 0).ToString(),
                EscapeCsv(hwIds)));
        }

        return sb.ToString();
    }

    public string ExportToHtml(
        IReadOnlyList<DriverInfo> drivers,
        IReadOnlyList<DriverSecurityFinding>? securityFindings = null)
    {
        var sb = new StringBuilder();
        sb.AppendLine("""
            <!DOCTYPE html>
            <html lang="en">
            <head>
              <meta charset="utf-8" />
              <title>DriverAI System Inventory Report</title>
              <style>
                body { font-family: Segoe UI, sans-serif; margin: 24px; background: #f8fafc; color: #0f172a; }
                h1, h2 { margin-bottom: 8px; }
                .meta { color: #475569; margin-bottom: 20px; font-size: 14px; }
                table { border-collapse: collapse; width: 100%; background: #fff; font-size: 13px; }
                th, td { border: 1px solid #cbd5e1; padding: 8px 10px; text-align: left; }
                th { background: #1e293b; color: #fff; }
                tr:nth-child(even) { background: #f1f5f9; }
                .err { color: #b91c1c; font-weight: 600; }
                .ok { color: #15803d; }
                .alert { background: #fef2f2; border: 1px solid #fecaca; padding: 12px; border-radius: 6px; margin-bottom: 20px; }
              </style>
            </head>
            <body>
            """);

        sb.AppendLine($"  <h1>DriverAI System Inventory</h1>");
        sb.AppendLine($"  <div class=\"meta\">Generated (UTC): {DateTimeOffset.UtcNow:yyyy-MM-dd HH:mm:ss} | Total drivers: {drivers.Count}</div>");

        if (securityFindings is { Count: > 0 })
        {
            sb.AppendLine("  <div class=\"alert\">");
            sb.AppendLine($"    <h2>Security Findings ({securityFindings.Count})</h2><ul>");
            foreach (var f in securityFindings)
            {
                sb.AppendLine($"    <li><strong>{WebUtility.HtmlEncode(f.DeviceName)}</strong> ({WebUtility.HtmlEncode(f.Source)}) — {WebUtility.HtmlEncode(f.DriverFilePath)} [SHA-256: <code>{WebUtility.HtmlEncode(f.Sha256)}</code>]</li>");
            }
            sb.AppendLine("    </ul></div>");
        }

        sb.AppendLine("""
              <table>
                <thead>
                  <tr>
                    <th>Device</th>
                    <th>Manufacturer</th>
                    <th>Category</th>
                    <th>Version</th>
                    <th>Date</th>
                    <th>INF</th>
                    <th>Signed</th>
                    <th>Error</th>
                  </tr>
                </thead>
                <tbody>
            """);

        foreach (var d in drivers)
        {
            var errCode = d.ErrorCode ?? 0;
            var errClass = errCode != 0 ? "err" : "ok";
            sb.AppendLine("      <tr>");
            sb.AppendLine($"        <td>{WebUtility.HtmlEncode(d.DeviceName)}</td>");
            sb.AppendLine($"        <td>{WebUtility.HtmlEncode(d.Manufacturer)}</td>");
            sb.AppendLine($"        <td>{WebUtility.HtmlEncode(d.Category.ToString())}</td>");
            sb.AppendLine($"        <td>{WebUtility.HtmlEncode(d.DriverVersion)}</td>");
            sb.AppendLine($"        <td>{WebUtility.HtmlEncode(d.DriverDate?.ToString("yyyy-MM-dd") ?? "-")}</td>");
            sb.AppendLine($"        <td>{WebUtility.HtmlEncode(d.InfName ?? "-")}</td>");
            sb.AppendLine($"        <td>{(d.IsSigned == true ? "Yes" : "No")}</td>");
            sb.AppendLine($"        <td class=\"{errClass}\">{errCode}</td>");
            sb.AppendLine("      </tr>");
        }

        sb.AppendLine("""
                </tbody>
              </table>
            </body>
            </html>
            """);

        return sb.ToString();
    }

    public async Task SaveReportAsync(
        string filePath,
        IReadOnlyList<DriverInfo> drivers,
        IReadOnlyList<DriverSecurityFinding>? securityFindings = null,
        CancellationToken ct = default)
    {
        var ext = Path.GetExtension(filePath).ToLowerInvariant();
        var content = ext switch
        {
            ".json" => ExportToJson(drivers),
            ".csv" => ExportToCsv(drivers),
            ".html" or ".htm" => ExportToHtml(drivers, securityFindings),
            _ => throw new NotSupportedException($"Unsupported export format: {ext}")
        };

        var dir = Path.GetDirectoryName(filePath);
        if (!string.IsNullOrWhiteSpace(dir))
            Directory.CreateDirectory(dir);

        await File.WriteAllTextAsync(filePath, content, Encoding.UTF8, ct);
    }

    private static string EscapeCsv(string value)
    {
        if (value.Contains('"') || value.Contains(',') || value.Contains('\n') || value.Contains('\r'))
            return $"\"{value.Replace("\"", "\"\"")}\"";
        return value;
    }
}