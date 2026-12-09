using System.Diagnostics;
using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
using DriverAI.Core.Ipc;
using DriverAI.Core.Security;
using DriverAI.Core.Interfaces;

namespace DriverAI.Elevated;

public sealed class PipeServer
{
    private readonly string _pipeName;
    private readonly PathSecurityValidator _pathValidator;
    private readonly IRestorePointService _restorePointService;

    public PipeServer(
        string pipeName,
        PathSecurityValidator pathValidator,
        IRestorePointService restorePointService)
    {
        _pipeName = pipeName;
        _pathValidator = pathValidator;
        _restorePointService = restorePointService;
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

        if (!PipeClientValidator.IsClientAllowed(server, out var rejectionReason))
        {
            // Відхиляємо неавторизованого клієнта до читання будь-яких команд
            server.Disconnect();
            throw new UnauthorizedAccessException($"IPC client rejected: {rejectionReason}");
        }

        using var reader = new StreamReader(server, Encoding.UTF8, leaveOpen: true);
        await using var writer = new StreamWriter(server, Encoding.UTF8, leaveOpen: true) { AutoFlush = true };

        CancellationTokenSource? operationCts = null;

        while (!ct.IsCancellationRequested && server.IsConnected)
        {
            var line = await reader.ReadLineAsync(ct);
            if (line is null)
                break;

            var request = JsonSerializer.Deserialize(line, IpcJsonContext.Default.ElevatedRequest);
            if (request is null)
                continue;

            // 1. Handshake
            if (request.Command == ElevatedCommandType.Handshake)
            {
                var ack = new IpcServerMessage(
                    IpcServerMessageType.HandshakeAck,
                    ProtocolVersion: IpcProtocol.CurrentVersion);

                await WriteServerMessageAsync(writer, ack, ct);
                continue;
            }

            // 2. Скасування поточної операції
            if (request.Command == ElevatedCommandType.Cancel)
            {
                operationCts?.Cancel();
                continue;
            }

            // 3. Звичайні команди з потоковим прогресом
            operationCts?.Dispose();
            operationCts = CancellationTokenSource.CreateLinkedTokenSource(ct);

            var progress = new Progress<OperationProgress>(async p =>
            {
                try
                {
                    await WriteServerMessageAsync(
                        writer,
                        new IpcServerMessage(IpcServerMessageType.Progress, Progress: p),
                        CancellationToken.None);
                }
                catch
                {
                    // Ігноруємо, якщо канал вже закрито
                }
            });

            var response = await HandleRequestAsync(request, progress, operationCts.Token);
            await WriteServerMessageAsync(
                writer,
                new IpcServerMessage(IpcServerMessageType.Response, Response: response),
                ct);

            if (request.Command == ElevatedCommandType.Shutdown)
                break;
        }

        operationCts?.Dispose();
    }

    private static async Task WriteServerMessageAsync(
        StreamWriter writer,
        IpcServerMessage message,
        CancellationToken ct)
    {
        var json = JsonSerializer.Serialize(message, IpcJsonContext.Default.IpcServerMessage);
        await writer.WriteLineAsync(json.AsMemory(), ct);
    }

    private Task<ElevatedResponse> HandleRequestAsync(
        ElevatedRequest request,
        IProgress<OperationProgress> progress,
        CancellationToken ct)
    {
        return request.Command switch
        {
            ElevatedCommandType.Ping => Task.FromResult(
                new ElevatedResponse(request.RequestId, true, "Pong")),

            ElevatedCommandType.RemoveDriver => RemoveDriverAsync(request, progress, ct),

            ElevatedCommandType.ExportDriver => ExportDriverAsync(request, progress, ct),

            ElevatedCommandType.InstallDriver => InstallDriverAsync(request, progress, ct),

            ElevatedCommandType.CreateRestorePoint => CreateRestorePointAsync(request, ct),
            ElevatedCommandType.RemovePrinterDriver => RemovePrinterDriverAsync(request, progress, ct),

            ElevatedCommandType.Shutdown => Task.FromResult(
                new ElevatedResponse(request.RequestId, true, "Shutting down")),

            _ => Task.FromResult(
                new ElevatedResponse(request.RequestId, false, "Unsupported command", -1)),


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

    private async Task<ElevatedResponse> RemoveDriverAsync(
        ElevatedRequest request,
        IProgress<OperationProgress> progress,
        CancellationToken ct)
    {
        var infName = request.InfName?.Trim();
        if (string.IsNullOrWhiteSpace(infName) ||
            infName.IndexOfAny(['\\', '/', ':']) >= 0 ||
            !infName.EndsWith(".inf", StringComparison.OrdinalIgnoreCase))
        {
            return new ElevatedResponse(request.RequestId, false, "Invalid INF name.", -1);
        }

        return await RunPnputilAsync(request.RequestId, $"/delete-driver \"{infName}\" /uninstall", progress, ct);
    }

    private async Task<ElevatedResponse> ExportDriverAsync(
        ElevatedRequest request,
        IProgress<OperationProgress> progress,
        CancellationToken ct)
    {
        var infName = request.InfName?.Trim();
        var targetDir = request.TargetPath?.Trim();

        if (string.IsNullOrWhiteSpace(infName) ||
            infName.IndexOfAny(['\\', '/', ':']) >= 0 ||
            !infName.EndsWith(".inf", StringComparison.OrdinalIgnoreCase))
        {
            return new ElevatedResponse(request.RequestId, false, "Invalid INF name.", -1);
        }

        if (string.IsNullOrWhiteSpace(targetDir))
        {
            return new ElevatedResponse(request.RequestId, false, "Target backup directory is empty.", -1);
        }

        var validation = _pathValidator.ValidateSecureDirectory(targetDir);
        if (!validation.IsValid)
        {
            return new ElevatedResponse(request.RequestId, false, $"Backup path failed security validation: {validation.FailureReason}", -1);
        }

        return await RunPnputilAsync(request.RequestId, $"/export-driver \"{infName}\" \"{targetDir}\"", progress, ct);
    }

    private async Task<ElevatedResponse> InstallDriverAsync(
        ElevatedRequest request,
        IProgress<OperationProgress> progress,
        CancellationToken ct)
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

        return await RunPnputilAsync(request.RequestId, $"/add-driver \"{targetPath}\" /install", progress, ct);
    }

    private static async Task<ElevatedResponse> RunPnputilAsync(
        string requestId,
        string arguments,
        IProgress<OperationProgress> progress,
        CancellationToken ct)
    {
        progress.Report(new OperationProgress(10, "Running pnputil...", IsIndeterminate: true));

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

        progress.Report(new OperationProgress(100, "Completed"));

        var message = string.IsNullOrWhiteSpace(error) ? output.Trim() : $"{output.Trim()}\n{error.Trim()}".Trim();
        return new ElevatedResponse(requestId, process.ExitCode == 0, message, process.ExitCode);
    }

    private async Task<ElevatedResponse> CreateRestorePointAsync(
        ElevatedRequest request,
        CancellationToken ct)
    {
        var description = string.IsNullOrWhiteSpace(request.TargetPath)
            ? "DriverAI Safety Restore Point"
            : request.TargetPath.Trim();

        var status = await _restorePointService.CreateRestorePointAsync(description, ct);
        var success = status == RestorePointStatus.Created;

        return new ElevatedResponse(
            request.RequestId,
            success,
            status.ToString(),
            success ? 0 : -1);
    }

    private static async Task<ElevatedResponse> RemovePrinterDriverAsync(
        ElevatedRequest request,
        IProgress<OperationProgress> progress,
        CancellationToken ct)
    {
        var driverName = request.TargetPath?.Trim();
        if (string.IsNullOrWhiteSpace(driverName) ||
            driverName.IndexOfAny(['"', '\'', ';', '&', '|', '`', '$', '\r', '\n']) >= 0)
        {
            return new ElevatedResponse(request.RequestId, false, "Invalid printer driver name.", -1);
        }

        progress.Report(new OperationProgress(20, $"Removing printer driver '{driverName}'...", IsIndeterminate: true));

        using var process = new Process
        {
            StartInfo = new ProcessStartInfo
            {
                FileName = "powershell.exe",
                Arguments = $"-NoProfile -NonInteractive -Command \"Remove-PrinterDriver -Name '{driverName}' -ErrorAction Stop\"",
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

        progress.Report(new OperationProgress(100, "Completed"));

        var message = string.IsNullOrWhiteSpace(error) ? output.Trim() : error.Trim();
        return new ElevatedResponse(request.RequestId, process.ExitCode == 0, message, process.ExitCode);
    }
}