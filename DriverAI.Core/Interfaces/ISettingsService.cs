using DriverAI.Core.Models;

namespace DriverAI.Core.Interfaces;

public interface ISettingsService
{
    AppSettings Current { get; }
    Task<AppSettings> LoadAsync(CancellationToken ct = default);
    Task<(bool IsBackupPathValid, string? ValidationError)> SaveAsync(AppSettings settings, CancellationToken ct = default);
}