namespace DriverAI.Core.Models;

public sealed record DriverStorePackage(
    string PublishedName,   // напр., oem12.inf
    string OriginalName,    // напр., nv_dispi.inf
    string ProviderName,
    string ClassName,
    Version? DriverVersion,
    string RawVersion,
    DateOnly? DriverDate,
    bool IsOutdatedDuplicate);