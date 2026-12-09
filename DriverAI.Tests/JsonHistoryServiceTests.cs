using DriverAI.Core.Interfaces;
using DriverAI.Core.Models;
using DriverAI.Core.Services;

namespace DriverAI.Tests;

public sealed class JsonHistoryServiceTests : IDisposable
{
    private readonly string _tempDir;
    private readonly string _historyPath;

    public JsonHistoryServiceTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"DriverAI_HistoryTest_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempDir);
        _historyPath = Path.Combine(_tempDir, "history.json");
    }

    [Fact]
    public async Task AddAndGetHistory_PreservesNewestFirstOrder()
    {
        var service = new JsonHistoryService(_historyPath);

        var first = new DriverOperationRecord("op1", DateTimeOffset.UtcNow.AddMinutes(-5), "Device A", "oem1.inf", false, "b1", RestorePointStatus.Created, DriverOperationStatus.Succeeded);
        var second = new DriverOperationRecord("op2", DateTimeOffset.UtcNow, "Device B", "oem2.inf", false, "b2", RestorePointStatus.Created, DriverOperationStatus.Succeeded);

        await service.AddRecordAsync(first);
        await service.AddRecordAsync(second);

        var history = await service.GetHistoryAsync();

        Assert.Equal(2, history.Count);
        Assert.Equal("op2", history[0].OperationId);
        Assert.Equal("op1", history[1].OperationId);
    }

    [Fact]
    public async Task MarkRolledBackAsync_UpdatesRecordStatus()
    {
        var service = new JsonHistoryService(_historyPath);
        var record = new DriverOperationRecord("op1", DateTimeOffset.UtcNow, "Device A", "oem1.inf", false, "b1", RestorePointStatus.Created, DriverOperationStatus.Succeeded);

        await service.AddRecordAsync(record);
        await service.MarkRolledBackAsync("op1");

        var history = await service.GetHistoryAsync();
        Assert.Single(history);
        Assert.Equal(DriverOperationStatus.RolledBack, history[0].Status);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
            Directory.Delete(_tempDir, recursive: true);
    }
}