using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DriverAI.Core.Interfaces;
using DriverAI.Core.Ipc;
using DriverAI.Core.Models;
using DriverAI.Resources;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using DriverAI.Core.Services;
using OperationProgress = DriverAI.Core.Ipc.OperationProgress;

namespace DriverAI.ViewModels;

public sealed record CategoryFilterOption(DriverCategory? Category, string Label);
public sealed record AgeFilterOption(int? Years, string Label);

public partial class MainViewModel : ViewModelBase
{
    private readonly DriverRemovalPipeline _pipeline;
    private readonly IConfirmationService _confirmationService;
    private readonly IBackupService _backupService;
    private readonly IDriverScanner _scanner;
    private readonly ElevatedIpcClient _ipcClient;
    private readonly ILogger<MainViewModel> _logger;
    private IReadOnlyList<DriverInfo> _allDrivers = [];

    [ObservableProperty]
    private ObservableCollection<DriverInfo> _drivers = [];

    [ObservableProperty]
    private DriverInfo? _selectedDriver;

    [ObservableProperty]
    private string _searchText = string.Empty;

    [ObservableProperty]
    private bool _isScanning;

    [ObservableProperty]
    private string _statusText = Strings.StatusReady;
    [ObservableProperty]
    private bool _showErrorsOnly;

    [ObservableProperty]
    private bool _showUnsignedOnly;

    [ObservableProperty]
    private bool _showDisconnectedOnly;

    [ObservableProperty]
    private CategoryFilterOption _selectedCategory;

    [ObservableProperty]
    private AgeFilterOption _selectedAge;
    [ObservableProperty]
    private int _selectedTabIndex;

    public IReadOnlyList<CategoryFilterOption> CategoryOptions { get; }
    public IReadOnlyList<AgeFilterOption> AgeOptions { get; }
    public BackupsViewModel Backups { get; }
    public HistoryViewModel History { get; }
    public UpdatesViewModel Updates { get; }
    public DriverStoreViewModel DriverStore { get; }
    public SettingsViewModel Settings { get; }
    public AiDiagnosticViewModel AiDiagnostic { get; }

    public MainViewModel(
         IDriverScanner scanner,
         ElevatedIpcClient ipcClient,
         BackupsViewModel backups,
         HistoryViewModel history,
         ILogger<MainViewModel> logger,
         IBackupService backupService,
         DriverRemovalPipeline pipeline,
         IConfirmationService confirmationService,
         UpdatesViewModel updates,
         DriverStoreViewModel driverStore,
         SettingsViewModel settings,
         AiDiagnosticViewModel aiDiagnostic)
    {
        _scanner = scanner;
        _ipcClient = ipcClient;
        Backups = backups;
        History = history;
        _logger = logger;
        _backupService = backupService;
        _pipeline = pipeline;
        _confirmationService = confirmationService;
        Updates = updates;
        DriverStore = driverStore;
        Settings = settings;
        AiDiagnostic = aiDiagnostic;

        CategoryOptions =
        [
            new(null, Strings.FilterAllCategories),
            .. Enum.GetValues<DriverCategory>().Select(c => new CategoryFilterOption(c, c.ToString()))
        ];
        _selectedCategory = CategoryOptions[0];

        AgeOptions =
        [
            new(null, Strings.FilterAnyAge),
            new(1, string.Format(Strings.FilterOlderThanYears, 1)),
            new(2, string.Format(Strings.FilterOlderThanYears, 2)),
            new(5, string.Format(Strings.FilterOlderThanYears, 5))
        ];
        _selectedAge = AgeOptions[0];
    }

    partial void OnShowErrorsOnlyChanged(bool value) => ApplyFilter();
    partial void OnShowUnsignedOnlyChanged(bool value) => ApplyFilter();
    partial void OnShowDisconnectedOnlyChanged(bool value) => ApplyFilter();
    partial void OnSelectedCategoryChanged(CategoryFilterOption value) => ApplyFilter();
    partial void OnSelectedAgeChanged(AgeFilterOption value) => ApplyFilter();

    partial void OnSearchTextChanged(string value) => ApplyFilter();

    [RelayCommand]
    private async Task ScanAsync(CancellationToken cancellationToken)
    {
        if (IsScanning) return;

        try
        {
            IsScanning = true;
            StatusText = Strings.StatusScanning;
            _logger.LogInformation("Starting system driver scan.");

            _allDrivers = await _scanner.ScanAsync(cancellationToken);
            ApplyFilter();

            StatusText = string.Format(Strings.StatusFound, _allDrivers.Count);
            _logger.LogInformation("Scan completed. Found {Count} drivers.", _allDrivers.Count);
        }
        catch (OperationCanceledException)
        {
            StatusText = Strings.StatusCancelled;
        }
        catch (Exception ex)
        {
            StatusText = string.Format(Strings.StatusError, ex.Message);
            _logger.LogError(ex, "Driver scan failed.");
        }
        finally
        {
            IsScanning = false;
        }
    }

    private void ApplyFilter()
    {
        IEnumerable<DriverInfo> query = _allDrivers;

        var search = SearchText.Trim();
        if (!string.IsNullOrEmpty(search))
        {
            query = query.Where(d =>
                d.DeviceName.Contains(search, StringComparison.OrdinalIgnoreCase) ||
                (d.Manufacturer?.Contains(search, StringComparison.OrdinalIgnoreCase) ?? false) ||
                (d.InfName?.Contains(search, StringComparison.OrdinalIgnoreCase) ?? false) ||
                d.HardwareIds.Any(id => id.Contains(search, StringComparison.OrdinalIgnoreCase)));
        }

        if (ShowErrorsOnly)
            query = query.Where(d => d.ErrorCode is > 0);

        if (ShowUnsignedOnly)
            query = query.Where(d => d.IsSigned == false);

        if (ShowDisconnectedOnly)
            query = query.Where(d => d.IsDisconnected);

        if (SelectedCategory.Category is { } category)
            query = query.Where(d => d.Category == category);

        if (SelectedAge.Years is { } years)
        {
            var cutoff = DateOnly.FromDateTime(DateTime.Today.AddYears(-years));
            query = query.Where(d => d.DriverDate is { } date && date < cutoff);
        }

        Drivers = new ObservableCollection<DriverInfo>(query);
    }

    public string? RemoveDisabledReason
    {
        get
        {
            if (SelectedDriver is null)
                return null;

            if (string.IsNullOrWhiteSpace(SelectedDriver.InfName))
                return Strings.RemoveHintNoInf;

            if (!SelectedDriver.InfName.StartsWith("oem", StringComparison.OrdinalIgnoreCase))
                return Strings.RemoveHintInbox;

            return null;
        }
    }

    private bool CanRemoveSelectedDriver() =>
        !IsScanning && SelectedDriver is not null && RemoveDisabledReason is null;

    partial void OnSelectedDriverChanged(DriverInfo? value)
    {
        OnPropertyChanged(nameof(RemoveDisabledReason));
        RemoveSelectedDriverCommand.NotifyCanExecuteChanged();
        BackupSelectedDriverCommand.NotifyCanExecuteChanged();
    }

    [RelayCommand(CanExecute = nameof(CanRemoveSelectedDriver))]
    private async Task RemoveSelectedDriverAsync(CancellationToken ct)
    {
        if (SelectedDriver is null)
            return;

        try
        {
            var dryRun = _pipeline.PrepareDryRun(SelectedDriver);
            if (!dryRun.CanRemove)
            {
                StatusText = dryRun.BlockReason ?? Strings.StatusRemoveFailed;
                return;
            }

            if (!await _confirmationService.ConfirmRemovalDryRunAsync(dryRun))
                return;

            var progress = new Progress<OperationProgress>(p => StatusText = p.Message ?? StatusText);
            var result = await _pipeline.ExecuteRemovalAsync(SelectedDriver, RestorePointPolicy.Require, progress, ct);

            if (result.Status == DriverOperationStatus.RequiresUserDecision &&
                result.RestorePointStatus is { } rpStatus)
            {
                if (!await _confirmationService.ConfirmContinueWithoutRestorePointAsync(rpStatus))
                {
                    StatusText = Strings.StatusCancelled;
                    return;
                }

                result = await _pipeline.ExecuteRemovalAsync(SelectedDriver, RestorePointPolicy.ContinueWithout, progress, ct);
            }

            if (result.Status == DriverOperationStatus.Succeeded)
            {
                StatusText = string.Format(Strings.StatusDriverRemoved, SelectedDriver.InfName);
                await History.LoadHistoryAsync(ct);
                await Backups.LoadBackupsAsync();
                await ScanAsync(ct);
            }
            else
            {
                StatusText = string.Format(Strings.StatusRemoveFailed, result.Message);
            }
        }
        catch (Exception ex)
        {
            StatusText = string.Format(Strings.StatusError, ex.Message);
            _logger.LogError(ex, "Failed to remove driver {InfName}.", SelectedDriver.InfName);
        }
    }

    private bool CanBackupSelectedDriver() =>
        !IsScanning && SelectedDriver is not null && !string.IsNullOrWhiteSpace(SelectedDriver.InfName);

    [RelayCommand(CanExecute = nameof(CanBackupSelectedDriver))]
    private async Task BackupSelectedDriverAsync(CancellationToken ct)
    {
        if (SelectedDriver?.InfName is not { Length: > 0 } infName)
            return;

        try
        {
            StatusText = string.Format(Strings.StatusBackingUp, infName);
            if (!_ipcClient.IsConnected)
                await _ipcClient.ConnectAsync(ct);

            await _backupService.CreateBackupAsync(SelectedDriver, ct: ct);
            await Backups.LoadBackupsAsync();
            StatusText = string.Format(Strings.StatusBackupCreated, infName);
        }
        catch (Exception ex)
        {
            StatusText = string.Format(Strings.StatusError, ex.Message);
            _logger.LogError(ex, "Failed to backup driver {InfName}.", infName);
        }
    }

    [RelayCommand]
    private async Task BackupAllThirdPartyAsync(CancellationToken ct)
    {
        if (_allDrivers.Count == 0)
            return;

        try
        {
            if (!_ipcClient.IsConnected)
                await _ipcClient.ConnectAsync(ct);

            var progress = new Progress<OperationProgress>(p => StatusText = p.Message ?? StatusText);
            var created = await _backupService.BackupAllThirdPartyAsync(_allDrivers, progress, ct);
            await Backups.LoadBackupsAsync();
            StatusText = string.Format(Strings.StatusBackupAllDone, created.Count);
        }
        catch (Exception ex)
        {
            StatusText = string.Format(Strings.StatusError, ex.Message);
            _logger.LogError(ex, "Failed to backup all third-party drivers.");
        }
    }

    [RelayCommand]
    private async Task AskAiAsync()
    {
        if (SelectedDriver is null)
            return;

        SelectedTabIndex = 6; // Індекс вкладки "AI-Діагностика"
        await AiDiagnostic.AskAboutDriverAsync(SelectedDriver);
    }

    [RelayCommand]
    private async Task AskAiAboutPackageAsync()
    {
        if (DriverStore.SelectedPackage is null)
            return;

        var pkg = DriverStore.SelectedPackage;
        SelectedTabIndex = 6; // Перемикаємо на вкладку AI-Діагностики
        await AiDiagnostic.AskAboutPackageAsync(pkg.PublishedName, pkg.OriginalName, pkg.RawVersion, pkg.DriverDate);
    }
}