namespace DriverAI.Core.Interfaces;

public enum RestorePointStatus
{
    Created,
    FrequencyLimitReached, // Обмеження раз на 24 години
    ProtectionDisabled,    // Захист системи вимкнено
    Failed
}

public interface IRestorePointService
{
    Task<RestorePointStatus> CreateRestorePointAsync(string description, CancellationToken ct = default);
}