using DriverAI.Core.Interfaces;
using Microsoft.Win32.SafeHandles;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;

namespace DriverAI.Core.Security;

[SupportedOSPlatform("windows")]
public sealed partial class WindowsFileSecurityReader : IFileSecurityReader
{
    private const FileSystemRights DangerousWriteRights =
        FileSystemRights.Write |
        FileSystemRights.WriteData |
        FileSystemRights.AppendData |
        FileSystemRights.WriteAttributes |
        FileSystemRights.WriteExtendedAttributes |
        FileSystemRights.Delete |
        FileSystemRights.DeleteSubdirectoriesAndFiles |
        FileSystemRights.ChangePermissions |
        FileSystemRights.TakeOwnership |
        FileSystemRights.Modify |
        FileSystemRights.FullControl;

    [LibraryImport("kernel32.dll", EntryPoint = "GetFinalPathNameByHandleW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    private static partial uint GetFinalPathNameByHandle(
        SafeFileHandle hFile,
        [Out] char[] lpszFilePath,
        uint cchFilePath,
        uint dwFlags);

    public bool Exists(string path) => File.Exists(path) || Directory.Exists(path);

    public bool IsReparsePoint(string path)
    {
        if (!Exists(path))
            return false;

        var attributes = File.GetAttributes(path);
        return (attributes & FileAttributes.ReparsePoint) != 0;
    }

    public string GetFullPath(string path) => Path.GetFullPath(path);

    public string? GetFinalPath(string path)
    {
        if (!Exists(path))
            return null;

        try
        {
            // FileOptions.BackupSemantics (0x02000000) необхідний для відкриття дескриптора директорії
            using var handle = File.OpenHandle(
                path,
                FileMode.Open,
                FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete,
                (FileOptions)0x02000000);

            var buffer = new char[512];
            var length = GetFinalPathNameByHandle(handle, buffer, (uint)buffer.Length, 0);

            if (length == 0)
                return null;

            if (length > buffer.Length)
            {
                buffer = new char[length];
                length = GetFinalPathNameByHandle(handle, buffer, (uint)buffer.Length, 0);
                if (length == 0)
                    return null;
            }

            var result = new string(buffer, 0, (int)length);

            // Прибираємо префікс довгих шляхів Windows (\\?\ або \\?\UNC\)
            if (result.StartsWith(@"\\?\UNC\", StringComparison.OrdinalIgnoreCase))
                return @"\\" + result[8..];

            if (result.StartsWith(@"\\?\", StringComparison.Ordinal))
                return result[4..];

            return result;
        }
        catch
        {
            return null;
        }
    }

    public string? GetOwnerSid(string path)
    {
        var security = GetSecurity(path);
        return security?.GetOwner(typeof(SecurityIdentifier))?.Value;
    }

    public IReadOnlyList<FileAccessRuleInfo> GetAccessRules(string path)
    {
        var security = GetSecurity(path);
        if (security is null)
            return [];

        var rules = security.GetAccessRules(includeExplicit: true, includeInherited: true, typeof(SecurityIdentifier));
        var result = new List<FileAccessRuleInfo>();

        foreach (FileSystemAccessRule rule in rules)
        {
            var sid = rule.IdentityReference.Value;
            var isAllow = rule.AccessControlType == AccessControlType.Allow;
            var hasWrite = (rule.FileSystemRights & DangerousWriteRights) != 0;

            result.Add(new FileAccessRuleInfo(sid, isAllow, hasWrite));
        }

        return result;
    }

    private static FileSystemSecurity? GetSecurity(string path)
    {
        if (Directory.Exists(path))
            return new DirectoryInfo(path).GetAccessControl();

        if (File.Exists(path))
            return new FileInfo(path).GetAccessControl();

        return null;
    }
}