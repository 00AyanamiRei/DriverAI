using DriverAI.Core.Interfaces;
using DriverAI.Core.Ipc;

namespace DriverAI.Services.Proxies;

public sealed class ElevatedRestorePointProxy : IRestorePointService
{
    private readonly ElevatedIpcClient _ipcClient;

    public ElevatedRestorePointProxy(ElevatedIpcClient ipcClient)
    {
        _ipcClient = ipcClient;
    }

    public async Task<RestorePointStatus> CreateRestorePointAsync(
        string description,
        CancellationToken ct = default)
    {
        if (!_ipcClient.IsConnected)
            await _ipcClient.ConnectAsync(ct);

        var response = await _ipcClient.SendAsync(
            ElevatedCommandType.CreateRestorePoint,
            targetPath: description,
            ct: ct);

        if (response.Success)
            return RestorePointStatus.Created;

        return Enum.TryParse<RestorePointStatus>(response.Message, ignoreCase: true, out var status)
            ? status
            : RestorePointStatus.Failed;
    }
}