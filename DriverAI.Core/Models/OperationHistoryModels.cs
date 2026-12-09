using DriverAI.Core.Interfaces;

namespace DriverAI.Core.Models;

public enum RestorePointPolicy
{
    Require,          // Зупинитись і запитати користувача при FrequencyLimitReached / ProtectionDisabled
    ContinueWithout   // Користувач підтвердив продовження без точки відновлення
}

public sealed record RemovalDryRunResult(
    DriverInfo Driver,
    bool CanRemove,
    string? BlockReason,
    IReadOnlyList<string> AffectedDevicesOrPrinters,
    bool WillCreatePreBackup,
    bool WillCreateRestorePoint);

public enum DriverOperationStatus
{
    Succeeded,
    Failed,
    RolledBack,
    RequiresUserDecision // Потрібен діалог для FrequencyLimitReached або ProtectionDisabled
}

public sealed record DriverOperationRecord(
    string OperationId,
    DateTimeOffset Timestamp,
    string DeviceName,
    string? InfName,
    bool IsPrinterDriver,
    string? BackupId,
    RestorePointStatus RestorePointStatus,
    DriverOperationStatus Status,
    string? ErrorMessage = null);

public sealed record RemovalExecutionResult(
    DriverOperationStatus Status,
    RestorePointStatus? RestorePointStatus = null,
    DriverOperationRecord? Record = null,
    string? Message = null);