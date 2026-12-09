namespace DriverAI.Core.Interfaces;

public interface IPrinterDependencyChecker
{
    IReadOnlyList<string> GetDependentPrinters(string driverName);
}