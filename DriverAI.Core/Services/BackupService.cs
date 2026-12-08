using System.Security.Cryptography;
using System.Text.Json;
using DriverAI.Core.Interfaces;
using DriverAI.Core.Ipc;
using DriverAI.Core.Models;
using OperationProgress = DriverAI.Core.Ipc.OperationProgress;

namespace DriverAI.Core.Services;

public sealed class BackupService : IBackupService
{
    private const string ManifestFileName = "backup-manifest.json";
    private readonly ElevatedIpcClient _ipcClient;
    private readonly string _backupsRoot;

    public BackupService(ElevatedIpcClient ipcClient, string? backupsRoot = null)
    {
        _ipcClient = ipcClient;
        _backupsRoot = backupsRoot ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            "DriverAI",
            "Backups");
    }

    public async Task<DriverBackupInfo> CreateBackupAsync(
        DriverInfo driver,
        IProgress<OperationProgress>? progress = null,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(driver.InfName))
            throw new ArgumentException("Driver INF name is required for backup.", nameof(driver));

        var infName = driver.InfName;
        var safeInf = Path.GetFileNameWithoutExtension(infName);
        var backupId = $"{DateTime.UtcNow:yyyy-MM-dd_HHmmss}_{safeInf}";
        var backupDir = Path.Combine(_backupsRoot, backupId);

        Directory.CreateDirectory(backupDir);

        var response = await _ipcClient.SendAsync(
            ElevatedCommandType.ExportDriver,
            infName: infName,
            targetPath: backupDir,
            progress: progress,
            ct: ct);

        if (!response.Success)
        {
            TryDeleteDirectory(backupDir);
            throw new InvalidOperationException($"Driver export failed: {response.Message}");
        }

        var info = new DriverBackupInfo(
            BackupId: backupId,
            BackupPath: backupDir,
            InfName: infName,
            DeviceName: driver.DeviceName,
            DriverVersion: driver.DriverVersion ?? string.Empty,
            Manufacturer: driver.Manufacturer ?? string.Empty,
            CreatedAtUtc: DateTime.UtcNow);

        var manifestPath = Path.Combine(backupDir, ManifestFileName);
        var json = JsonSerializer.Serialize(info, BackupJsonContext.Default.DriverBackupInfo);
        await File.WriteAllTextAsync(manifestPath, json, ct);

        return info;
    }

    public async Task<IReadOnlyList<DriverBackupInfo>> GetBackupsAsync(CancellationToken ct = default)
    {
        if (!Directory.Exists(_backupsRoot))
            return [];

        var result = new List<DriverBackupInfo>();
        foreach (var dir in Directory.EnumerateDirectories(_backupsRoot))
        {
            var manifestPath = Path.Combine(dir, ManifestFileName);
            if (!File.Exists(manifestPath))
                continue;

            try
            {
                var json = await File.ReadAllTextAsync(manifestPath, ct);
                var info = JsonSerializer.Deserialize(json, BackupJsonContext.Default.DriverBackupInfo);
                if (info is not null)
                    result.Add(info);
            }
            catch
            {
                // Пропускаємо пошкоджені маніфести
            }
        }

        return result.OrderByDescending(b => b.CreatedAtUtc).ToList();
    }

    public async Task RestoreBackupAsync(
        DriverBackupInfo backup,
        IProgress<OperationProgress>? progress = null,
        CancellationToken ct = default)
    {
        var infPath = Path.Combine(backup.BackupPath, backup.InfName);
        if (!File.Exists(infPath))
            throw new FileNotFoundException($"Backup INF file not found: {infPath}");

        var response = await _ipcClient.SendAsync(
            ElevatedCommandType.InstallDriver,
            targetPath: infPath,
            progress: progress,
            ct: ct);

        if (!response.Success)
            throw new InvalidOperationException($"Driver restore failed: {response.Message}");
    }

    public Task DeleteBackupAsync(string backupId, CancellationToken ct = default)
    {
        var backupDir = Path.Combine(_backupsRoot, backupId);
        TryDeleteDirectory(backupDir);
        return Task.CompletedTask;
    }

    private static void TryDeleteDirectory(string path)
    {
        try
        {
            if (Directory.Exists(path))
                Directory.Delete(path, recursive: true);
        }
        catch
        {
            // Ігноруємо помилки прибирання
        }
    }
}