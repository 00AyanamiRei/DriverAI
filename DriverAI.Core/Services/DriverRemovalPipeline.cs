    using DriverAI.Core.Interfaces;
    using DriverAI.Core.Ipc;
    using DriverAI.Core.Models;
    using OperationProgress = DriverAI.Core.Ipc.OperationProgress;

    namespace DriverAI.Core.Services;

    public sealed class DriverRemovalPipeline
    {
        private readonly IBackupService _backupService;
        private readonly IRestorePointService _restorePointService;
        private readonly IHistoryService _historyService;
        private readonly ElevatedIpcClient _ipcClient;
        private readonly IPrinterDependencyChecker? _printerChecker;
        private readonly ISettingsService? _settingsService;

        public DriverRemovalPipeline(
            IBackupService backupService,
            IRestorePointService restorePointService,
            IHistoryService historyService,
            ElevatedIpcClient ipcClient,
            IPrinterDependencyChecker? printerChecker = null,
            ISettingsService? settingsService = null)
        {
            _backupService = backupService;
            _restorePointService = restorePointService;
            _historyService = historyService;
            _ipcClient = ipcClient;
            _printerChecker = printerChecker;
            _settingsService = settingsService;
        }

        public RemovalDryRunResult PrepareDryRun(DriverInfo driver)
        {
            if (string.IsNullOrWhiteSpace(driver.InfName))
            {
                return new RemovalDryRunResult(
                    driver,
                    CanRemove: false,
                    BlockReason: "Driver has no INF package and cannot be exported or removed safely.",
                    AffectedDevicesOrPrinters: [],
                    WillCreatePreBackup: false,
                    WillCreateRestorePoint: false);
            }

            var willBackup = _settingsService?.Current.CreatePreBackupBeforeRemoval ?? true;
            var willRestorePoint = _settingsService?.Current.CreateRestorePointBeforeChanges ?? true;

            if (driver.IsPrinterDriver)
            {
                var dependentPrinters = _printerChecker?.GetDependentPrinters(driver.DeviceName) ?? [];
                return new RemovalDryRunResult(
                    driver,
                    CanRemove: true,
                    BlockReason: null,
                    AffectedDevicesOrPrinters: dependentPrinters,
                    WillCreatePreBackup: willBackup,
                    WillCreateRestorePoint: willRestorePoint);
            }

            if (!driver.InfName.StartsWith("oem", StringComparison.OrdinalIgnoreCase))
            {
                return new RemovalDryRunResult(
                    driver,
                    CanRemove: false,
                    BlockReason: "Inbox Windows drivers cannot be removed.",
                    AffectedDevicesOrPrinters: [],
                    WillCreatePreBackup: false,
                    WillCreateRestorePoint: false);
            }

            return new RemovalDryRunResult(
                driver,
                CanRemove: true,
                BlockReason: null,
                AffectedDevicesOrPrinters: [driver.DeviceName],
                WillCreatePreBackup: willBackup,
                WillCreateRestorePoint: willRestorePoint);
        }

        public async Task<RemovalExecutionResult> ExecuteRemovalAsync(
            DriverInfo driver,
            RestorePointPolicy restorePointPolicy = RestorePointPolicy.Require,
            IProgress<OperationProgress>? progress = null,
            CancellationToken ct = default)
        {
            var dryRun = PrepareDryRun(driver);
            if (!dryRun.CanRemove)
            {
                return new RemovalExecutionResult(
                    DriverOperationStatus.Failed,
                    Message: dryRun.BlockReason);
            }

            var shouldBackup = _settingsService?.Current.CreatePreBackupBeforeRemoval ?? true;
            var shouldCreateRestorePoint = _settingsService?.Current.CreateRestorePointBeforeChanges ?? true;

            // 1. Pre-backup (якщо увімкнено в налаштуваннях)
            DriverBackupInfo? backup = null;
            if (shouldBackup)
            {
                progress?.Report(new OperationProgress(10, $"Creating pre-removal backup for {driver.InfName}..."));
                try
                {
                    backup = await _backupService.CreateBackupAsync(driver, progress, ct);
                }
                catch (Exception ex)
                {
                    return new RemovalExecutionResult(
                        DriverOperationStatus.Failed,
                        Message: $"Pre-backup failed: {ex.Message}");
                }
            }

            // 2. Restore Point (якщо увімкнено в налаштуваннях)
            var rpStatus = RestorePointStatus.Created;
            if (shouldCreateRestorePoint)
            {
                progress?.Report(new OperationProgress(40, "Creating Windows System Restore Point..."));
                rpStatus = await _restorePointService.CreateRestorePointAsync(
                    $"DriverAI: Remove {driver.DeviceName} ({driver.InfName})",
                    ct);

                if (rpStatus is RestorePointStatus.FrequencyLimitReached or RestorePointStatus.ProtectionDisabled
                    && restorePointPolicy == RestorePointPolicy.Require)
                {
                    return new RemovalExecutionResult(
                        DriverOperationStatus.RequiresUserDecision,
                        RestorePointStatus: rpStatus,
                        Message: rpStatus == RestorePointStatus.FrequencyLimitReached
                            ? "A restore point was already created in the last 24 hours."
                            : "System Protection is disabled on this drive.");
                }
            }

            // 3. Виконання видалення
            progress?.Report(new OperationProgress(70, $"Removing {driver.DeviceName}..."));
            if (!_ipcClient.IsConnected)
                await _ipcClient.ConnectAsync(ct);

            ElevatedResponse response = driver.IsPrinterDriver
                ? await _ipcClient.SendAsync(ElevatedCommandType.RemovePrinterDriver, targetPath: driver.DeviceName, ct: ct)
                : await _ipcClient.SendAsync(ElevatedCommandType.RemoveDriver, infName: driver.InfName, ct: ct);

            var opStatus = response.Success ? DriverOperationStatus.Succeeded : DriverOperationStatus.Failed;

            // 4. Запис в історію
            var record = new DriverOperationRecord(
                OperationId: Guid.NewGuid().ToString("N"),
                Timestamp: DateTimeOffset.UtcNow,
                DeviceName: driver.DeviceName,
                InfName: driver.InfName,
                IsPrinterDriver: driver.IsPrinterDriver,
                BackupId: backup?.BackupId,
                RestorePointStatus: rpStatus,
                Status: opStatus,
                ErrorMessage: response.Success ? null : response.Message);

            await _historyService.AddRecordAsync(record, ct);
            progress?.Report(new OperationProgress(100, response.Success ? "Driver removed." : "Removal failed."));

            return new RemovalExecutionResult(opStatus, rpStatus, record, response.Message);
        }

        public async Task<bool> RollbackAsync(
            DriverOperationRecord record,
            IProgress<OperationProgress>? progress = null,
            CancellationToken ct = default)
        {
            if (string.IsNullOrWhiteSpace(record.BackupId))
                return false;

            var backups = await _backupService.GetBackupsAsync(ct);
            var backup = backups.FirstOrDefault(b => b.BackupId == record.BackupId);
            if (backup is null)
                return false;

            await _backupService.RestoreBackupAsync(backup, progress, ct);
            await _historyService.MarkRolledBackAsync(record.OperationId, ct);
            return true;
        }
    }