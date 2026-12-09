using System.Management;
using System.Runtime.Versioning;
using DriverAI.Core.Interfaces;

namespace DriverAI.Core.Services;

[SupportedOSPlatform("windows")]
public sealed class WmiPrinterDependencyChecker : IPrinterDependencyChecker
{
    public IReadOnlyList<string> GetDependentPrinters(string driverName)
    {
        if (string.IsNullOrWhiteSpace(driverName))
            return [];

        var result = new List<string>();
        try
        {
            using var searcher = new ManagementObjectSearcher(
                "SELECT Name, DriverName FROM Win32_Printer");

            foreach (var obj in searcher.Get())
            {
                var printerDriver = obj["DriverName"]?.ToString();
                if (string.Equals(printerDriver, driverName, StringComparison.OrdinalIgnoreCase))
                {
                    var printerName = obj["Name"]?.ToString();
                    if (!string.IsNullOrWhiteSpace(printerName))
                        result.Add(printerName);
                }
            }
        }
        catch
        {
            // Якщо WMI недоступний, повертаємо порожній список
        }

        return result;
    }
}