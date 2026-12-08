using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;
using DriverAI.Core.Security;

namespace DriverAI.Elevated;

[SupportedOSPlatform("windows")]
public static class SecureLogDirectory
{
    public static string? EnsureAndValidate(PathSecurityValidator validator)
    {
        var programData = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
        var rootDir = Path.Combine(programData, "DriverAI");
        var logsDir = Path.Combine(rootDir, "logs");

#if DEBUG
        EnsureDirectoryWithAcl(rootDir);
        EnsureDirectoryWithAcl(logsDir);
#endif

        var validation = validator.ValidateSecureDirectory(logsDir);
        return validation.IsValid ? logsDir : null;
    }

    private static void EnsureDirectoryWithAcl(string path)
    {
        if (Directory.Exists(path))
            return;

        var security = new DirectorySecurity();
        // Вимикаємо успадкування, щоб не підтягнути зайві права з ProgramData
        security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);

        var systemSid = new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null);
        var adminsSid = new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null);
        var usersSid = new SecurityIdentifier(WellKnownSidType.BuiltinUsersSid, null);

        var inheritFlags = InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit;

        security.AddAccessRule(new FileSystemAccessRule(
            systemSid, FileSystemRights.FullControl, inheritFlags, PropagationFlags.None, AccessControlType.Allow));

        security.AddAccessRule(new FileSystemAccessRule(
            adminsSid, FileSystemRights.FullControl, inheritFlags, PropagationFlags.None, AccessControlType.Allow));

        security.AddAccessRule(new FileSystemAccessRule(
            usersSid, FileSystemRights.ReadAndExecute, inheritFlags, PropagationFlags.None, AccessControlType.Allow));

        FileSystemAclExtensions.CreateDirectory(security, path);
    }
}