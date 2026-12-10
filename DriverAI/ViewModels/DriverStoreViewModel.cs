using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DriverAI.Core.Interfaces;
using DriverAI.Core.Models;
using DriverAI.Core.Services;
using DriverAI.Resources;

namespace DriverAI.ViewModels;

public partial class DriverStoreViewModel : ViewModelBase
{
    private readonly DriverStoreService _storeService;
    private readonly DriverRemovalPipeline _removalPipeline;
    private readonly IConfirmationService _confirmationService;

    private IReadOnlyList<DriverStorePackage> _allPackages = [];

    [ObservableProperty]
    private ObservableCollection<DriverStorePackage> _packages = [];

    [ObservableProperty]
    private DriverStorePackage? _selectedPackage;

    [ObservableProperty]
    private bool _showDuplicatesOnly = true;

    [ObservableProperty]
    private bool _isBusy;

    [ObservableProperty]
    private string _statusMessage = Strings.StatusReady;

    public DriverStoreViewModel(
        DriverStoreService storeService,
        DriverRemovalPipeline removalPipeline,
        IConfirmationService confirmationService)
    {
        _storeService = storeService;
        _removalPipeline = removalPipeline;
        _confirmationService = confirmationService;
    }

    private bool CanRemoveSelected() => !IsBusy && SelectedPackage is not null;

    partial void OnSelectedPackageChanged(DriverStorePackage? value) =>
        RemoveSelectedCommand.NotifyCanExecuteChanged();

    partial void OnIsBusyChanged(bool value)
    {
        LoadPackagesCommand.NotifyCanExecuteChanged();
        RemoveSelectedCommand.NotifyCanExecuteChanged();
    }

    partial void OnShowDuplicatesOnlyChanged(bool value) => ApplyFilter();

    [RelayCommand]
    public async Task LoadPackagesAsync(CancellationToken ct = default)
    {
        if (IsBusy) return;

        try
        {
            IsBusy = true;
            StatusMessage = Strings.StatusScanningDriverStore;
            _allPackages = await _storeService.GetPackagesAsync(ct);
            ApplyFilter();
            StatusMessage = string.Format(Strings.StatusDriverStoreLoaded, Packages.Count);
        }
        catch (Exception ex)
        {
            StatusMessage = string.Format(Strings.StatusError, ex.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand(CanExecute = nameof(CanRemoveSelected))]
    private async Task RemoveSelectedAsync(CancellationToken ct = default)
    {
        if (SelectedPackage is null || IsBusy) return;

        try
        {
            IsBusy = true;
            var driverInfo = new DriverInfo
            {
                Id = SelectedPackage.PublishedName,
                DeviceName = $"{SelectedPackage.OriginalName} ({SelectedPackage.ProviderName})",
                Manufacturer = SelectedPackage.ProviderName,
                InfName = SelectedPackage.PublishedName,
                DriverVersion = SelectedPackage.RawVersion,
                DriverDate = SelectedPackage.DriverDate,
                IsSigned = true
            };

            var dryRun = _removalPipeline.PrepareDryRun(driverInfo);
            if (!dryRun.CanRemove)
            {
                StatusMessage = string.Format(Strings.StatusError, dryRun.BlockReason ?? "Cannot remove package");
                return;
            }

            if (!await _confirmationService.ConfirmRemovalDryRunAsync(dryRun))
            {
                StatusMessage = Strings.StatusCancelled;
                return;
            }

            var result = await _removalPipeline.ExecuteRemovalAsync(driverInfo, RestorePointPolicy.Require, ct: ct);

            if (result.Status == DriverOperationStatus.RequiresUserDecision && result.RestorePointStatus is { } rpStatus)
            {
                if (!await _confirmationService.ConfirmContinueWithoutRestorePointAsync(rpStatus))
                {
                    StatusMessage = Strings.StatusCancelled;
                    return;
                }

                result = await _removalPipeline.ExecuteRemovalAsync(driverInfo, RestorePointPolicy.ContinueWithout, ct: ct);
            }

            if (result.Status == DriverOperationStatus.Succeeded)
            {
                StatusMessage = string.Format(Strings.StatusDriverRemoved, SelectedPackage.PublishedName);
                await LoadPackagesAsync(ct);
            }
            else
            {
                StatusMessage = string.Format(Strings.StatusError, result.Message ?? "Removal failed");
            }
        }
        catch (Exception ex)
        {
            StatusMessage = string.Format(Strings.StatusError, ex.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private void ApplyFilter()
    {
        var filtered = ShowDuplicatesOnly
            ? _allPackages.Where(p => p.IsOutdatedDuplicate)
            : _allPackages;

        Packages = new ObservableCollection<DriverStorePackage>(filtered);
    }
}