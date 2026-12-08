namespace DriverAI.Core.Ipc;

public static class IpcProtocol
{
    public const int CurrentVersion = 1;
}

public sealed record OperationProgress(
    int Percentage,
    string Message,
    bool IsIndeterminate = false);

public enum IpcServerMessageType
{
    HandshakeAck,
    Progress,
    Response
}

public sealed record IpcServerMessage(
    IpcServerMessageType Type,
    int ProtocolVersion = IpcProtocol.CurrentVersion,
    OperationProgress? Progress = null,
    ElevatedResponse? Response = null);