using Avalonia;
using DriverAI.Core.Ipc;
using DriverAI.Core.Services;
using DriverAI.Services;
using System;

namespace DriverAI;

sealed class Program
{
    [STAThread]
    public static async Task<int> Main(string[] args)
    {
        if (args.Contains("--background", StringComparer.OrdinalIgnoreCase))
        {
            return await RunBackgroundCheckAsync();
        }

        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
        return 0;
    }

    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .WithInterFont()
            .LogToTrace();

    private static async Task<int> RunBackgroundCheckAsync()
    {
        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromMinutes(2));
            var ipcClient = new ElevatedIpcClient(
                Path.Combine(AppContext.BaseDirectory, "DriverAI.Elevated.exe"));
            var updateService = new ElevatedDriverUpdateService(ipcClient);
            var ignoreList = new JsonIgnoreListService();

            var updates = await updateService.SearchUpdatesAsync(ct: cts.Token);
            var ignored = await ignoreList.GetAllAsync(cts.Token);
            var activeCount = updates.Count(u =>
                !ignoreList.IsIgnored(ignored, u.HardwareId ?? u.UpdateId, u.DriverVersion));

            if (activeCount > 0)
            {
                var toast = new WindowsToastService();
                await toast.ShowUpdatesAvailableAsync(activeCount, cts.Token);
            }

            return 0;
        }
        catch
        {
            return 1;
        }
    }
}