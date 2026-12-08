using DriverAI.Core.Models;

namespace DriverAI.Core.Interfaces;

public interface IDriverScanner
{
    Task<IReadOnlyList<DriverInfo>> ScanAsync(CancellationToken ct = default);
}