using DriverAI.Core.Ipc;
using DriverAI.Core.Models;
using OperationProgress = DriverAI.Core.Ipc.OperationProgress;

namespace DriverAI.Core.Interfaces;

public interface IDriverUpdateService
{
    Task<IReadOnlyList<DriverUpdateInfo>> SearchUpdatesAsync(
        IProgress<OperationProgress>? progress = null,
        CancellationToken ct = default);

    Task<UpdateInstallResult> InstallUpdateAsync(
        DriverUpdateInfo update,
        IProgress<OperationProgress>? progress = null,
        CancellationToken ct = default);
}