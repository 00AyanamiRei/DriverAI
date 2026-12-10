namespace DriverAI.Core.Models;

public enum DriverCategory { Display, Network, Audio, Printer, UsbPeripheral, System, Other }

public sealed record DriverInfo
{
    /// <summary>Stable key: PnP instance ID, or a synthetic key for printer drivers.</summary>
    public required string Id { get; init; }
    public required string DeviceName { get; init; }
    public string? Manufacturer { get; init; }
    public string? DriverVersion { get; init; }
    public DateOnly? DriverDate { get; init; }
    public IReadOnlyList<string> HardwareIds { get; init; } = [];
    public string? InfName { get; init; }
    /// <summary>Name inside DriverStore, e.g. "oem12.inf".</summary>
    public string? PublishedName { get; init; }
    public string? ClassName { get; init; }
    public DriverCategory Category { get; init; } = DriverCategory.Other;
    public bool? IsSigned { get; init; }
    /// <summary>ConfigManagerErrorCode; null when unknown.</summary>
    public int? ErrorCode { get; init; }
    public bool IsDisconnected { get; init; }
    public bool IsPrinterDriver { get; init; }

    public bool IsHealthy => IsSigned == true && (ErrorCode is null or 0);
    public bool HasError => ErrorCode is > 0;
    public bool IsUnsigned => IsSigned == false;
    public bool HasNoInf => string.IsNullOrEmpty(InfName);
}