using System.Text.Json;
using DriverAI.Core.Interfaces;
using DriverAI.Core.Models;
using DriverAI.Core.Security;

namespace DriverAI.Core.Services;

public sealed class JsonSettingsService : ISettingsService
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
    private readonly string _settingsPath;
    private readonly PathSecurityValidator _pathValidator;
    private readonly SemaphoreSlim _gate = new(1, 1);

    public AppSettings Current { get; private set; } = new();

    public JsonSettingsService(PathSecurityValidator pathValidator, string? settingsPath = null)
    {
        _pathValidator = pathValidator;
        _settingsPath = settingsPath ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "DriverAI",
            "settings.json");
    }

    public async Task<AppSettings> LoadAsync(CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct);
        try
        {
            if (!File.Exists(_settingsPath))
            {
                Current = new AppSettings();
                return Current;
            }

            await using var fs = File.OpenRead(_settingsPath);
            var loaded = await JsonSerializer.DeserializeAsync<AppSettings>(fs, cancellationToken: ct) ?? new AppSettings();

            // Перевіряємо збережений шлях бекапів; якщо невалідний — скидаємо на дефолтний
            var (normalized, isValid, _) = ValidateBackupPath(loaded.BackupPath);
            Current = isValid ? loaded : loaded with { BackupPath = normalized };
            return Current;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<(bool IsBackupPathValid, string? ValidationError)> SaveAsync(AppSettings settings, CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct);
        try
        {
            var (effectivePath, isValid, error) = ValidateBackupPath(settings.BackupPath);
            var toSave = settings with { BackupPath = effectivePath };

            var dir = Path.GetDirectoryName(_settingsPath);
            if (!string.IsNullOrWhiteSpace(dir))
                Directory.CreateDirectory(dir);

            await using var fs = File.Create(_settingsPath);
            await JsonSerializer.SerializeAsync(fs, toSave, JsonOptions, ct);

            Current = toSave;
            return (isValid, error);
        }
        finally
        {
            _gate.Release();
        }
    }

    private (string EffectivePath, bool IsValid, string? Error) ValidateBackupPath(string? candidatePath)
    {
        if (string.IsNullOrWhiteSpace(candidatePath))
            return (AppSettings.DefaultBackupPath, true, null);

        var trimmed = candidatePath.Trim();
        if (string.Equals(trimmed, AppSettings.DefaultBackupPath, StringComparison.OrdinalIgnoreCase))
            return (AppSettings.DefaultBackupPath, true, null);

        var validation = _pathValidator.ValidateSecureDirectory(trimmed);
        return validation.IsValid
            ? (trimmed, true, null)
            : (AppSettings.DefaultBackupPath, false, validation.FailureReason ?? "Backup path failed security validation.");
    }
}