using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Input;
using DriverAI.Core.Interfaces;
using DriverAI.Core.Models;
using DriverAI.Resources;
using OperationProgress = DriverAI.Core.Ipc.OperationProgress;

namespace DriverAI.ViewModels;

public sealed class BackupsViewModel : INotifyPropertyChanged
{
    private readonly IBackupService _backupService;
    private DriverBackupInfo? _selectedBackup;
    private bool _isBusy;
    private int _progressPercent;
    private string _statusMessage = string.Empty;

    public BackupsViewModel(IBackupService backupService)
    {
        _backupService = backupService;
        RefreshCommand = new AsyncCommand(LoadBackupsAsync, () => !IsBusy);
        RestoreCommand = new AsyncCommand(RestoreSelectedAsync, () => !IsBusy && SelectedBackup is not null);
        DeleteCommand = new AsyncCommand(DeleteSelectedAsync, () => !IsBusy && SelectedBackup is not null);
    }

    public ObservableCollection<DriverBackupInfo> Backups { get; } = [];

    public DriverBackupInfo? SelectedBackup
    {
        get => _selectedBackup;
        set
        {
            if (SetField(ref _selectedBackup, value))
                RaiseCommandsCanExecuteChanged();
        }
    }

    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            if (SetField(ref _isBusy, value))
                RaiseCommandsCanExecuteChanged();
        }
    }

    public int ProgressPercent
    {
        get => _progressPercent;
        private set => SetField(ref _progressPercent, value);
    }

    public string StatusMessage
    {
        get => _statusMessage;
        private set => SetField(ref _statusMessage, value);
    }

    public ICommand RefreshCommand { get; }
    public ICommand RestoreCommand { get; }
    public ICommand DeleteCommand { get; }

    public async Task LoadBackupsAsync()
    {
        IsBusy = true;
        StatusMessage = Strings.BackupsLoading;
        try
        {
            var items = await _backupService.GetBackupsAsync();
            Backups.Clear();
            foreach (var item in items)
                Backups.Add(item);

            StatusMessage = string.Format(Strings.BackupsFoundCount, Backups.Count);
        }
        catch (Exception ex)
        {
            StatusMessage = string.Format(Strings.BackupsLoadError, ex.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task RestoreSelectedAsync()
    {
        if (SelectedBackup is null)
            return;

        IsBusy = true;
        ProgressPercent = 0;
        StatusMessage = string.Format(Strings.BackupRestoring, SelectedBackup.InfName);

        var progress = new Progress<OperationProgress>(p =>
        {
            ProgressPercent = p.Percentage;
            if (!string.IsNullOrWhiteSpace(p.Message))
                StatusMessage = p.Message;
        });

        try
        {
            await _backupService.RestoreBackupAsync(SelectedBackup, progress);
            ProgressPercent = 100;
            StatusMessage = string.Format(Strings.BackupRestored, SelectedBackup.InfName);
        }
        catch (Exception ex)
        {
            StatusMessage = string.Format(Strings.BackupRestoreError, ex.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task DeleteSelectedAsync()
    {
        if (SelectedBackup is null)
            return;

        IsBusy = true;
        try
        {
            await _backupService.DeleteBackupAsync(SelectedBackup.BackupId);
            Backups.Remove(SelectedBackup);
            SelectedBackup = null;
            StatusMessage = Strings.BackupDeleted;
        }
        catch (Exception ex)
        {
            StatusMessage = string.Format(Strings.BackupDeleteError, ex.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private void RaiseCommandsCanExecuteChanged()
    {
        (RefreshCommand as AsyncCommand)?.RaiseCanExecuteChanged();
        (RestoreCommand as AsyncCommand)?.RaiseCanExecuteChanged();
        (DeleteCommand as AsyncCommand)?.RaiseCanExecuteChanged();
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private bool SetField<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
            return false;
        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        return true;
    }

    private sealed class AsyncCommand(Func<Task> execute, Func<bool>? canExecute = null) : ICommand
    {
        public event EventHandler? CanExecuteChanged;
        public bool CanExecute(object? parameter) => canExecute?.Invoke() ?? true;
        public async void Execute(object? parameter) => await execute();
        public void RaiseCanExecuteChanged() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);
    }
}