using System.Security.Cryptography;
using System.Text.Json;
using DriverAI.Core.Interfaces;
using DriverAI.Core.Ipc;
using DriverAI.Core.Models;
using DriverAI.Core.Security;
using OperationProgress = DriverAI.Core.Ipc.OperationProgress;

namespace DriverAI.Core.Services;

public sealed class BackupService : IBackupService
{
    private const string ManifestFileName = "backup-manifest.json";
    private readonly ElevatedIpcClient _ipcClient;
    private readonly PathSecurityValidator? _pathValidator;
    private readonly string _backupsRoot;

    public BackupService(
    ElevatedIpcClient ipcClient,
    string? backupsRoot = null,
    PathSecurityValidator? pathValidator = null)
    {
        _ipcClient = ipcClient;
        _pathValidator = pathValidator;
        _backupsRoot = Path.GetFullPath(backupsRoot ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            "DriverAI",
            "Backups"));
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

        var hashes = await ComputeDirectoryHashesAsync(backupDir, ct);

        var info = new DriverBackupInfo(
            BackupId: backupId,
            BackupPath: backupDir,
            InfName: infName,
            DeviceName: driver.DeviceName,
            DriverVersion: driver.DriverVersion ?? string.Empty,
            Manufacturer: driver.Manufacturer ?? string.Empty,
            CreatedAtUtc: DateTime.UtcNow,
            HardwareIds: driver.HardwareIds,
            FileHashes: hashes);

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
        EnsurePathInsideBackupsRoot(backup.BackupPath);
        var infPath = Path.Combine(backup.BackupPath, backup.InfName);
        if (!File.Exists(infPath))
            throw new FileNotFoundException($"Backup INF file not found: {infPath}");

        await VerifyBackupIntegrityAsync(backup, ct);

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
        EnsurePathInsideBackupsRoot(backupDir);
        TryDeleteDirectory(backupDir);
        return Task.CompletedTask;
    }

    public async Task<IReadOnlyList<DriverBackupInfo>> BackupAllThirdPartyAsync(
        IEnumerable<DriverInfo> drivers,
        IProgress<OperationProgress>? progress = null,
        CancellationToken ct = default)
    {
        var targets = drivers
            .Where(d => !string.IsNullOrWhiteSpace(d.InfName) &&
                        d.InfName.StartsWith("oem", StringComparison.OrdinalIgnoreCase))
            .DistinctBy(d => d.InfName, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var created = new List<DriverBackupInfo>();
        for (var i = 0; i < targets.Count; i++)
        {
            ct.ThrowIfCancellationRequested();
            var driver = targets[i];
            var percent = targets.Count == 0 ? 100 : (int)((i / (double)targets.Count) * 100);
            progress?.Report(new OperationProgress(percent, $"Exporting {driver.InfName} ({i + 1}/{targets.Count})..."));

            var backup = await CreateBackupAsync(driver, progress: null, ct);
            created.Add(backup);
        }

        progress?.Report(new OperationProgress(100, $"Exported {created.Count} driver(s)."));
        return created;
    }

    private void EnsurePathInsideBackupsRoot(string targetPath)
    {
        var fullTarget = Path.GetFullPath(targetPath);
        if (!fullTarget.StartsWith(_backupsRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) &&
            !fullTarget.Equals(_backupsRoot, StringComparison.OrdinalIgnoreCase))
        {
            throw new UnauthorizedAccessException($"Path '{targetPath}' is outside the allowed backups directory.");
        }

        if (_pathValidator is not null && !_pathValidator.IsPathSafe(fullTarget, _backupsRoot))
        {
            throw new UnauthorizedAccessException($"Path '{targetPath}' failed security validation.");
        }
    }

    private static async Task<Dictionary<string, string>> ComputeDirectoryHashesAsync(
        string directory,
        CancellationToken ct)
    {
        var hashes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        foreach (var file in Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories))
        {
            var relativePath = Path.GetRelativePath(directory, file);
            if (relativePath.Equals(ManifestFileName, StringComparison.OrdinalIgnoreCase))
                continue;

            await using var stream = File.OpenRead(file);
            var hashBytes = await SHA256.HashDataAsync(stream, ct);
            hashes[relativePath] = Convert.ToHexString(hashBytes);
        }

        return hashes;
    }

    private static async Task VerifyBackupIntegrityAsync(DriverBackupInfo backup, CancellationToken ct)
    {
        if (backup.FileHashes is { Count: > 0 })
        {
            foreach (var (relativePath, expectedHash) in backup.FileHashes)
            {
                var fullPath = Path.Combine(backup.BackupPath, relativePath);
                if (!File.Exists(fullPath))
                    throw new FileNotFoundException($"Missing backup file: {relativePath}");

                await using var stream = File.OpenRead(fullPath);
                var actualHash = Convert.ToHexString(await SHA256.HashDataAsync(stream, ct));

                if (!actualHash.Equals(expectedHash, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException($"SHA-256 mismatch for {relativePath}. Backup may be corrupted.");
            }
        }

        if (OperatingSystem.IsWindows())
        {
            var catFiles = Directory.EnumerateFiles(backup.BackupPath, "*.cat", SearchOption.AllDirectories).ToList();
            foreach (var catFile in catFiles)
            {
                if (!CatSignatureVerifier.VerifyCatalogFile(catFile, out var status))
                    throw new InvalidOperationException(
                        $"Catalog signature verification failed for {Path.GetFileName(catFile)} (WinVerifyTrust: 0x{status:X8}).");
            }
        }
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