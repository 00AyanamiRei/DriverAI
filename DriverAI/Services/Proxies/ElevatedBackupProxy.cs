using DriverAI.Core.Interfaces;
using DriverAI.Core.Models;
using DriverAI.Core.Services;
using OperationProgress = DriverAI.Core.Ipc.OperationProgress;

namespace DriverAI.Services.Proxies;

public sealed class ElevatedBackupProxy : IBackupService
{
    private readonly BackupService _inner;

    public ElevatedBackupProxy(BackupService inner)
    {
        _inner = inner;
    }

    public Task<DriverBackupInfo> CreateBackupAsync(
        DriverInfo driver,
        IProgress<OperationProgress>? progress = null,
        CancellationToken ct = default)
        => _inner.CreateBackupAsync(driver, progress, ct);

    public Task<IReadOnlyList<DriverBackupInfo>> GetBackupsAsync(CancellationToken ct = default)
        => _inner.GetBackupsAsync(ct);

    public Task RestoreBackupAsync(
        DriverBackupInfo backup,
        IProgress<OperationProgress>? progress = null,
        CancellationToken ct = default)
        => _inner.RestoreBackupAsync(backup, progress, ct);

    public Task DeleteBackupAsync(string backupId, CancellationToken ct = default)
        => _inner.DeleteBackupAsync(backupId, ct);
    public Task<IReadOnlyList<DriverBackupInfo>> BackupAllThirdPartyAsync(
            IEnumerable<DriverInfo> drivers,
            IProgress<OperationProgress>? progress = null,
            CancellationToken ct = default)
            => _inner.BackupAllThirdPartyAsync(drivers, progress, ct);
}