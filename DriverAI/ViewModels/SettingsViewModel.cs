using Avalonia;
using Avalonia.Styling;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DriverAI.Core.Interfaces;
using DriverAI.Core.Models;
using DriverAI.Core.Services;
using DriverAI.Resources;
using DriverAI.Services;

namespace DriverAI.ViewModels;

public partial class SettingsViewModel : ViewModelBase
{
    private readonly ISettingsService _settingsService;
    private readonly WindowsTaskSchedulerService _taskSchedulerService;
    private readonly CacheCleanupService _cacheCleanupService = new();
    private bool _isInitializing;

    [ObservableProperty]
    private string _backupPath = AppSettings.DefaultBackupPath;

    [ObservableProperty]
    private bool _createRestorePointBeforeChanges = true;

    [ObservableProperty]
    private bool _createPreBackupBeforeRemoval = true;

    [ObservableProperty]
    private AppThemeMode _selectedTheme = AppThemeMode.System;

    [ObservableProperty]
    private string _selectedLanguage = "uk";

    [ObservableProperty]
    private bool _weeklyBackgroundCheck;

    [ObservableProperty]
    private bool _minimizeToTray;

    [ObservableProperty]
    private int _cacheRetentionDays = 14;

    [ObservableProperty]
    private string? _backupPathWarning;

    [ObservableProperty]
    private string _statusMessage = Strings.StatusReady;

    public IReadOnlyList<AppThemeMode> ThemeOptions { get; } =
        [AppThemeMode.System, AppThemeMode.Light, AppThemeMode.Dark];

    public IReadOnlyList<string> LanguageOptions { get; } = ["uk", "en"];

    public SettingsViewModel(
        ISettingsService settingsService,
        WindowsTaskSchedulerService? taskSchedulerService = null)
    {
        _settingsService = settingsService;
        _taskSchedulerService = taskSchedulerService ?? new WindowsTaskSchedulerService();
    }

    public async Task InitializeAsync()
    {
        _isInitializing = true;
        try
        {
            var s = await _settingsService.LoadAsync();
            BackupPath = s.BackupPath;
            CreateRestorePointBeforeChanges = s.CreateRestorePointBeforeChanges;
            CreatePreBackupBeforeRemoval = s.CreatePreBackupBeforeRemoval;
            SelectedTheme = s.Theme;
            SelectedLanguage = s.Language;
            WeeklyBackgroundCheck = s.WeeklyBackgroundCheck;
            MinimizeToTray = s.MinimizeToTray;
            CacheRetentionDays = s.CacheRetentionDays;

            _cacheCleanupService.CleanExpiredCache(CacheRetentionDays);

            ApplyTheme(s.Theme);
            ApplyLanguage(s.Language);
        }
        finally
        {
            _isInitializing = false;
        }
    }

    partial void OnSelectedThemeChanged(AppThemeMode value)
    {
        ApplyTheme(value);
        if (!_isInitializing)
            _ = SaveAsync();
    }

    partial void OnSelectedLanguageChanged(string value)
    {
        ApplyLanguage(value);
        if (!_isInitializing)
            _ = SaveAsync();
    }

    [RelayCommand]
    private async Task SaveAsync()
    {
        BackupPathWarning = null;
        _cacheCleanupService.CleanExpiredCache(CacheRetentionDays);

        var settings = _settingsService.Current with
        {
            BackupPath = BackupPath,
            CreateRestorePointBeforeChanges = CreateRestorePointBeforeChanges,
            CreatePreBackupBeforeRemoval = CreatePreBackupBeforeRemoval,
            Theme = SelectedTheme,
            Language = SelectedLanguage,
            WeeklyBackgroundCheck = WeeklyBackgroundCheck,
            MinimizeToTray = MinimizeToTray,
            CacheRetentionDays = CacheRetentionDays
        };

        var (isValid, error) = await _settingsService.SaveAsync(settings);
        BackupPath = _settingsService.Current.BackupPath;

        var exePath = Environment.ProcessPath;
        if (!string.IsNullOrWhiteSpace(exePath))
        {
            await _taskSchedulerService.SetWeeklyCheckAsync(settings.WeeklyBackgroundCheck, exePath);
        }

        if (!isValid)
        {
            BackupPathWarning = string.Format(Strings.SettingsBackupPathFallbackWarning, error);
        }

        StatusMessage = Strings.SettingsSaved;
    }

    public static void ApplyTheme(AppThemeMode mode)
    {
        if (Application.Current is null) return;

        Application.Current.RequestedThemeVariant = mode switch
        {
            AppThemeMode.Light => ThemeVariant.Light,
            AppThemeMode.Dark => ThemeVariant.Dark,
            _ => ThemeVariant.Default
        };
    }

    public static void ApplyLanguage(string lang)
    {
        LocalizationService.Instance.SetLanguage(lang);
    }
}