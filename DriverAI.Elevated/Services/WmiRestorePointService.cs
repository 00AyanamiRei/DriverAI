using System.Management;
using System.Runtime.Versioning;
using DriverAI.Core.Interfaces;

namespace DriverAI.Elevated.Services;

[SupportedOSPlatform("windows")]
public sealed class WmiRestorePointService : IRestorePointService
{
    private const uint BeginSystemChange = 100;
    private const uint DeviceDriverInstall = 10;

    public Task<RestorePointStatus> CreateRestorePointAsync(
        string description,
        CancellationToken ct = default)
    {
        return Task.Run(() =>
        {
            ct.ThrowIfCancellationRequested();

            try
            {
                var scope = new ManagementScope(@"\\.\root\default");
                scope.Connect();

                using var restoreClass = new ManagementClass(scope, new ManagementPath("SystemRestore"), null);
                using var inParams = restoreClass.GetMethodParameters("CreateRestorePoint");

                inParams["Description"] = string.IsNullOrWhiteSpace(description)
                    ? "DriverAI Safety Restore Point"
                    : description;
                inParams["RestorePointType"] = DeviceDriverInstall;
                inParams["EventType"] = BeginSystemChange;

                using var outParams = restoreClass.InvokeMethod("CreateRestorePoint", inParams, null);
                var returnValue = Convert.ToUInt32(outParams["ReturnValue"]);

                return returnValue switch
                {
                    0 => RestorePointStatus.Created,
                    1058 => RestorePointStatus.ProtectionDisabled,
                    1359 => RestorePointStatus.FrequencyLimitReached,
                    _ => RestorePointStatus.Failed
                };
            }
            catch (ManagementException ex) when (ex.ErrorCode == ManagementStatus.ProviderLoadFailure ||
                                                 ex.Message.Contains("disabled", StringComparison.OrdinalIgnoreCase))
            {
                return RestorePointStatus.ProtectionDisabled;
            }
            catch
            {
                return RestorePointStatus.Failed;
            }
        }, ct);
    }
}