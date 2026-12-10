namespace DriverAI.Core.Models;

public sealed record VulnerableDriverEntry(
    string Sha256,
    string FileName,
    string Source, // "LOLDrivers" або "MicrosoftBlocklist"
    string? Description = null);

public sealed record DriverSecurityFinding(
    string DeviceName,
    string? InfName,
    string DriverFilePath,
    string Sha256,
    string Source,
    string? Description);

public sealed record SystemEventCorrelation(
    DateTimeOffset TimeCreated,
    string ProviderName,
    int EventId,
    string Level,
    string Message);