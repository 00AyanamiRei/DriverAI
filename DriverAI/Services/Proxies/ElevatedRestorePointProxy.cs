using DriverAI.Core.Ipc;

namespace DriverAI.Services.Proxies;

public sealed class ElevatedRestorePointProxy
{
    private readonly ElevatedIpcClient _ipcClient;

    public ElevatedRestorePointProxy(ElevatedIpcClient ipcClient)
    {
        _ipcClient = ipcClient;
    }

    public Task<ElevatedResponse> PingElevatedAsync(CancellationToken ct = default)
        => _ipcClient.SendAsync(ElevatedCommandType.Ping, ct: ct);
}