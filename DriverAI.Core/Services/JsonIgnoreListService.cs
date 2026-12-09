using System.Text.Json;
using DriverAI.Core.Interfaces;
using DriverAI.Core.Models;

namespace DriverAI.Core.Services;

public sealed class JsonIgnoreListService : IIgnoreListService
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
    private readonly string _filePath;
    private readonly SemaphoreSlim _gate = new(1, 1);

    public JsonIgnoreListService(string? filePath = null)
    {
        _filePath = filePath ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "DriverAI",
            "ignore-list.json");
    }

    public async Task<IReadOnlyList<IgnoredDriverEntry>> GetAllAsync(CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct);
        try
        {
            return await ReadUnsafeAsync(ct);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task AddAsync(IgnoredDriverEntry entry, CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct);
        try
        {
            var list = await ReadUnsafeAsync(ct);
            list.RemoveAll(e =>
                string.Equals(e.DeviceIdOrHardwareId, entry.DeviceIdOrHardwareId, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(e.IgnoredVersion, entry.IgnoredVersion, StringComparison.OrdinalIgnoreCase));

            list.Add(entry);
            await WriteUnsafeAsync(list, ct);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task RemoveAsync(string deviceIdOrHardwareId, CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct);
        try
        {
            var list = await ReadUnsafeAsync(ct);
            list.RemoveAll(e =>
                string.Equals(e.DeviceIdOrHardwareId, deviceIdOrHardwareId, StringComparison.OrdinalIgnoreCase));
            await WriteUnsafeAsync(list, ct);
        }
        finally
        {
            _gate.Release();
        }
    }

    public bool IsIgnored(IReadOnlyList<IgnoredDriverEntry> ignoreList, string deviceId, string? version)
    {
        return ignoreList.Any(e =>
            string.Equals(e.DeviceIdOrHardwareId, deviceId, StringComparison.OrdinalIgnoreCase) &&
            (e.IgnoredVersion is null || string.Equals(e.IgnoredVersion, version, StringComparison.OrdinalIgnoreCase)));
    }

    private async Task<List<IgnoredDriverEntry>> ReadUnsafeAsync(CancellationToken ct)
    {
        if (!File.Exists(_filePath))
            return [];

        await using var fs = File.OpenRead(_filePath);
        return await JsonSerializer.DeserializeAsync<List<IgnoredDriverEntry>>(fs, cancellationToken: ct) ?? [];
    }

    private async Task WriteUnsafeAsync(List<IgnoredDriverEntry> list, CancellationToken ct)
    {
        var dir = Path.GetDirectoryName(_filePath);
        if (!string.IsNullOrWhiteSpace(dir))
            Directory.CreateDirectory(dir);

        await using var fs = File.Create(_filePath);
        await JsonSerializer.SerializeAsync(fs, list, JsonOptions, ct);
    }
}