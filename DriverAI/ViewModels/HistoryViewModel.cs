using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DriverAI.Core.Interfaces;
using DriverAI.Core.Models;
using DriverAI.Core.Services;
using DriverAI.Resources;
using OperationProgress = DriverAI.Core.Ipc.OperationProgress;

namespace DriverAI.ViewModels;

public partial class HistoryViewModel : ViewModelBase
{
    private readonly IHistoryService _historyService;
    private readonly DriverRemovalPipeline _pipeline;

    [ObservableProperty]
    private ObservableCollection<DriverOperationRecord> _records = [];

    [ObservableProperty]
    private DriverOperationRecord? _selectedRecord;

    [ObservableProperty]
    private bool _isBusy;

    [ObservableProperty]
    private string _statusMessage = string.Empty;

    public HistoryViewModel(IHistoryService historyService, DriverRemovalPipeline pipeline)
    {
        _historyService = historyService;
        _pipeline = pipeline;
    }

    [RelayCommand]
    public async Task LoadHistoryAsync(CancellationToken ct = default)
    {
        var items = await _historyService.GetHistoryAsync(ct);
        Records = new ObservableCollection<DriverOperationRecord>(items);
    }

    private bool CanRollbackSelected() =>
        !IsBusy &&
        SelectedRecord is not null &&
        SelectedRecord.Status == DriverOperationStatus.Succeeded &&
        !string.IsNullOrWhiteSpace(SelectedRecord.BackupId);

    partial void OnSelectedRecordChanged(DriverOperationRecord? value) =>
        RollbackSelectedCommand.NotifyCanExecuteChanged();

    [RelayCommand(CanExecute = nameof(CanRollbackSelected))]
    private async Task RollbackSelectedAsync(CancellationToken ct)
    {
        if (SelectedRecord is null)
            return;

        try
        {
            IsBusy = true;
            var progress = new Progress<OperationProgress>(p => StatusMessage = p.Message ?? StatusMessage);
            var ok = await _pipeline.RollbackAsync(SelectedRecord, progress, ct);

            if (ok)
            {
                StatusMessage = string.Format(Strings.StatusRolledBack, SelectedRecord.InfName ?? SelectedRecord.DeviceName);
                await LoadHistoryAsync(ct);
            }
            else
            {
                StatusMessage = Strings.StatusBackupNotFound;
            }
        }
        catch (Exception ex)
        {
            StatusMessage = ex.Message;
        }
        finally
        {
            IsBusy = false;
            RollbackSelectedCommand.NotifyCanExecuteChanged();
        }
    }
}