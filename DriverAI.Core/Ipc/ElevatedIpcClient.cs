using System.Diagnostics;
using System.IO.Pipes;
using System.Text;
using System.Text.Json;

namespace DriverAI.Core.Ipc;

public sealed class ElevatedIpcClient : IAsyncDisposable
{
    private readonly string _elevatedExePath;
    private string? _pipeName;
    private Process? _process;
    private NamedPipeClientStream? _pipe;
    private StreamReader? _reader;
    private StreamWriter? _writer;

    public ElevatedIpcClient(string elevatedExePath)
    {
        _elevatedExePath = elevatedExePath;
    }

    public bool IsConnected => _pipe is { IsConnected: true };

    public async Task ConnectAsync(CancellationToken ct = default)
    {
        if (IsConnected)
            return;

        if (!File.Exists(_elevatedExePath))
            throw new FileNotFoundException("Elevated executable not found.", _elevatedExePath);

        _pipeName = $"DriverAI_Pipe_{Guid.NewGuid():N}";

        _process = Process.Start(new ProcessStartInfo
        {
            FileName = _elevatedExePath,
            Arguments = $"--pipe {_pipeName}",
            UseShellExecute = true,
            Verb = "runas",
            CreateNoWindow = true,
            WindowStyle = ProcessWindowStyle.Hidden
        }) ?? throw new InvalidOperationException("Failed to start elevated process.");

        _pipe = new NamedPipeClientStream(".", _pipeName, PipeDirection.InOut, PipeOptions.Asynchronous);
        await _pipe.ConnectAsync(timeout: 15_000, ct);

        _reader = new StreamReader(_pipe, Encoding.UTF8, leaveOpen: true);
        _writer = new StreamWriter(_pipe, Encoding.UTF8, leaveOpen: true) { AutoFlush = true };
    }

    public async Task<ElevatedResponse> SendAsync(
        ElevatedCommandType command,
        string? targetPath = null,
        string? infName = null,
        CancellationToken ct = default)
    {
        if (!IsConnected || _writer is null || _reader is null)
            throw new InvalidOperationException("IPC client is not connected.");

        var request = new ElevatedRequest(Guid.NewGuid().ToString("N"), command, targetPath, infName);
        var json = JsonSerializer.Serialize(request, IpcJsonContext.Default.ElevatedRequest);

        await _writer.WriteLineAsync(json.AsMemory(), ct);

        var responseLine = await _reader.ReadLineAsync(ct)
            ?? throw new IOException("Elevated process closed the pipe unexpectedly.");

        return JsonSerializer.Deserialize(responseLine, IpcJsonContext.Default.ElevatedResponse)
            ?? throw new InvalidDataException("Invalid IPC response.");
    }

    public async ValueTask DisposeAsync()
    {
        if (IsConnected)
        {
            try
            {
                await SendAsync(ElevatedCommandType.Shutdown);
            }
            catch
            {
                // Ігноруємо помилки при закритті
            }
        }

        if (_writer is not null) await _writer.DisposeAsync();
        _reader?.Dispose();
        if (_pipe is not null) await _pipe.DisposeAsync();
        _process?.Dispose();
    }
}