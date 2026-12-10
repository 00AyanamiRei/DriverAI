using DriverAI.Core.Interfaces;
using DriverAI.Core.Models;
using DriverAI.Core.Security;
using DriverAI.Core.Services;
using Xunit;

namespace DriverAI.Tests;

public sealed class JsonSettingsServiceTests : IDisposable
{
    private readonly string _tempDir;
    private readonly string _settingsPath;

    public JsonSettingsServiceTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"DriverAI_SettingsTests_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempDir);
        _settingsPath = Path.Combine(_tempDir, "settings.json");
    }

    [Fact]
    public async Task SaveAndLoad_PersistsValidSettings()
    {
        var customBackupDir = Path.Combine(_tempDir, "Backups");
        Directory.CreateDirectory(customBackupDir);

        var validator = new PathSecurityValidator(new StubFileSecurityReader(isReparsePoint: false));
        var service = new JsonSettingsService(validator, _settingsPath);

        var input = new AppSettings
        {
            BackupPath = customBackupDir,
            CreateRestorePointBeforeChanges = false,
            CreatePreBackupBeforeRemoval = false,
            Theme = AppThemeMode.Dark,
            Language = "en",
            WeeklyBackgroundCheck = true,
            MinimizeToTray = true,
            CacheRetentionDays = 30
        };

        var (isValid, error) = await service.SaveAsync(input);

        Assert.True(isValid, error);
        Assert.Null(error);
        Assert.Equal(customBackupDir, service.Current.BackupPath);

        var reloaded = await service.LoadAsync();
        Assert.Equal(AppThemeMode.Dark, reloaded.Theme);
        Assert.Equal("en", reloaded.Language);
        Assert.False(reloaded.CreateRestorePointBeforeChanges);
        Assert.Equal(30, reloaded.CacheRetentionDays);
    }

    [Fact]
    public async Task SaveAsync_FallsBackToDefaultBackupPath_WhenPathFailsSecurityValidation()
    {
        var suspiciousPath = Path.Combine(_tempDir, "SymlinkBackups");
        var validator = new PathSecurityValidator(new StubFileSecurityReader(isReparsePoint: true));
        var service = new JsonSettingsService(validator, _settingsPath);

        var (isValid, error) = await service.SaveAsync(new AppSettings
        {
            BackupPath = suspiciousPath
        });

        Assert.False(isValid);
        Assert.NotNull(error);
        Assert.Equal(AppSettings.DefaultBackupPath, service.Current.BackupPath);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
            Directory.Delete(_tempDir, recursive: true);
    }

    private sealed class StubFileSecurityReader(bool isReparsePoint) : IFileSecurityReader
    {
        private const string TrustedAdminSid = "S-1-5-32-544";

        public bool Exists(string path) => true;
        public bool IsReparsePoint(string path) => isReparsePoint;
        public string GetFullPath(string path) => path;
        public string? GetFinalPath(string path) => path;
        public string? GetOwnerSid(string path) => TrustedAdminSid;
        public IReadOnlyList<FileAccessRuleInfo> GetAccessRules(string path) =>
        [
            new FileAccessRuleInfo(TrustedAdminSid, IsAllow: true, HasWriteOrModifyRights: true)
        ];
    }
}

public sealed class DriverStoreServiceTests
{
    [Fact]
    public void ParsePnputilOutput_ParsesMultipleDriverBlocks()
    {
        const string sampleOutput = """
            Microsoft PnP Utility

            Published Name:     oem12.inf
            Original Name:      nv_dispi.inf
            Provider Name:      NVIDIA
            Class Name:         Display adapters
            Driver Version:     01/15/2025 31.0.15.5123

            Published Name:     oem18.inf
            Original Name:      nv_dispi.inf
            Provider Name:      NVIDIA
            Class Name:         Display adapters
            Driver Version:     06/01/2024 31.0.15.4601
            """;

        var parsed = DriverStoreService.ParsePnputilOutput(sampleOutput);

        Assert.Equal(2, parsed.Count);
        Assert.Equal("oem12.inf", parsed[0].PublishedName);
        Assert.Equal("nv_dispi.inf", parsed[0].OriginalName);
        Assert.Equal("NVIDIA", parsed[0].ProviderName);
        Assert.Equal(new Version(31, 0, 15, 5123), parsed[0].DriverVersion);
        Assert.Equal(new DateOnly(2025, 1, 15), parsed[0].DriverDate);
    }

    [Fact]
    public void MarkOutdatedDuplicates_MarksOlderVersionsAsDuplicates()
    {
        var packages = new[]
        {
            new DriverStorePackage("oem18.inf", "nv_dispi.inf", "NVIDIA", "Display", new Version(31, 0, 15, 4601), "31.0.15.4601", new DateOnly(2024, 6, 1), false),
            new DriverStorePackage("oem12.inf", "nv_dispi.inf", "NVIDIA", "Display", new Version(31, 0, 15, 5123), "31.0.15.5123", new DateOnly(2025, 1, 15), false),
            new DriverStorePackage("oem5.inf", "igdlh64.inf", "Intel", "Display", new Version(31, 0, 101, 5333), "31.0.101.5333", new DateOnly(2024, 3, 1), false)
        };

        var marked = DriverStoreService.MarkOutdatedDuplicates(packages);

        var latestNvidia = Assert.Single(marked, p => p.PublishedName == "oem12.inf");
        var oldNvidia = Assert.Single(marked, p => p.PublishedName == "oem18.inf");
        var intel = Assert.Single(marked, p => p.PublishedName == "oem5.inf");

        Assert.False(latestNvidia.IsOutdatedDuplicate);
        Assert.True(oldNvidia.IsOutdatedDuplicate);
        Assert.False(intel.IsOutdatedDuplicate);
    }
}

public sealed class CacheCleanupServiceTests : IDisposable
{
    private readonly string _cacheDir;

    public CacheCleanupServiceTests()
    {
        _cacheDir = Path.Combine(Path.GetTempPath(), $"DriverAI_CacheTests_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_cacheDir);
    }

    [Fact]
    public void CleanExpiredCache_DeletesOnlyExpiredFilesAndEmptyFolders()
    {
        var subDir = Path.Combine(_cacheDir, "old_cab");
        Directory.CreateDirectory(subDir);

        var oldFile = Path.Combine(subDir, "old.cab");
        var freshFile = Path.Combine(_cacheDir, "fresh.cab");

        File.WriteAllText(oldFile, "old");
        File.WriteAllText(freshFile, "fresh");

        File.SetLastWriteTimeUtc(oldFile, DateTime.UtcNow.AddDays(-20));
        File.SetLastWriteTimeUtc(freshFile, DateTime.UtcNow.AddDays(-2));

        var cleaner = new CacheCleanupService();
        var deleted = cleaner.CleanExpiredCache(retentionDays: 14, cacheDirectory: _cacheDir);

        Assert.Equal(1, deleted);
        Assert.False(File.Exists(oldFile));
        Assert.False(Directory.Exists(subDir));
        Assert.True(File.Exists(freshFile));
    }

    public void Dispose()
    {
        if (Directory.Exists(_cacheDir))
            Directory.Delete(_cacheDir, recursive: true);
    }
}