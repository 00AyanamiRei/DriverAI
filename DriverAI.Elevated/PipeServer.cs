using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
using DriverAI.Core.Ipc;
using DriverAI.Core.Security;
using System.Diagnostics;
namespace DriverAI.Elevated;

public sealed class PipeServer
{
    private readonly string _pipeName;
    private readonly PathSecurityValidator _pathValidator;

    public PipeServer(string pipeName, PathSecurityValidator pathValidator)
    {
        _pipeName = pipeName;
        _pathValidator = pathValidator;
    }

    public async Task RunAsync(CancellationToken ct)
    {
        var pipeSecurity = CreateCurrentUserPipeSecurity();

        await using var server = NamedPipeServerStreamAcl.Create(
            _pipeName,
            PipeDirection.InOut,
            1,
            PipeTransmissionMode.Byte,
            PipeOptions.Asynchronous,
            inBufferSize: 4096,
            outBufferSize: 4096,
            pipeSecurity);

        await server.WaitForConnectionAsync(ct);

        using var reader = new StreamReader(server, Encoding.UTF8, leaveOpen: true);
        await using var writer = new StreamWriter(server, Encoding.UTF8, leaveOpen: true) { AutoFlush = true };

        while (!ct.IsCancellationRequested && server.IsConnected)
        {
            var line = await reader.ReadLineAsync(ct);
            if (line is null)
                break;

            var request = JsonSerializer.Deserialize(line, IpcJsonContext.Default.ElevatedRequest);
            if (request is null)
                continue;

            var response = await HandleRequestAsync(request, ct);
            var json = JsonSerializer.Serialize(response, IpcJsonContext.Default.ElevatedResponse);
            await writer.WriteLineAsync(json.AsMemory(), ct);

            if (request.Command == ElevatedCommandType.Shutdown)
                break;
        }
    }

    private Task<ElevatedResponse> HandleRequestAsync(ElevatedRequest request, CancellationToken ct)
    {
        return request.Command switch
        {
            ElevatedCommandType.Ping => Task.FromResult(
                new ElevatedResponse(request.RequestId, true, "Pong")),

            ElevatedCommandType.RemoveDriver => RemoveDriverAsync(request, ct),

            ElevatedCommandType.InstallDriver => InstallDriverAsync(request, ct),

            ElevatedCommandType.Shutdown => Task.FromResult(
                new ElevatedResponse(request.RequestId, true, "Shutting down")),

            _ => Task.FromResult(
                new ElevatedResponse(request.RequestId, false, "Unsupported command", -1))
        };
    }

    private static PipeSecurity CreateCurrentUserPipeSecurity()
    {
        var security = new PipeSecurity();
        var currentUser = WindowsIdentity.GetCurrent().User;

        if (currentUser is not null)
        {
            security.AddAccessRule(new PipeAccessRule(
                currentUser,
                PipeAccessRights.FullControl,
                AccessControlType.Allow));
        }

        return security;
    }

    private async Task<ElevatedResponse> RemoveDriverAsync(ElevatedRequest request, CancellationToken ct)
    {
        var infName = request.InfName?.Trim();
        if (string.IsNullOrWhiteSpace(infName) ||
            infName.IndexOfAny(['\\', '/', ':']) >= 0 ||
            !infName.EndsWith(".inf", StringComparison.OrdinalIgnoreCase))
        {
            return new ElevatedResponse(request.RequestId, false, "Invalid INF name.", -1);
        }

        return await RunPnputilAsync(request.RequestId, $"/delete-driver \"{infName}\" /uninstall", ct);
    }

    private async Task<ElevatedResponse> InstallDriverAsync(ElevatedRequest request, CancellationToken ct)
    {
        var targetPath = request.TargetPath?.Trim();
        if (string.IsNullOrWhiteSpace(targetPath) ||
            !targetPath.EndsWith(".inf", StringComparison.OrdinalIgnoreCase))
        {
            return new ElevatedResponse(request.RequestId, false, "Invalid driver INF path.", -1);
        }

        var rootDir = Path.GetDirectoryName(targetPath);
        if (string.IsNullOrEmpty(rootDir) || !_pathValidator.IsPathSafe(targetPath, rootDir))
        {
            return new ElevatedResponse(request.RequestId, false, "Path failed security validation.", -1);
        }

        return await RunPnputilAsync(request.RequestId, $"/add-driver \"{targetPath}\" /install", ct);
    }

    private static async Task<ElevatedResponse> RunPnputilAsync(string requestId, string arguments, CancellationToken ct)
    {
        using var process = new Process
        {
            StartInfo = new ProcessStartInfo
            {
                FileName = "pnputil.exe",
                Arguments = arguments,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
                StandardOutputEncoding = Encoding.UTF8
            }
        };

        process.Start();
        var output = await process.StandardOutput.ReadToEndAsync(ct);
        var error = await process.StandardError.ReadToEndAsync(ct);
        await process.WaitForExitAsync(ct);

        var message = string.IsNullOrWhiteSpace(error) ? output.Trim() : $"{output.Trim()}\n{error.Trim()}".Trim();
        return new ElevatedResponse(requestId, process.ExitCode == 0, message, process.ExitCode);
    }
}