using System.Security.Cryptography;
using System.Text.Json;
using DriverAI.Core.Ipc;
using DriverAI.Core.Models;
using DriverAI.Core.Services;
using Xunit;
using OperationProgress = DriverAI.Core.Ipc.OperationProgress;

namespace DriverAI.Tests;

public sealed class BackupServiceTests : IDisposable
{
    private readonly string _tempRoot;
    private readonly BackupService _sut;

    public BackupServiceTests()
    {
        _tempRoot = Path.Combine(Path.GetTempPath(), $"DriverAI_BackupTest_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempRoot);
        _sut = new BackupService(new ElevatedIpcClient("dummy.exe"), _tempRoot);
    }

    [Fact]
    public async Task CreateBackupAsync_EmptyInfName_ThrowsArgumentException()
    {
        var driver = new DriverInfo { Id = "1", DeviceName = "Test Device", InfName = "   " };

        await Assert.ThrowsAsync<ArgumentException>(() => _sut.CreateBackupAsync(driver));
    }

    [Fact]
    public async Task GetBackupsAsync_RootDoesNotExist_ReturnsEmpty()
    {
        var missingRoot = Path.Combine(_tempRoot, "does_not_exist");
        var service = new BackupService(new ElevatedIpcClient("dummy.exe"), missingRoot);

        var backups = await service.GetBackupsAsync();

        Assert.Empty(backups);
    }

    [Fact]
    public async Task GetBackupsAsync_ReturnsValidOrderedBackups_AndIgnoresCorruptedOrEmptyDirs()
    {
        Directory.CreateDirectory(Path.Combine(_tempRoot, "empty_dir"));

        var brokenDir = Path.Combine(_tempRoot, "broken_dir");
        Directory.CreateDirectory(brokenDir);
        await File.WriteAllTextAsync(Path.Combine(brokenDir, "backup-manifest.json"), "{ invalid json");

        var older = CreateManifest("2025-01-01_120000_oem1", new DateTime(2025, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        var newer = CreateManifest("2026-12-08_120000_oem12", new DateTime(2026, 12, 8, 0, 0, 0, DateTimeKind.Utc));
        await WriteManifestAsync(older);
        await WriteManifestAsync(newer);

        var result = await _sut.GetBackupsAsync();

        Assert.Equal(2, result.Count);
        Assert.Equal("2026-12-08_120000_oem12", result[0].BackupId);
        Assert.Equal("2025-01-01_120000_oem1", result[1].BackupId);
    }

    [Fact]
    public async Task DeleteBackupAsync_ValidId_DeletesDirectory()
    {
        var dir = Path.Combine(_tempRoot, "backup_to_delete");
        Directory.CreateDirectory(dir);
        await File.WriteAllTextAsync(Path.Combine(dir, "test.txt"), "data");

        await _sut.DeleteBackupAsync("backup_to_delete");

        Assert.False(Directory.Exists(dir));
    }

    [Fact]
    public async Task DeleteBackupAsync_PathTraversal_ThrowsUnauthorizedAccessException()
    {
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            _sut.DeleteBackupAsync(@"..\outside_dir"));
    }

    [Fact]
    public async Task RestoreBackupAsync_PathOutsideRoot_ThrowsUnauthorizedAccessException()
    {
        var outsideBackup = CreateManifest("outside", DateTime.UtcNow, customPath: Path.GetTempPath());

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            _sut.RestoreBackupAsync(outsideBackup));
    }

    [Fact]
    public async Task RestoreBackupAsync_MissingInfFile_ThrowsFileNotFoundException()
    {
        var dir = Path.Combine(_tempRoot, "missing_inf");
        Directory.CreateDirectory(dir);
        var backup = CreateManifest("missing_inf", DateTime.UtcNow, dir);

        await Assert.ThrowsAsync<FileNotFoundException>(() =>
            _sut.RestoreBackupAsync(backup));
    }

    [Fact]
    public async Task RestoreBackupAsync_MissingHashedFile_ThrowsFileNotFoundException()
    {
        var dir = Path.Combine(_tempRoot, "missing_sys");
        Directory.CreateDirectory(dir);
        await File.WriteAllTextAsync(Path.Combine(dir, "oem12.inf"), "inf content");

        var backup = CreateManifest("missing_sys", DateTime.UtcNow, dir,
            new Dictionary<string, string> { ["driver.sys"] = "ABCDEF" });

        await Assert.ThrowsAsync<FileNotFoundException>(() =>
            _sut.RestoreBackupAsync(backup));
    }

    [Fact]
    public async Task RestoreBackupAsync_CorruptedFileHash_ThrowsInvalidDataException()
    {
        var backupDir = Path.Combine(_tempRoot, "2026-12-08_120000_oem12");
        Directory.CreateDirectory(backupDir);

        var infPath = Path.Combine(backupDir, "oem12.inf");
        await File.WriteAllTextAsync(infPath, "original content");

        var wrongHash = Convert.ToHexString(SHA256.HashData("tampered content"u8));
        var info = CreateManifest("2026-12-08_120000_oem12", DateTime.UtcNow, backupDir,
            new Dictionary<string, string> { ["oem12.inf"] = wrongHash });

        await Assert.ThrowsAsync<InvalidDataException>(() => _sut.RestoreBackupAsync(info));
    }

    [Fact]
    public async Task BackupAllThirdPartyAsync_NoOemDrivers_ReturnsEmptyAndReports100Percent()
    {
        var drivers = new[]
        {
            new DriverInfo { Id = "1", DeviceName = "Inbox", InfName = "acpi.inf" },
            new DriverInfo { Id = "2", DeviceName = "NoInf", InfName = null }
        };

        var reported = new List<OperationProgress>();
        var progress = new Progress<OperationProgress>(p => reported.Add(p));

        var result = await _sut.BackupAllThirdPartyAsync(drivers, progress);
        await Task.Delay(50);

        Assert.Empty(result);
        Assert.Contains(reported, p => p.Percentage == 100);
    }

    [Fact]
    public async Task BackupAllThirdPartyAsync_Cancelled_ThrowsOperationCanceledException()
    {
        var drivers = new[]
        {
            new DriverInfo { Id = "1", DeviceName = "ThirdParty", InfName = "oem10.inf" }
        };
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            _sut.BackupAllThirdPartyAsync(drivers, ct: cts.Token));
    }

    private DriverBackupInfo CreateManifest(
        string id,
        DateTime createdUtc,
        string? customPath = null,
        Dictionary<string, string>? hashes = null)
    {
        var path = customPath ?? Path.Combine(_tempRoot, id);
        return new DriverBackupInfo(
            BackupId: id,
            BackupPath: path,
            InfName: "oem12.inf",
            DeviceName: "NVIDIA GeForce RTX",
            DriverVersion: "31.0.15.5123",
            Manufacturer: "NVIDIA",
            CreatedAtUtc: createdUtc,
            FileHashes: hashes ?? new Dictionary<string, string>());
    }

    private static async Task WriteManifestAsync(DriverBackupInfo info)
    {
        Directory.CreateDirectory(info.BackupPath);
        var json = JsonSerializer.Serialize(info, BackupJsonContext.Default.DriverBackupInfo);
        await File.WriteAllTextAsync(Path.Combine(info.BackupPath, "backup-manifest.json"), json);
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