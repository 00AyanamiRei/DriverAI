using DriverAI.Core.Models;

namespace DriverAI.Core.Interfaces;

public interface IHistoryService
{
    Task<IReadOnlyList<DriverOperationRecord>> GetHistoryAsync(CancellationToken ct = default);
    Task AddRecordAsync(DriverOperationRecord record, CancellationToken ct = default);
    Task MarkRolledBackAsync(string operationId, CancellationToken ct = default);
}