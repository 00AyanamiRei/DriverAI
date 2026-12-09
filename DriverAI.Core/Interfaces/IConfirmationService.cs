using DriverAI.Core.Models;

namespace DriverAI.Core.Interfaces;

public interface IConfirmationService
{
    Task<bool> ConfirmRemovalDryRunAsync(RemovalDryRunResult dryRun);
    Task<bool> ConfirmContinueWithoutRestorePointAsync(RestorePointStatus status);
}