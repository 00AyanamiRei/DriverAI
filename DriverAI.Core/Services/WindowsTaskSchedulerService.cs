using System.Diagnostics;
using System.Runtime.Versioning;

namespace DriverAI.Core.Services;

[SupportedOSPlatform("windows")]
public sealed class WindowsTaskSchedulerService
{
    private const string TaskName = "DriverAI_WeeklyUpdateCheck";

    public async Task<bool> SetWeeklyCheckAsync(bool enabled, string appExePath, CancellationToken ct = default)
    {
        if (!enabled)
        {
            var (code, _) = await RunSchtasksAsync($"/Delete /TN \"{TaskName}\" /F", ct);
            // 0 = видалено, 1 = задачі вже не існувало
            return code is 0 or 1;
        }

        if (string.IsNullOrWhiteSpace(appExePath) || !File.Exists(appExePath))
            return false;

        var args = $"/Create /TN \"{TaskName}\" " +
                   $"/TR \"\\\"{appExePath}\\\" --background\" " +
                   "/SC WEEKLY /D SUN /ST 10:00 /RL LIMITED /F";

        var (createCode, _) = await RunSchtasksAsync(args, ct);
        return createCode == 0;
    }

    private static async Task<(int ExitCode, string Output)> RunSchtasksAsync(string arguments, CancellationToken ct)
    {
        using var process = new Process
        {
            StartInfo = new ProcessStartInfo
            {
                FileName = "schtasks.exe",
                Arguments = arguments,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            }
        };

        process.Start();
        var output = await process.StandardOutput.ReadToEndAsync(ct);
        await process.WaitForExitAsync(ct);
        return (process.ExitCode, output);
    }
}