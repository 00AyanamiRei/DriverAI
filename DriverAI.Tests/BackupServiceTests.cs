using System.Security.Cryptography;
using System.Text.Json;
using DriverAI.Core.Ipc;
using DriverAI.Core.Models;
using DriverAI.Core.Services;
using Xunit;

namespace DriverAI.Tests;

public sealed class BackupServiceTests : IDisposable
{
    private readonly string _tempRoot;

    public BackupServiceTests()
    {
        _tempRoot = Path.Combine(Path.GetTempPath(), $"DriverAI_BackupTest_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempRoot);
    }

    [Fact]
    public async Task GetBackupsAsync_ValidManifest_ReturnsBackupList()
    {
        var backupDir = Path.Combine(_tempRoot, "2026-12-08_120000_oem12");
        Directory.CreateDirectory(backupDir);

        var info = new DriverBackupInfo(
            BackupId: "2026-12-08_120000_oem12",
            BackupPath: backupDir,
            InfName: "oem12.inf",
            DeviceName: "NVIDIA GeForce RTX",
            DriverVersion: "31.0.15.5123",
            Manufacturer: "NVIDIA",
            CreatedAtUtc: DateTime.UtcNow,
            FileHashes: new Dictionary<string, string>());

        var manifestPath = Path.Combine(backupDir, "backup-manifest.json");
        await File.WriteAllTextAsync(manifestPath, JsonSerializer.Serialize(info, BackupJsonContext.Default.DriverBackupInfo));

        var service = new BackupService(new ElevatedIpcClient("dummy.exe"), _tempRoot);
        var backups = await service.GetBackupsAsync();

        Assert.Single(backups);
        Assert.Equal("oem12.inf", backups[0].InfName);
        Assert.Equal("NVIDIA GeForce RTX", backups[0].DeviceName);
    }

    [Fact]
    public async Task RestoreBackupAsync_CorruptedFileHash_ThrowsInvalidDataException()
    {
        var backupDir = Path.Combine(_tempRoot, "2026-12-08_120000_oem12");
        Directory.CreateDirectory(backupDir);

        var infPath = Path.Combine(backupDir, "oem12.inf");
        await File.WriteAllTextAsync(infPath, "original content");

        var wrongHash = Convert.ToHexString(SHA256.HashData("tampered content"u8));
        var info = new DriverBackupInfo(
            BackupId: "2026-12-08_120000_oem12",
            BackupPath: backupDir,
            InfName: "oem12.inf",
            DeviceName: "NVIDIA GeForce RTX",
            DriverVersion: "31.0.15.5123",
            Manufacturer: "NVIDIA",
            CreatedAtUtc: DateTime.UtcNow,
            FileHashes: new Dictionary<string, string> { ["oem12.inf"] = wrongHash });

        var service = new BackupService(new ElevatedIpcClient("dummy.exe"), _tempRoot);

        await Assert.ThrowsAsync<InvalidDataException>(() => service.RestoreBackupAsync(info));
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_tempRoot))
                Directory.Delete(_tempRoot, recursive: true);
        }
        catch { }
    }
}