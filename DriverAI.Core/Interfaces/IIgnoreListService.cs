using DriverAI.Core.Models;

namespace DriverAI.Core.Interfaces;

public interface IIgnoreListService
{
    Task<IReadOnlyList<IgnoredDriverEntry>> GetAllAsync(CancellationToken ct = default);
    Task AddAsync(IgnoredDriverEntry entry, CancellationToken ct = default);
    Task RemoveAsync(string deviceIdOrHardwareId, CancellationToken ct = default);
    bool IsIgnored(IReadOnlyList<IgnoredDriverEntry> ignoreList, string deviceId, string? version);
}