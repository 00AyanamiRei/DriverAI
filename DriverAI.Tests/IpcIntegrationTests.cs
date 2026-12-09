using System.IO.Pipes;
using System.Text;
using System.Text.Json;
using DriverAI.Core.Interfaces;
using DriverAI.Core.Ipc;
using DriverAI.Core.Security;
using DriverAI.Elevated;
using DriverAI.Elevated.Services;

namespace DriverAI.Tests;

[Trait("Category", "Integration")]
public sealed class IpcIntegrationTests
{
    [Fact]
    public async Task PipeServer_HandshakeAndPing_ReturnsExpectedResponses()
    {
        var pipeName = $"DriverAI_Test_{Guid.NewGuid():N}";
        var validator = new PathSecurityValidator(new FakeSafeFileReader());
        var server = new PipeServer(pipeName, validator, new WmiRestorePointService());

        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));   
        var serverTask = server.RunAsync(cts.Token);

        await using var client = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut, PipeOptions.Asynchronous);
        await client.ConnectAsync(cts.Token);

        using var reader = new StreamReader(client, Encoding.UTF8, leaveOpen: true);
        await using var writer = new StreamWriter(client, Encoding.UTF8, leaveOpen: true) { AutoFlush = true };

        // 1. Handshake
        var handshakeReq = new ElevatedRequest(Guid.NewGuid().ToString("N"), ElevatedCommandType.Handshake);
        await writer.WriteLineAsync(JsonSerializer.Serialize(handshakeReq, IpcJsonContext.Default.ElevatedRequest));

        var handshakeLine = await reader.ReadLineAsync(cts.Token);
        var handshakeMsg = JsonSerializer.Deserialize(handshakeLine!, IpcJsonContext.Default.IpcServerMessage);

        Assert.NotNull(handshakeMsg);
        Assert.Equal(IpcServerMessageType.HandshakeAck, handshakeMsg.Type);
        Assert.Equal(IpcProtocol.CurrentVersion, handshakeMsg.ProtocolVersion);

        // 2. Ping
        var pingReq = new ElevatedRequest(Guid.NewGuid().ToString("N"), ElevatedCommandType.Ping);
        await writer.WriteLineAsync(JsonSerializer.Serialize(pingReq, IpcJsonContext.Default.ElevatedRequest));

        var pingLine = await reader.ReadLineAsync(cts.Token);
        var pingMsg = JsonSerializer.Deserialize(pingLine!, IpcJsonContext.Default.IpcServerMessage);

        Assert.NotNull(pingMsg?.Response);
        Assert.True(pingMsg.Response.Success);
        Assert.Equal("Pong", pingMsg.Response.Message);

        // 3. Shutdown
        var shutdownReq = new ElevatedRequest(Guid.NewGuid().ToString("N"), ElevatedCommandType.Shutdown);
        await writer.WriteLineAsync(JsonSerializer.Serialize(shutdownReq, IpcJsonContext.Default.ElevatedRequest));
        await reader.ReadLineAsync(cts.Token);

        await serverTask;
    }

    [Fact]
    public async Task PipeServer_InstallDriverWithTraversalPath_RejectsRequest()
    {
        var pipeName = $"DriverAI_Test_{Guid.NewGuid():N}";
        var validator = new PathSecurityValidator(new FakeSafeFileReader(reparsePoint: @"C:\Drivers\evil.inf"));
        var server = new PipeServer(pipeName, validator, new WmiRestorePointService());

        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var serverTask = server.RunAsync(cts.Token);

        await using var client = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut, PipeOptions.Asynchronous);
        await client.ConnectAsync(cts.Token);

        using var reader = new StreamReader(client, Encoding.UTF8, leaveOpen: true);
        await using var writer = new StreamWriter(client, Encoding.UTF8, leaveOpen: true) { AutoFlush = true };

        var installReq = new ElevatedRequest(
            Guid.NewGuid().ToString("N"),
            ElevatedCommandType.InstallDriver,
            TargetPath: @"C:\Drivers\evil.inf");

        await writer.WriteLineAsync(JsonSerializer.Serialize(installReq, IpcJsonContext.Default.ElevatedRequest));

        var responseLine = await reader.ReadLineAsync(cts.Token);
        var msg = JsonSerializer.Deserialize(responseLine!, IpcJsonContext.Default.IpcServerMessage);

        Assert.NotNull(msg?.Response);
        Assert.False(msg.Response.Success);
        Assert.Contains("security validation", msg.Response.Message, StringComparison.OrdinalIgnoreCase);

        var shutdownReq = new ElevatedRequest(Guid.NewGuid().ToString("N"), ElevatedCommandType.Shutdown);
        await writer.WriteLineAsync(JsonSerializer.Serialize(shutdownReq, IpcJsonContext.Default.ElevatedRequest));
        await reader.ReadLineAsync(cts.Token);

        await serverTask;
    }

    private sealed class FakeSafeFileReader : IFileSecurityReader
    {
        private readonly string? _reparsePoint;

        public FakeSafeFileReader(string? reparsePoint = null) => _reparsePoint = reparsePoint;

        public bool Exists(string path) => _reparsePoint is not null && path.Equals(_reparsePoint, StringComparison.OrdinalIgnoreCase);
        public bool IsReparsePoint(string path) => Exists(path);
        public string GetFullPath(string path) => Path.GetFullPath(path);
        public string? GetFinalPath(string path) => Path.GetFullPath(path);
        public string? GetOwnerSid(string path) => "S-1-5-18";
        public IReadOnlyList<FileAccessRuleInfo> GetAccessRules(string path) => [];
    }
}