using System.Diagnostics;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.Cryptography.X509Certificates;
using Microsoft.Win32.SafeHandles;

namespace DriverAI.Elevated;

[SupportedOSPlatform("windows")]
public static partial class PipeClientValidator
{
    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetNamedPipeClientProcessId(
        SafePipeHandle pipe,
        out uint clientProcessId);

    public static bool IsClientAllowed(NamedPipeServerStream pipe, out string reason)
    {
        if (!GetNamedPipeClientProcessId(pipe.SafePipeHandle, out var pid) || pid == 0)
        {
            reason = "Failed to retrieve client process ID.";
            return false;
        }

        string? clientPath;
        try
        {
            using var process = Process.GetProcessById((int)pid);
            clientPath = process.MainModule?.FileName;
        }
        catch (Exception ex)
        {
            reason = $"Failed to inspect client process {pid}: {ex.Message}";
            return false;
        }

        if (string.IsNullOrWhiteSpace(clientPath) || !File.Exists(clientPath))
        {
            reason = "Client executable path could not be resolved.";
            return false;
        }

        var clientDir = Path.GetDirectoryName(Path.GetFullPath(clientPath)) ?? string.Empty;
        var serverDir = Path.GetFullPath(AppContext.BaseDirectory)
            .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

#if !DEBUG
        // У Release клієнт має бути в Program Files і в тому ж каталозі, що й DriverAI.Elevated
        var programFiles = Path.GetFullPath(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles))
            .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

        if (!clientDir.StartsWith(programFiles, StringComparison.OrdinalIgnoreCase))
        {
            reason = $"Client is outside Program Files: {clientPath}";
            return false;
        }

        if (!clientDir.Equals(serverDir, StringComparison.OrdinalIgnoreCase))
        {
            reason = $"Client directory mismatch: {clientDir}";
            return false;
        }
#else
        // У Debug дозволяємо той самий каталог або запуск з-під тест-раннера (dotnet.exe / testhost.exe)
        var fileName = Path.GetFileName(clientPath);
        var isTestHost = fileName.Equals("dotnet.exe", StringComparison.OrdinalIgnoreCase) ||
                         fileName.StartsWith("testhost", StringComparison.OrdinalIgnoreCase);

        if (!isTestHost && !clientDir.Equals(serverDir, StringComparison.OrdinalIgnoreCase))
        {
            reason = $"Client directory mismatch in Debug: {clientDir}";
            return false;
        }
#endif

#if REQUIRE_SIGNED_CLIENT
        if (!HasValidAuthenticodeSignature(clientPath))
        {
            reason = $"Client executable is not digitally signed: {clientPath}";
            return false;
        }
#endif

        reason = "OK";
        return true;
    }

#if REQUIRE_SIGNED_CLIENT
    private static bool HasValidAuthenticodeSignature(string filePath)
    {
        try
        {
            using var cert = X509CertificateLoader.LoadCertificateFromFile(filePath);
            return cert.NotAfter > DateTime.UtcNow && cert.NotBefore <= DateTime.UtcNow;
        }
        catch
        {
            return false;
        }
    }
#endif
}