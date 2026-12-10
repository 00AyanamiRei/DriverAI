using System.Security.Cryptography;
using System.Text.Json;
using DriverAI.Core.Models;

namespace DriverAI.Core.Services.Security;

public sealed class DriverHashAuditor
{
    private readonly Dictionary<string, VulnerableDriverEntry> _blocklist =
        new(StringComparer.OrdinalIgnoreCase);

    public int LoadedHashCount => _blocklist.Count;

    public void LoadFromJson(string jsonContent)
    {
        var entries = JsonSerializer.Deserialize<List<VulnerableDriverEntry>>(jsonContent,
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true });

        if (entries is null)
            return;

        foreach (var entry in entries)
        {
            if (!string.IsNullOrWhiteSpace(entry.Sha256))
                _blocklist[entry.Sha256.Trim()] = entry;
        }
    }

    public void AddEntries(IEnumerable<VulnerableDriverEntry> entries)
    {
        foreach (var entry in entries)
        {
            if (!string.IsNullOrWhiteSpace(entry.Sha256))
                _blocklist[entry.Sha256.Trim()] = entry;
        }
    }

    public DriverSecurityFinding? CheckFile(string deviceName, string? infName, string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
            return null;

        var hash = ComputeSha256(filePath);
        if (_blocklist.TryGetValue(hash, out var match))
        {
            return new DriverSecurityFinding(
                DeviceName: deviceName,
                InfName: infName,
                DriverFilePath: filePath,
                Sha256: hash,
                Source: match.Source,
                Description: match.Description ?? match.FileName);
        }

        return null;
    }

    public static string ComputeSha256(string filePath)
    {
        using var stream = File.OpenRead(filePath);
        var hashBytes = SHA256.HashData(stream);
        return Convert.ToHexString(hashBytes);
    }
}