using DriverAI.Core.Ipc;

namespace DriverAI.Services.Proxies;

public sealed class ElevatedPnpUtilProxy
{
    private readonly ElevatedIpcClient _ipcClient;

    public ElevatedPnpUtilProxy(ElevatedIpcClient ipcClient)
    {
        _ipcClient = ipcClient;
    }

    public async Task<ElevatedResponse> RemoveDriverAsync(
        string infName,
        IProgress<OperationProgress>? progress = null,
        CancellationToken ct = default)
    {
        return await _ipcClient.SendAsync(
            ElevatedCommandType.RemoveDriver,
            infName: infName,
            progress: progress,
            ct: ct);
    }

    public async Task<ElevatedResponse> InstallDriverAsync(
        string infPath,
        IProgress<OperationProgress>? progress = null,
        CancellationToken ct = default)
    {
        return await _ipcClient.SendAsync(
            ElevatedCommandType.InstallDriver,
            targetPath: infPath,
            progress: progress,
            ct: ct);
    }
}