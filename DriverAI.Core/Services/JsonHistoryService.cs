using System.Text.Json;
using DriverAI.Core.Interfaces;
using DriverAI.Core.Models;

namespace DriverAI.Core.Services;

public sealed class JsonHistoryService : IHistoryService
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
    private readonly string _historyFilePath;
    private readonly SemaphoreSlim _lock = new(1, 1);

    public JsonHistoryService(string? historyFilePath = null)
    {
        _historyFilePath = historyFilePath ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "DriverAI",
            "history.json");
    }

    public async Task<IReadOnlyList<DriverOperationRecord>> GetHistoryAsync(CancellationToken ct = default)
    {
        await _lock.WaitAsync(ct);
        try
        {
            return await ReadInternalAsync(ct);
        }
        finally
        {
            _lock.Release();
        }
    }

    public async Task AddRecordAsync(DriverOperationRecord record, CancellationToken ct = default)
    {
        await _lock.WaitAsync(ct);
        try
        {
            var list = (await ReadInternalAsync(ct)).ToList();
            list.Insert(0, record); // Нові записи зверху
            await WriteInternalAsync(list, ct);
        }
        finally
        {
            _lock.Release();
        }
    }

    public async Task MarkRolledBackAsync(string operationId, CancellationToken ct = default)
    {
        await _lock.WaitAsync(ct);
        try
        {
            var list = (await ReadInternalAsync(ct)).ToList();
            var index = list.FindIndex(r => r.OperationId == operationId);
            if (index >= 0)
            {
                list[index] = list[index] with { Status = DriverOperationStatus.RolledBack };
                await WriteInternalAsync(list, ct);
            }
        }
        finally
        {
            _lock.Release();
        }
    }

    private async Task<IReadOnlyList<DriverOperationRecord>> ReadInternalAsync(CancellationToken ct)
    {
        if (!File.Exists(_historyFilePath))
            return [];

        await using var stream = File.OpenRead(_historyFilePath);
        return await JsonSerializer.DeserializeAsync<List<DriverOperationRecord>>(stream, JsonOptions, ct) ?? [];
    }

    private async Task WriteInternalAsync(List<DriverOperationRecord> records, CancellationToken ct)
    {
        var dir = Path.GetDirectoryName(_historyFilePath);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);

        await using var stream = File.Create(_historyFilePath);
        await JsonSerializer.SerializeAsync(stream, records, JsonOptions, ct);
    }
}