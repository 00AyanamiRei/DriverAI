using DriverAI.Core.Ipc;
using DriverAI.Core.Models;
using DriverAI.Core.Services;
using Xunit;

namespace DriverAI.Tests;

public sealed class ElevatedDriverUpdateServiceTests
{
    [Fact]
    public async Task SearchUpdatesAsync_WhenNotConnectedAndExeMissing_ThrowsFileNotFoundException()
    {
        var missingPath = Path.Combine(Path.GetTempPath(), $"missing_{Guid.NewGuid():N}.exe");
        await using var ipcClient = new ElevatedIpcClient(missingPath);
        var service = new ElevatedDriverUpdateService(ipcClient);

        await Assert.ThrowsAsync<FileNotFoundException>(() => service.SearchUpdatesAsync());
    }

    [Fact]
    public async Task InstallUpdateAsync_WhenNotConnectedAndExeMissing_ThrowsFileNotFoundException()
    {
        var missingPath = Path.Combine(Path.GetTempPath(), $"missing_{Guid.NewGuid():N}.exe");
        await using var ipcClient = new ElevatedIpcClient(missingPath);
        var service = new ElevatedDriverUpdateService(ipcClient);

        var update = new DriverUpdateInfo(
             "upd-1", "Test Update", null, null, null, null, null, null,
             default, null, null);

        await Assert.ThrowsAsync<FileNotFoundException>(() => service.InstallUpdateAsync(update));
    }
}