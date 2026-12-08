namespace DriverAI.Core.Models;

public sealed record PnpUtilResult(int ExitCode, string StdOut, string StdErr)
{
    // 3010 = ERROR_SUCCESS_REBOOT_REQUIRED (operation succeeded, reboot needed).
    public bool RebootRequired => ExitCode == 3010;
    public bool Succeeded => ExitCode is 0 or 3010;
}

public sealed record OperationProgress(int Percent, string Message);