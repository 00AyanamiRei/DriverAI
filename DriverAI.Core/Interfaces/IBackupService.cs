using DriverAI.Core.Models;

namespace DriverAI.Core.Interfaces;

public interface IBackupService
{
    Task<string> BackupDriverAsync(DriverInfo driver, string backupRootFolder, CancellationToken ct = default);
    Task<string> BackupAllDriversAsync(string backupRootFolder, IProgress<OperationProgress>? progress = null, CancellationToken ct = default);
    Task RestoreDriverAsync(string backupFolder, CancellationToken ct = default);
}