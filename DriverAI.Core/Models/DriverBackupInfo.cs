using System.Text.Json.Serialization;

namespace DriverAI.Core.Models;

public sealed record DriverBackupInfo(
    string BackupId,
    string BackupPath,
    string InfName,
    string DeviceName,
    string DriverVersion,
    string Manufacturer,
    DateTime CreatedAtUtc);

[JsonSerializable(typeof(DriverBackupInfo))]
[JsonSerializable(typeof(List<DriverBackupInfo>))]
public partial class BackupJsonContext : JsonSerializerContext;