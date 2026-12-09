using System.Text.Json;
using DriverAI.Core.Interfaces;
using DriverAI.Core.Ipc;
using DriverAI.Core.Models;
using OperationProgress = DriverAI.Core.Ipc.OperationProgress;

namespace DriverAI.Core.Services;

public sealed class ElevatedDriverUpdateService : IDriverUpdateService
{
    private readonly ElevatedIpcClient _ipcClient;

    public ElevatedDriverUpdateService(ElevatedIpcClient ipcClient)
    {
        _ipcClient = ipcClient;
    }

    public async Task<IReadOnlyList<DriverUpdateInfo>> SearchUpdatesAsync(
        IProgress<OperationProgress>? progress = null,
        CancellationToken ct = default)
    {
        if (!_ipcClient.IsConnected)
            await _ipcClient.ConnectAsync(ct);

        progress?.Report(new OperationProgress(10, "Searching for driver updates...", IsIndeterminate: true));
        var response = await _ipcClient.SendAsync(ElevatedCommandType.SearchDriverUpdates, ct: ct);

        if (!response.Success || string.IsNullOrWhiteSpace(response.Message))
            return [];

        return JsonSerializer.Deserialize<List<DriverUpdateInfo>>(response.Message) ?? [];
    }

    public async Task<UpdateInstallResult> InstallUpdateAsync(
        DriverUpdateInfo update,
        IProgress<OperationProgress>? progress = null,
        CancellationToken ct = default)
    {
        if (!_ipcClient.IsConnected)
            await _ipcClient.ConnectAsync(ct);

        var command = update.Source == UpdateSource.MicrosoftUpdateCatalog
            ? ElevatedCommandType.InstallCatalogUpdate
            : ElevatedCommandType.InstallDriverUpdate;

        var payload = JsonSerializer.Serialize(update);
        var response = await _ipcClient.SendAsync(command, targetPath: payload, ct: ct);

        if (!string.IsNullOrWhiteSpace(response.Message))
        {
            try
            {
                var result = JsonSerializer.Deserialize<UpdateInstallResult>(response.Message);
                if (result is not null)
                    return result;
            }
            catch
            {
                // Fallback, якщо повідомлення не у форматі JSON
            }
        }

        return new UpdateInstallResult(
            update.UpdateId,
            response.Success,
            RebootRequired: false,
            ErrorMessage: response.Success ? null : response.Message);
    }
}