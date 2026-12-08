using System.Text.Json.Serialization;

namespace DriverAI.Core.Ipc;

public enum ElevatedCommandType
{
    Ping,
    RemoveDriver,
    InstallDriver,
    Shutdown
}

public sealed record ElevatedRequest(
    string RequestId,
    ElevatedCommandType Command,
    string? TargetPath = null,
    string? InfName = null);

public sealed record ElevatedResponse(
    string RequestId,
    bool Success,
    string? Message = null,
    int ExitCode = 0);

[JsonSerializable(typeof(ElevatedRequest))]
[JsonSerializable(typeof(ElevatedResponse))]
public partial class IpcJsonContext : JsonSerializerContext;