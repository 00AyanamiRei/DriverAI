using System.Text.Json.Serialization;

namespace DriverAI.Core.Models;

public sealed record DriverBackupInfo(
    string BackupId,
    string BackupPath,
    string InfName,
    string DeviceName,
    string DriverVersion,
    string Manufacturer,
    DateTime CreatedAtUtc,
    IReadOnlyList<string>? HardwareIds = null,
    Dictionary<string, string>? FileHashes = null);

[JsonSerializable(typeof(DriverBackupInfo))]
[JsonSerializable(typeof(List<DriverBackupInfo>))]
[JsonSerializable(typeof(Dictionary<string, string>))]
public partial class BackupJsonContext : JsonSerializerContext;