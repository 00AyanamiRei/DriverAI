using DriverAI.Core.Interfaces;
using DriverAI.Core.Ipc;
using DriverAI.Core.Models;
using DriverAI.Core.Services;
using OperationProgress = DriverAI.Core.Ipc.OperationProgress;

namespace DriverAI.Tests;

public sealed class DriverRemovalPipelineTests
{
    [Fact]
    public void PrepareDryRun_InboxDriver_BlocksRemoval()
    {
        var pipeline = CreatePipeline();
        var inboxDriver = new DriverInfo
        {
            Id = "inbox-disk-1",
            DeviceName = "Standard Disk",
            Manufacturer = "Microsoft",
            InfName = "disk.inf",
            DriverVersion = "10.0.0.1",
            Category = default,
            IsSigned = true
        };

        var dryRun = pipeline.PrepareDryRun(inboxDriver);

        Assert.False(dryRun.CanRemove);
        Assert.Contains("Inbox", dryRun.BlockReason, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void PrepareDryRun_PrinterDriver_IncludesDependentPrinters()
    {
        var checker = new FakePrinterChecker(["HP OfficeJet Pro", "Office Printer 2"]);
        var pipeline = CreatePipeline(printerChecker: checker);

        var printerDriver = new DriverInfo
        {
            Id = "printer-hp-1",
            DeviceName = "HP Universal Printing PCL 6",
            Manufacturer = "HP",
            InfName = "oem15.inf",
            DriverVersion = "7.0.0.1",
            Category = DriverCategory.Printer,
            IsSigned = true,
            IsPrinterDriver = true
        };

        var dryRun = pipeline.PrepareDryRun(printerDriver);

        Assert.True(dryRun.CanRemove);
        Assert.Equal(2, dryRun.AffectedDevicesOrPrinters.Count);
        Assert.Contains("HP OfficeJet Pro", dryRun.AffectedDevicesOrPrinters);
    }

    [Theory]
    [InlineData(RestorePointStatus.FrequencyLimitReached)]
    [InlineData(RestorePointStatus.ProtectionDisabled)]
    public async Task ExecuteRemovalAsync_RestorePointUnavailableAndRequired_ReturnsRequiresUserDecision(RestorePointStatus rpStatus)
    {
        var pipeline = CreatePipeline(restorePointStatus: rpStatus);
        var driver = CreateThirdPartyDriver();

        var result = await pipeline.ExecuteRemovalAsync(driver, RestorePointPolicy.Require);

        Assert.Equal(DriverOperationStatus.RequiresUserDecision, result.Status);
        Assert.Equal(rpStatus, result.RestorePointStatus);
    }

    [Fact]
    public async Task RollbackAsync_RestoresBackupAndMarksHistoryRolledBack()
    {
        var backupService = new FakeBackupService();
        var historyService = new FakeHistoryService();
        var pipeline = CreatePipeline(backupService: backupService, historyService: historyService);

        var record = new DriverOperationRecord(
            "op-123",
            DateTimeOffset.UtcNow,
            "Test Audio",
            "oem9.inf",
            false,
            "backup-1",
            RestorePointStatus.Created,
            DriverOperationStatus.Succeeded);

        var ok = await pipeline.RollbackAsync(record);

        Assert.True(ok);
        Assert.True(backupService.RestoreCalled);
        Assert.Equal("op-123", historyService.LastRolledBackId);
    }

    [Fact]
    public async Task ExecuteRemovalAsync_BlockedDriver_ReturnsFailedWithoutIpc()
    {
        var pipeline = CreatePipeline();
        var inboxDriver = new DriverInfo
        {
            Id = "inbox-1",
            DeviceName = "Standard Disk",
            InfName = "disk.inf"
        };

        var result = await pipeline.ExecuteRemovalAsync(inboxDriver, RestorePointPolicy.Require);

        Assert.Equal(DriverOperationStatus.Failed, result.Status);
    }

    [Fact]
    public async Task RollbackAsync_MissingBackupId_ReturnsFalse()
    {
        var pipeline = CreatePipeline();
        var record = new DriverOperationRecord(
            "op-999",
            DateTimeOffset.UtcNow,
            "Test Audio",
            "oem9.inf",
            false,
            BackupId: null,
            RestorePointStatus.Created,
            DriverOperationStatus.Succeeded);

        var ok = await pipeline.RollbackAsync(record);

        Assert.False(ok);
    }

    [Fact]
    public void PrepareDryRun_EmptyInfName_BlocksRemoval()
    {
        var pipeline = CreatePipeline();
        var driver = new DriverInfo
        {
            Id = "no-inf-1",
            DeviceName = "Virtual Device",
            InfName = "   "
        };

        var dryRun = pipeline.PrepareDryRun(driver);

        Assert.False(dryRun.CanRemove);
        Assert.Contains("no INF package", dryRun.BlockReason, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void PrepareDryRun_ThirdPartyDriver_AllowsRemovalWithDeviceName()
    {
        var pipeline = CreatePipeline();
        var driver = CreateThirdPartyDriver();

        var dryRun = pipeline.PrepareDryRun(driver);

        Assert.True(dryRun.CanRemove);
        Assert.Null(dryRun.BlockReason);
        Assert.Single(dryRun.AffectedDevicesOrPrinters, driver.DeviceName);
        Assert.True(dryRun.WillCreatePreBackup);
        Assert.True(dryRun.WillCreateRestorePoint);
    }

    [Fact]
    public async Task ExecuteRemovalAsync_BlockedDriver_ReturnsFailed()
    {
        var pipeline = CreatePipeline();
        var inboxDriver = new DriverInfo
        {
            Id = "inbox-1",
            DeviceName = "Standard Disk",
            InfName = "disk.inf"
        };

        var result = await pipeline.ExecuteRemovalAsync(inboxDriver, RestorePointPolicy.Require);

        Assert.Equal(DriverOperationStatus.Failed, result.Status);
        Assert.Contains("Inbox", result.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task ExecuteRemovalAsync_BackupThrows_ReturnsFailedWithMessage()
    {
        var backupService = new FakeBackupService { ThrowOnCreate = true };
        var pipeline = CreatePipeline(backupService: backupService);
        var driver = CreateThirdPartyDriver();

        var result = await pipeline.ExecuteRemovalAsync(driver, RestorePointPolicy.Require);

        Assert.Equal(DriverOperationStatus.Failed, result.Status);
        Assert.Contains("Pre-backup failed", result.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task RollbackAsync_BackupNotFound_ReturnsFalse()
    {
        var pipeline = CreatePipeline();
        var record = new DriverOperationRecord(
            "op-998",
            DateTimeOffset.UtcNow,
            "Test Audio",
            "oem9.inf",
            false,
            BackupId: "non-existent-backup",
            RestorePointStatus.Created,
            DriverOperationStatus.Succeeded);

        var ok = await pipeline.RollbackAsync(record);

        Assert.False(ok);
    }

    private static DriverRemovalPipeline CreatePipeline(
        RestorePointStatus restorePointStatus = RestorePointStatus.Created,
        IPrinterDependencyChecker? printerChecker = null,
        FakeBackupService? backupService = null,
        FakeHistoryService? historyService = null)
    {
        return new DriverRemovalPipeline(
            backupService ?? new FakeBackupService(),
            new FakeRestorePointService(restorePointStatus),
            historyService ?? new FakeHistoryService(),
            new ElevatedIpcClient("DriverAI.Elevated.exe"),
            printerChecker);
    }

    private static DriverInfo CreateThirdPartyDriver() => new()
    {
        Id = "thirdparty-audio-1",
        DeviceName = "Test Audio Device",
        Manufacturer = "TestCorp",
        InfName = "oem9.inf",
        DriverVersion = "1.0.0.0",
        Category = DriverCategory.Audio,
        IsSigned = true
    };

    private sealed class FakePrinterChecker(IReadOnlyList<string> printers) : IPrinterDependencyChecker
    {
        public IReadOnlyList<string> GetDependentPrinters(string driverName) => printers;
    }

    private sealed class FakeRestorePointService(RestorePointStatus status) : IRestorePointService
    {
        public Task<RestorePointStatus> CreateRestorePointAsync(string description, CancellationToken ct = default)
            => Task.FromResult(status);
    }

    private sealed class FakeBackupService : IBackupService
    {
        public bool RestoreCalled { get; private set; }
        public bool ThrowOnCreate { get; set; }

        public Task<DriverBackupInfo> CreateBackupAsync(DriverInfo driver, IProgress<OperationProgress>? progress = null, CancellationToken ct = default)
        {
            if (ThrowOnCreate)
                throw new InvalidOperationException("Disk full");

            return Task.FromResult(new DriverBackupInfo("backup-1", driver.DeviceName, driver.Manufacturer ?? "Unknown", driver.InfName ?? "oem9.inf", driver.DriverVersion ?? "1.0.0.0", @"C:\Backups\backup-1", DateTime.UtcNow));
        }

        public Task<IReadOnlyList<DriverBackupInfo>> BackupAllThirdPartyAsync(IEnumerable<DriverInfo> drivers, IProgress<OperationProgress>? progress = null, CancellationToken ct = default)
            => Task.FromResult<IReadOnlyList<DriverBackupInfo>>([]);

        public Task<IReadOnlyList<DriverBackupInfo>> GetBackupsAsync(CancellationToken ct = default)
            => Task.FromResult<IReadOnlyList<DriverBackupInfo>>(
                [new DriverBackupInfo("backup-1", "Test Audio", "TestCorp", "oem9.inf", "1.0.0.0", @"C:\Backups\backup-1", DateTime.UtcNow)]);

        public Task RestoreBackupAsync(DriverBackupInfo backup, IProgress<OperationProgress>? progress = null, CancellationToken ct = default)
        {
            RestoreCalled = true;
            return Task.CompletedTask;
        }

        public Task DeleteBackupAsync(string backupId, CancellationToken ct = default)
            => Task.CompletedTask;
    }

    private sealed class FakeHistoryService : IHistoryService
    {
        public string? LastRolledBackId { get; private set; }

        public Task<IReadOnlyList<DriverOperationRecord>> GetHistoryAsync(CancellationToken ct = default)
            => Task.FromResult<IReadOnlyList<DriverOperationRecord>>([]);

        public Task AddRecordAsync(DriverOperationRecord record, CancellationToken ct = default)
            => Task.CompletedTask;

        public Task MarkRolledBackAsync(string operationId, CancellationToken ct = default)
        {
            LastRolledBackId = operationId;
            return Task.CompletedTask;
        }
    }
}