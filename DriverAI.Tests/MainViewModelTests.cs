using DriverAI.Core.Interfaces;
using DriverAI.Core.Ipc;
using DriverAI.Core.Models;
using DriverAI.Core.Services;
using DriverAI.ViewModels;
using Microsoft.Extensions.Logging.Abstractions;
using DriverAI.Core.Security;
using Xunit;
using DriverAI.Core.Services.Ai;

namespace DriverAI.Tests;

public sealed class MainViewModelTests
{   
    private static MainViewModel CreateViewModel(IEnumerable<DriverInfo> drivers)
    {
        var scanner = new FakeDriverScanner(drivers);
        var ipcClient = new ElevatedIpcClient("DriverAI.Elevated.exe");
        var backupService = new BackupService(ipcClient);
        var backups = new BackupsViewModel(backupService);

        var restorePointService = new FakeRestorePointService();
        var historyService = new FakeHistoryService();
        var pipeline = new DriverRemovalPipeline(backupService, restorePointService, historyService, ipcClient);
        var history = new HistoryViewModel(historyService, pipeline);
        var confirmationService = new FakeConfirmationService();
        var updates = new UpdatesViewModel(
                      new ElevatedDriverUpdateService(ipcClient),
                      new JsonIgnoreListService(),
                      restorePointService,
                      confirmationService);
        var driverStore = new DriverStoreViewModel(new DriverStoreService(), pipeline, confirmationService);
        // var settings = new SettingsViewModel(new JsonSettingsService(new PathSecurityValidator(new WindowsFileSecurityReader())));

        var settingsService = new JsonSettingsService(new PathSecurityValidator(new WindowsFileSecurityReader()));
        var settings = new SettingsViewModel(settingsService);
        var aiDiagnostic = new AiDiagnosticViewModel(
            new AiChatClientManager(),
            new DriverDiagnosticPromptBuilder(new HardwareIdsDatabase()),
            settingsService);

        return new MainViewModel(
            scanner,
            ipcClient,
            backups,
            history,
            NullLogger<MainViewModel>.Instance,
            backupService,
            pipeline,
            confirmationService,
            updates,
            driverStore,
            settings,
            aiDiagnostic);
    }

    private static List<DriverInfo> CreateSampleDrivers() =>
     [
         new DriverInfo
        {
            Id = "1",
            DeviceName = "NVIDIA GeForce RTX 4070",
            Manufacturer = "NVIDIA",
            InfName = "oem12.inf",
            DriverVersion = "31.0.15.5123",
            DriverDate = DateOnly.FromDateTime(DateTime.UtcNow.AddYears(-1)),
            Category = DriverCategory.Display,
            IsSigned = true,
            ErrorCode = 0,
            HardwareIds = [@"PCI\VEN_10DE&DEV_2786"]
        },
        new DriverInfo
        {
            Id = "2",
            DeviceName = "Unknown USB Device",
            Manufacturer = "Generic",
            InfName = "oem45.inf",
            DriverVersion = "1.0.0.0",
            DriverDate = DateOnly.FromDateTime(DateTime.UtcNow.AddYears(-6)),
            Category = DriverCategory.Printer,
            IsSigned = false,
            ErrorCode = 43,
            HardwareIds = [@"USB\VID_1234&PID_5678"]
        },
        new DriverInfo
        {
            Id = "3",
            DeviceName = "Microsoft Print To PDF",
            Manufacturer = "Microsoft",
            InfName = "",
            DriverVersion = "10.0.22621.1",
            DriverDate = DateOnly.FromDateTime(DateTime.UtcNow.AddYears(-3)),
            Category = DriverCategory.Printer,
            IsSigned = true,
            IsPrinterDriver = true,
            ErrorCode = 0
        },
        new DriverInfo
        {
            Id = "4",
            DeviceName = "Standard PS/2 Keyboard",
            Manufacturer = "Microsoft",
            InfName = "keyboard.inf",
            DriverVersion = "10.0.22621.1",
            DriverDate = DateOnly.FromDateTime(DateTime.UtcNow.AddYears(-3)),
            Category = DriverCategory.Printer,
            IsSigned = true,
            IsDisconnected = true,
            ErrorCode = 0
        }
     ];

    [Fact]
    public async Task ScanCommand_PopulatesDriversFromScanner()
    {
        var vm = CreateViewModel(CreateSampleDrivers());

        await vm.ScanCommand.ExecuteAsync(null);

        Assert.Equal(4, vm.Drivers.Count);
    }

    [Theory]
    [InlineData("nvidia", 1)]
    [InlineData("oem45.inf", 1)]
    [InlineData("VEN_10DE", 1)]
    [InlineData("Microsoft", 2)]
    public async Task SearchText_FiltersByNameManufacturerInfAndHardwareId(string query, int expectedCount)
    {
        var vm = CreateViewModel(CreateSampleDrivers());
        await vm.ScanCommand.ExecuteAsync(null);

        vm.SearchText = query;

        Assert.Equal(expectedCount, vm.Drivers.Count);
    }

    [Fact]
    public async Task ShowErrorsOnly_FiltersDriversWithErrorCode()
    {
        var vm = CreateViewModel(CreateSampleDrivers());
        await vm.ScanCommand.ExecuteAsync(null);

        vm.ShowErrorsOnly = true;

        var driver = Assert.Single(vm.Drivers);
        Assert.Equal(43, driver.ErrorCode);
    }

    [Fact]
    public async Task ShowUnsignedOnly_FiltersUnsignedDrivers()
    {
        var vm = CreateViewModel(CreateSampleDrivers());
        await vm.ScanCommand.ExecuteAsync(null);

        vm.ShowUnsignedOnly = true;

        var driver = Assert.Single(vm.Drivers);
        Assert.False(driver.IsSigned);
    }

    [Fact]
    public async Task ShowDisconnectedOnly_FiltersDisconnectedDrivers()
    {
        var vm = CreateViewModel(CreateSampleDrivers());
        await vm.ScanCommand.ExecuteAsync(null);

        vm.ShowDisconnectedOnly = true;

        var driver = Assert.Single(vm.Drivers);
        Assert.True(driver.IsDisconnected);
    }

    [Fact]
    public async Task SelectedCategory_FiltersByCategory()
    {
        var vm = CreateViewModel(CreateSampleDrivers());
        await vm.ScanCommand.ExecuteAsync(null);

        vm.SelectedCategory = vm.CategoryOptions.First(c => c.Category == DriverCategory.Display);

        var driver = Assert.Single(vm.Drivers);
        Assert.Equal(DriverCategory.Display, driver.Category);
    }

    [Fact]
    public async Task SelectedAge_FiltersDriversOlderThanThreshold()
    {
        var vm = CreateViewModel(CreateSampleDrivers());
        await vm.ScanCommand.ExecuteAsync(null);

        vm.SelectedAge = vm.AgeOptions.First(a => a.Years == 5);

        var driver = Assert.Single(vm.Drivers);
        Assert.Equal("Unknown USB Device", driver.DeviceName);
    }

    [Fact]
    public void RemoveDisabledReason_ValidatesDriverEligibility()
    {
        var samples = CreateSampleDrivers();
        var vm = CreateViewModel(samples);

        vm.SelectedDriver = samples[0]; // oem12.inf
        Assert.Null(vm.RemoveDisabledReason);
        Assert.True(vm.RemoveSelectedDriverCommand.CanExecute(null));

        vm.SelectedDriver = samples[2]; // Printer, empty INF
        Assert.NotNull(vm.RemoveDisabledReason);
        Assert.False(vm.RemoveSelectedDriverCommand.CanExecute(null));

        vm.SelectedDriver = samples[3]; // Inbox keyboard.inf
        Assert.NotNull(vm.RemoveDisabledReason);
        Assert.False(vm.RemoveSelectedDriverCommand.CanExecute(null));
    }

    private sealed class FakeDriverScanner : IDriverScanner
    {
        private readonly IReadOnlyList<DriverInfo> _drivers;

        public FakeDriverScanner(IEnumerable<DriverInfo> drivers)
        {
            _drivers = drivers.ToList();
        }

        public Task<IReadOnlyList<DriverInfo>> ScanAsync(CancellationToken ct = default) =>
            Task.FromResult(_drivers);
    }

    private sealed class FakeRestorePointService : IRestorePointService
    {
        public Task<RestorePointStatus> CreateRestorePointAsync(string description, CancellationToken ct = default)
            => Task.FromResult(RestorePointStatus.Created);
    }

    private sealed class FakeHistoryService : IHistoryService
    {
        public Task<IReadOnlyList<DriverOperationRecord>> GetHistoryAsync(CancellationToken ct = default)
            => Task.FromResult<IReadOnlyList<DriverOperationRecord>>([]);

        public Task AddRecordAsync(DriverOperationRecord record, CancellationToken ct = default)
            => Task.CompletedTask;

        public Task MarkRolledBackAsync(string operationId, CancellationToken ct = default)
            => Task.CompletedTask;
    }

    private sealed class FakeConfirmationService : IConfirmationService
    {
        public Task<bool> ConfirmRemovalDryRunAsync(RemovalDryRunResult dryRun)
            => Task.FromResult(true);

        public Task<bool> ConfirmContinueWithoutRestorePointAsync(RestorePointStatus status)
            => Task.FromResult(true);
    }

    private sealed class FakeFileSecurityReader : IFileSecurityReader
    {
        public bool Exists(string path) => true;
        public bool IsReparsePoint(string path) => false;
        public string GetFullPath(string path) => path;
        public string? GetFinalPath(string path) => path;
        public string? GetOwnerSid(string path) => null;
        public IReadOnlyList<FileAccessRuleInfo> GetAccessRules(string path) => [];
    }
}
