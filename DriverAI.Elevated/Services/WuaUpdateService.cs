using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using DriverAI.Core.Interfaces;
using DriverAI.Core.Ipc;
using DriverAI.Core.Models;
using OperationProgress = DriverAI.Core.Ipc.OperationProgress;

namespace DriverAI.Elevated.Services;

[SupportedOSPlatform("windows")]
public sealed class WuaUpdateService : IDriverUpdateService
{
    public Task<IReadOnlyList<DriverUpdateInfo>> SearchUpdatesAsync(
        IProgress<OperationProgress>? progress = null,
        CancellationToken ct = default)
    {
        return Task.Run<IReadOnlyList<DriverUpdateInfo>>(() =>
        {
            ct.ThrowIfCancellationRequested();
            progress?.Report(new OperationProgress(10, "Searching Windows Update for driver updates...", IsIndeterminate: true));

            var sessionType = Type.GetTypeFromProgID("Microsoft.Update.Session")
                ?? throw new InvalidOperationException("Microsoft.Update.Session COM class is not available.");

            dynamic session = Activator.CreateInstance(sessionType)!;
            dynamic searcher = session.CreateUpdateSearcher();

            dynamic searchResult = searcher.Search("IsInstalled=0 AND Type='Driver'");
            dynamic updates = searchResult.Updates;

            int count = updates.Count;
            var list = new List<DriverUpdateInfo>(count);

            for (int i = 0; i < count; i++)
            {
                ct.ThrowIfCancellationRequested();
                dynamic u = updates.Item(i);

                string updateId = u.Identity?.UpdateID?.ToString() ?? Guid.NewGuid().ToString("N");
                string title = u.Title?.ToString() ?? "Unknown Driver Update";
                string? manufacturer = TryGetString(() => u.DriverManufacturer);
                string? model = TryGetString(() => u.DriverModel);
                string? hwId = TryGetString(() => u.DriverHardwareID);
                DateTimeOffset? driverDate = TryGetDate(() => u.DriverVerDate);
                long? sizeBytes = TryGetLong(() => u.MaxDownloadSize);

                list.Add(new DriverUpdateInfo(
                    UpdateId: updateId,
                    Title: title,
                    DriverManufacturer: manufacturer,
                    DriverModel: model,
                    DriverVersion: null,
                    DriverDate: driverDate,
                    HardwareId: hwId,
                    SizeBytes: sizeBytes,
                    Source: UpdateSource.WindowsUpdateAgent));
            }

            progress?.Report(new OperationProgress(100, $"Found {list.Count} driver update(s)."));
            return list;
        }, ct);
    }

    public Task<UpdateInstallResult> InstallUpdateAsync(
        DriverUpdateInfo update,
        IProgress<OperationProgress>? progress = null,
        CancellationToken ct = default)
    {
        return Task.Run(() =>
        {
            ct.ThrowIfCancellationRequested();
            progress?.Report(new OperationProgress(5, $"Locating update {update.Title}..."));

            var sessionType = Type.GetTypeFromProgID("Microsoft.Update.Session")
                ?? throw new InvalidOperationException("Microsoft.Update.Session COM class is not available.");

            dynamic session = Activator.CreateInstance(sessionType)!;
            dynamic searcher = session.CreateUpdateSearcher();
            dynamic searchResult = searcher.Search("IsInstalled=0 AND Type='Driver'");

            dynamic? targetUpdate = null;
            for (int i = 0; i < (int)searchResult.Updates.Count; i++)
            {
                dynamic candidate = searchResult.Updates.Item(i);
                if (string.Equals(candidate.Identity?.UpdateID?.ToString(), update.UpdateId, StringComparison.OrdinalIgnoreCase))
                {
                    targetUpdate = candidate;
                    break;
                }
            }

            if (targetUpdate is null)
            {
                return new UpdateInstallResult(update.UpdateId, false, false, "Update is no longer available in Windows Update.");
            }

            var collectionType = Type.GetTypeFromProgID("Microsoft.Update.UpdateColl")!;
            dynamic updatesToDownload = Activator.CreateInstance(collectionType)!;
            updatesToDownload.Add(targetUpdate);

            // 1. Завантаження через IUpdateDownloader з нативним колбеком прогресу
            progress?.Report(new OperationProgress(10, $"Downloading {update.Title}..."));
            dynamic downloader = session.CreateUpdateDownloader();
            downloader.Updates = updatesToDownload;

            using var downloadDone = new ManualResetEventSlim(false);
            var progressCallback = new DownloadProgressCallback(percent =>
            {
                // Мапимо 0..100% завантаження у 10..60% загального прогресу
                int mapped = 10 + (int)(percent * 0.5);
                progress?.Report(new OperationProgress(mapped, $"Downloading {update.Title}... {percent}%"));
            });
            var completedCallback = new DownloadCompletedCallback(() => downloadDone.Set());

            dynamic downloadJob = downloader.BeginDownload(progressCallback, completedCallback, null);
            while (!downloadDone.Wait(200))
            {
                if (ct.IsCancellationRequested)
                {
                    downloadJob.RequestAbort();
                    ct.ThrowIfCancellationRequested();
                }
            }

            dynamic downloadResult = downloader.EndDownload(downloadJob);
            int dlCode = (int)downloadResult.ResultCode;
            if (dlCode is not (2 or 3))
            {
                return new UpdateInstallResult(update.UpdateId, false, false, $"Download failed with result code {dlCode}.");
            }

            // 2. Встановлення через IUpdateInstaller
            progress?.Report(new OperationProgress(65, $"Installing {update.Title}..."));
            dynamic installer = session.CreateUpdateInstaller();
            installer.Updates = updatesToDownload;

            dynamic installResult = installer.Install();
            int instCode = (int)installResult.ResultCode;
            bool rebootRequired = (bool)installResult.RebootRequired;

            progress?.Report(new OperationProgress(100, instCode is 2 or 3 ? "Update installed." : "Installation failed."));

            return instCode is 2 or 3
                ? new UpdateInstallResult(update.UpdateId, true, rebootRequired)
                : new UpdateInstallResult(update.UpdateId, false, rebootRequired, $"Installation failed with result code {instCode}.");
        }, ct);
    }

    private static string? TryGetString(Func<object?> getter)
    {
        try { return getter()?.ToString(); }
        catch { return null; }
    }

    private static long? TryGetLong(Func<object?> getter)
    {
        try
        {
            var val = getter();
            return val is null ? null : Convert.ToInt64(val);
        }
        catch { return null; }
    }

    private static DateTimeOffset? TryGetDate(Func<object?> getter)
    {
        try
        {
            var val = getter();
            return val is DateTime dt ? new DateTimeOffset(dt) : null;
        }
        catch { return null; }
    }

    [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("8C3F1CDD-6173-4591-AEBD-A52D537C6790")]
    private interface IDownloadProgressChangedCallback
    {
        void Invoke(
            [In, MarshalAs(UnmanagedType.IDispatch)] object downloadJob,
            [In, MarshalAs(UnmanagedType.IDispatch)] object callbackArgs);
    }

    [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("77254866-9F5B-4C8E-B9E2-C77A8530D64B")]
    private interface IDownloadCompletedCallback
    {
        void Invoke(
            [In, MarshalAs(UnmanagedType.IDispatch)] object downloadJob,
            [In, MarshalAs(UnmanagedType.IDispatch)] object callbackArgs);
    }

    private sealed class DownloadProgressCallback(Action<int> onProgress) : IDownloadProgressChangedCallback
    {
        public void Invoke(object downloadJob, object callbackArgs)
        {
            try
            {
                dynamic args = callbackArgs;
                int percent = (int)args.Progress.PercentComplete;
                onProgress(Math.Clamp(percent, 0, 100));
            }
            catch
            {
                // Ігноруємо помилки читання прогресу з COM
            }
        }
    }

    private sealed class DownloadCompletedCallback(Action onCompleted) : IDownloadCompletedCallback
    {
        public void Invoke(object downloadJob, object callbackArgs) => onCompleted();
    }
}