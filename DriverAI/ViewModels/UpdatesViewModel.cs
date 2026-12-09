using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DriverAI.Core.Interfaces;
using DriverAI.Core.Models;
using DriverAI.Resources;
using OperationProgress = DriverAI.Core.Ipc.OperationProgress;

namespace DriverAI.ViewModels;

public partial class UpdatesViewModel : ViewModelBase
{
    private readonly IDriverUpdateService _updateService;
    private readonly IIgnoreListService _ignoreListService;
    private readonly IRestorePointService _restorePointService;
    private readonly IConfirmationService _confirmationService;

    private IReadOnlyList<DriverUpdateInfo> _allUpdates = [];
    private IReadOnlyList<IgnoredDriverEntry> _ignoreList = [];

    [ObservableProperty]
    private ObservableCollection<DriverUpdateInfo> _updates = [];

    [ObservableProperty]
    private DriverUpdateInfo? _selectedUpdate;

    [ObservableProperty]
    private bool _isBusy;

    [ObservableProperty]
    private int _progressPercent;

    [ObservableProperty]
    private string _statusMessage = Strings.StatusReady;

    public UpdatesViewModel(
        IDriverUpdateService updateService,
        IIgnoreListService ignoreListService,
        IRestorePointService restorePointService,
        IConfirmationService confirmationService)
    {
        _updateService = updateService;
        _ignoreListService = ignoreListService;
        _restorePointService = restorePointService;
        _confirmationService = confirmationService;
    }

    private bool CanActOnSelected() => !IsBusy && SelectedUpdate is not null;
    private bool CanUpdateAll() => !IsBusy && Updates.Count > 0;

    partial void OnSelectedUpdateChanged(DriverUpdateInfo? value)
    {
        InstallSelectedCommand.NotifyCanExecuteChanged();
        IgnoreSelectedCommand.NotifyCanExecuteChanged();
    }

    partial void OnIsBusyChanged(bool value)
    {
        SearchUpdatesCommand.NotifyCanExecuteChanged();
        InstallSelectedCommand.NotifyCanExecuteChanged();
        UpdateAllCommand.NotifyCanExecuteChanged();
        IgnoreSelectedCommand.NotifyCanExecuteChanged();
    }

    [RelayCommand]
    public async Task SearchUpdatesAsync(CancellationToken ct = default)
    {
        if (IsBusy) return;

        try
        {
            IsBusy = true;
            ProgressPercent = 0;
            StatusMessage = Strings.StatusSearchingUpdates;

            var progress = new Progress<OperationProgress>(p =>
            {
                ProgressPercent = p.Percentage;
                if (!string.IsNullOrWhiteSpace(p.Message))
                    StatusMessage = p.Message;
            });

            _ignoreList = await _ignoreListService.GetAllAsync(ct);
            _allUpdates = await _updateService.SearchUpdatesAsync(progress, ct);

            ApplyIgnoreFilter();
            StatusMessage = string.Format(Strings.StatusUpdatesFound, Updates.Count);
        }
        catch (OperationCanceledException)
        {
            StatusMessage = Strings.StatusCancelled;
        }
        catch (Exception ex)
        {
            StatusMessage = string.Format(Strings.StatusError, ex.Message);
        }
        finally
        {
            IsBusy = false;
            UpdateAllCommand.NotifyCanExecuteChanged();
        }
    }

    [RelayCommand(CanExecute = nameof(CanActOnSelected))]
    private async Task InstallSelectedAsync(CancellationToken ct = default)
    {
        if (SelectedUpdate is null || IsBusy) return;

        try
        {
            IsBusy = true;
            ProgressPercent = 0;

            var progress = new Progress<OperationProgress>(p =>
            {
                ProgressPercent = p.Percentage;
                if (!string.IsNullOrWhiteSpace(p.Message))
                    StatusMessage = p.Message;
            });

            var result = await _updateService.InstallUpdateAsync(SelectedUpdate, progress, ct);
            if (result.Success)
            {
                StatusMessage = result.RebootRequired
                    ? string.Format(Strings.StatusUpdateInstalledReboot, SelectedUpdate.Title)
                    : string.Format(Strings.StatusUpdateInstalled, SelectedUpdate.Title);

                Updates.Remove(SelectedUpdate);
            }
            else
            {
                StatusMessage = string.Format(Strings.StatusUpdateFailed, result.ErrorMessage ?? "Unknown error");
            }
        }
        catch (Exception ex)
        {
            StatusMessage = string.Format(Strings.StatusError, ex.Message);
        }
        finally
        {
            IsBusy = false;
            UpdateAllCommand.NotifyCanExecuteChanged();
        }
    }

    [RelayCommand(CanExecute = nameof(CanUpdateAll))]
    private async Task UpdateAllAsync(CancellationToken ct = default)
    {
        if (Updates.Count == 0 || IsBusy) return;

        try
        {
            IsBusy = true;
            ProgressPercent = 5;
            StatusMessage = Strings.StatusCreatingBatchRestorePoint;

            // Пакетна точка відновлення перед «Оновити все»
            var rpStatus = await _restorePointService.CreateRestorePointAsync("DriverAI Batch Driver Update", ct);
            if (rpStatus != RestorePointStatus.Created)
            {
                if (!await _confirmationService.ConfirmContinueWithoutRestorePointAsync(rpStatus))
                {
                    StatusMessage = Strings.StatusCancelled;
                    return;
                }
            }

            var toInstall = Updates.ToList();
            int succeeded = 0;
            bool rebootRequired = false;

            for (int i = 0; i < toInstall.Count; i++)
            {
                ct.ThrowIfCancellationRequested();
                var update = toInstall[i];
                ProgressPercent = (int)((i / (double)toInstall.Count) * 90) + 10;
                StatusMessage = $"[{i + 1}/{toInstall.Count}] {update.Title}";

                var result = await _updateService.InstallUpdateAsync(update, ct: ct);
                if (result.Success)
                {
                    succeeded++;
                    rebootRequired |= result.RebootRequired;
                    Updates.Remove(update);
                }
            }

            ProgressPercent = 100;
            StatusMessage = rebootRequired
                ? string.Format(Strings.StatusBatchUpdateDoneReboot, succeeded, toInstall.Count)
                : string.Format(Strings.StatusBatchUpdateDone, succeeded, toInstall.Count);
        }
        catch (OperationCanceledException)
        {
            StatusMessage = Strings.StatusCancelled;
        }
        catch (Exception ex)
        {
            StatusMessage = string.Format(Strings.StatusError, ex.Message);
        }
        finally
        {
            IsBusy = false;
            UpdateAllCommand.NotifyCanExecuteChanged();
        }
    }

    [RelayCommand(CanExecute = nameof(CanActOnSelected))]
    private async Task IgnoreSelectedAsync(CancellationToken ct = default)
    {
        if (SelectedUpdate is null) return;

        var key = SelectedUpdate.HardwareId ?? SelectedUpdate.UpdateId;
        var entry = new IgnoredDriverEntry(key, SelectedUpdate.DriverVersion, DateTimeOffset.UtcNow);

        await _ignoreListService.AddAsync(entry, ct);
        _ignoreList = await _ignoreListService.GetAllAsync(ct);

        ApplyIgnoreFilter();
        StatusMessage = string.Format(Strings.StatusUpdateIgnored, SelectedUpdate?.Title ?? key);
    }

    private void ApplyIgnoreFilter()
    {
        var visible = _allUpdates.Where(u =>
        {
            var key = u.HardwareId ?? u.UpdateId;
            return !_ignoreListService.IsIgnored(_ignoreList, key, u.DriverVersion);
        });

        Updates = new ObservableCollection<DriverUpdateInfo>(visible);
    }
}