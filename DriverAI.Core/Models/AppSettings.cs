namespace DriverAI.Core.Models;

public enum AppThemeMode
{
    System,
    Light,
    Dark
}

public sealed record AppSettings
{
    public string BackupPath { get; init; } = DefaultBackupPath;
    public bool CreateRestorePointBeforeChanges { get; init; } = true;
    public bool CreatePreBackupBeforeRemoval { get; init; } = true;
    public AppThemeMode Theme { get; init; } = AppThemeMode.System;
    public string Language { get; init; } = "uk";
    public bool WeeklyBackgroundCheck { get; init; }
    public bool MinimizeToTray { get; init; }
    public int CacheRetentionDays { get; init; } = 14;
    public AiSettings Ai { get; set; } = new();

    public static string DefaultBackupPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
        "DriverAI",
        "Backups");
}