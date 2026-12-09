using System.Text.Json.Serialization;

namespace DriverAI.Core.Ipc;

public enum ElevatedCommandType
{
    Handshake,
    Cancel,
    Ping,
    RemoveDriver,
    ExportDriver,
    InstallDriver,
    Shutdown,
    CreateRestorePoint,
    RemovePrinterDriver,
    SearchDriverUpdates,
    InstallDriverUpdate,
    InstallCatalogUpdate
}

public sealed record ElevatedRequest(
    string RequestId,
    ElevatedCommandType Command,
    string? TargetPath = null,
    string? InfName = null,
    int ProtocolVersion = IpcProtocol.CurrentVersion);

public sealed record ElevatedResponse(
    string RequestId,
    bool Success,
    string? Message = null,
    int ExitCode = 0);

[JsonSerializable(typeof(ElevatedRequest))]
[JsonSerializable(typeof(ElevatedResponse))]
[JsonSerializable(typeof(OperationProgress))]
[JsonSerializable(typeof(IpcServerMessage))]
public partial class IpcJsonContext : JsonSerializerContext;