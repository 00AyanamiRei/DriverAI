namespace DriverAI.Core.Models;

public enum UpdateSource
{
    WindowsUpdateAgent,
    MicrosoftUpdateCatalog
}

public sealed record DriverUpdateInfo(
    string UpdateId,
    string Title,
    string? DriverManufacturer,
    string? DriverModel,
    string? DriverVersion,
    DateTimeOffset? DriverDate,
    string? HardwareId,
    long? SizeBytes,
    UpdateSource Source,
    string? DownloadUrl = null,
    string? ExpectedSha256 = null);

public sealed record UpdateInstallResult(
    string UpdateId,
    bool Success,
    bool RebootRequired,
    string? ErrorMessage = null);

public sealed record IgnoredDriverEntry(
    string DeviceIdOrHardwareId,
    string? IgnoredVersion, // null = ігнорувати всі версії для цього пристрою
    DateTimeOffset AddedAtUtc);