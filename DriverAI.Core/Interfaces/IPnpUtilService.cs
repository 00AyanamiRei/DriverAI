using DriverAI.Core.Models;

namespace DriverAI.Core.Interfaces;

public interface IPnpUtilService
{
    Task<PnpUtilResult> EnumDriversXmlAsync(CancellationToken ct = default);
    Task<PnpUtilResult> EnumDisconnectedDevicesAsync(CancellationToken ct = default);
    Task<PnpUtilResult> ExportDriverAsync(string publishedName, string destinationFolder, CancellationToken ct = default);
    Task<PnpUtilResult> ExportAllDriversAsync(string destinationFolder, IProgress<OperationProgress>? progress = null, CancellationToken ct = default);
    Task<PnpUtilResult> DeleteDriverAsync(string publishedName, bool force = false, CancellationToken ct = default);
    Task<PnpUtilResult> AddAndInstallDriverAsync(string infPath, CancellationToken ct = default);
}