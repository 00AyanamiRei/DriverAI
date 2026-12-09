using DriverAI.Core.Interfaces;
using DriverAI.Core.Models;
using DriverAI.Core.Services;
using DriverAI.ViewModels;
using OperationProgress = DriverAI.Core.Ipc.OperationProgress;

namespace DriverAI.Tests;

public sealed class DriverUpdateModuleTests : IDisposable
{
    private readonly string _tempDir;
    private readonly string _ignorePath;

    public DriverUpdateModuleTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"DriverAI_IgnoreTest_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempDir);
        _ignorePath = Path.Combine(_tempDir, "ignore-list.json");
    }

    [Fact]
    public async Task IgnoreListService_AddCheckAndRemove_WorksCorrectly()
    {
        var service = new JsonIgnoreListService(_ignorePath);

        await service.AddAsync(new IgnoredDriverEntry(@"PCI\VEN_10DE&DEV_2786", "31.0.15.5123", DateTimeOffset.UtcNow));
        await service.AddAsync(new IgnoredDriverEntry(@"USB\VID_1234", null, DateTimeOffset.UtcNow));

        var list = await service.GetAllAsync();
        Assert.Equal(2, list.Count);
        Assert.True(service.IsIgnored(list, @"PCI\VEN_10DE&DEV_2786", "31.0.15.5123"));
        Assert.False(service.IsIgnored(list, @"PCI\VEN_10DE&DEV_2786", "32.0.0.1"));
        Assert.True(service.IsIgnored(list, @"USB\VID_1234", "9.9.9.9")); // null = усі версії

        await service.RemoveAsync(@"USB\VID_1234");
        list = await service.GetAllAsync();
        Assert.Single(list);
    }

    [Fact]
    public void DriverUpdateEvaluator_IsOutdated_ChecksAgeAndAvailableUpdates()
    {
        var freshDriver = new DriverInfo
        {
            Id = "1",
            DeviceName = "Fresh Audio",
            DriverDate = DateOnly.FromDateTime(DateTime.Today.AddMonths(-6)),
            HardwareIds = [@"HDAUDIO\FUNC_01"]
        };

        var oldDriver = new DriverInfo
        {
            Id = "2",
            DeviceName = "Old Chipset",
            DriverDate = DateOnly.FromDateTime(DateTime.Today.AddYears(-3))
        };

        var updateForFresh = new DriverUpdateInfo(
            "upd-1", "Audio Update", "Realtek", "Fresh Audio", "6.0.9500.1",
            DateTimeOffset.UtcNow, @"HDAUDIO\FUNC_01", 1024, UpdateSource.WindowsUpdateAgent);

        Assert.False(DriverUpdateEvaluator.IsOutdated(freshDriver, []));
        Assert.True(DriverUpdateEvaluator.IsOutdated(freshDriver, [updateForFresh]));
        Assert.True(DriverUpdateEvaluator.IsOutdated(oldDriver, []));
    }

    [Fact]
    public async Task UpdatesViewModel_SearchFiltersIgnored_AndUpdateAllCreatesRestorePoint()
    {
        var ignoreService = new JsonIgnoreListService(_ignorePath);
        await ignoreService.AddAsync(new IgnoredDriverEntry("hw-ignored", null, DateTimeOffset.UtcNow));

        var updates = new List<DriverUpdateInfo>
        {
            new("u1", "Ignored Driver", "Vendor", "Model", "1.0", null, "hw-ignored", 100, UpdateSource.WindowsUpdateAgent),
            new("u2", "Valid Driver", "Vendor", "Model", "2.0", null, "hw-valid", 200, UpdateSource.WindowsUpdateAgent)
        };

        var updateService = new FakeDriverUpdateService(updates);
        var rpService = new FakeRestorePointService();
        var vm = new UpdatesViewModel(updateService, ignoreService, rpService, new FakeConfirmationService());

        await vm.SearchUpdatesCommand.ExecuteAsync(null);

        var visible = Assert.Single(vm.Updates);
        Assert.Equal("u2", visible.UpdateId);

        await vm.UpdateAllCommand.ExecuteAsync(null);

        Assert.True(rpService.Called);
        Assert.Empty(vm.Updates);
        Assert.Equal(1, updateService.InstallCount);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
            Directory.Delete(_tempDir, recursive: true);
    }

    private sealed class FakeDriverUpdateService(IReadOnlyList<DriverUpdateInfo> updates) : IDriverUpdateService
    {
        public int InstallCount { get; private set; }

        public Task<IReadOnlyList<DriverUpdateInfo>> SearchUpdatesAsync(IProgress<OperationProgress>? progress = null, CancellationToken ct = default)
            => Task.FromResult(updates);

        public Task<UpdateInstallResult> InstallUpdateAsync(DriverUpdateInfo update, IProgress<OperationProgress>? progress = null, CancellationToken ct = default)
        {
            InstallCount++;
            return Task.FromResult(new UpdateInstallResult(update.UpdateId, true, false));
        }
    }

    private sealed class FakeRestorePointService : IRestorePointService
    {
        public bool Called { get; private set; }

        public Task<RestorePointStatus> CreateRestorePointAsync(string description, CancellationToken ct = default)
        {
            Called = true;
            return Task.FromResult(RestorePointStatus.Created);
        }
    }

    private sealed class FakeConfirmationService : IConfirmationService
    {
        public Task<bool> ConfirmRemovalDryRunAsync(RemovalDryRunResult dryRun) => Task.FromResult(true);
        public Task<bool> ConfirmContinueWithoutRestorePointAsync(RestorePointStatus status) => Task.FromResult(true);
    }
}