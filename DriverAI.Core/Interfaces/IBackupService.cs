using DriverAI.Core.Models;
using OperationProgress = DriverAI.Core.Ipc.OperationProgress;

namespace DriverAI.Core.Interfaces;

public interface IBackupService
{
    Task<DriverBackupInfo> CreateBackupAsync(
        DriverInfo driver,
        IProgress<OperationProgress>? progress = null,
        CancellationToken ct = default);

    Task<IReadOnlyList<DriverBackupInfo>> GetBackupsAsync(CancellationToken ct = default);

    Task RestoreBackupAsync(
        DriverBackupInfo backup,
        IProgress<OperationProgress>? progress = null,
        CancellationToken ct = default);

    Task DeleteBackupAsync(string backupId, CancellationToken ct = default);

    Task<IReadOnlyList<DriverBackupInfo>> BackupAllThirdPartyAsync(
    IEnumerable<DriverInfo> drivers,
    IProgress<OperationProgress>? progress = null,
    CancellationToken ct = default);
}