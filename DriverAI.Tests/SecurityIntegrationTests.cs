using System.Diagnostics;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;
using DriverAI.Core.Security;
using Xunit;

namespace DriverAI.Tests;

[Trait("Category", "Integration")]
[SupportedOSPlatform("windows")]
public sealed class SecurityIntegrationTests : IDisposable
{
    private readonly string _tempRoot;

    public SecurityIntegrationTests()
    {
        _tempRoot = Path.Combine(Path.GetTempPath(), $"DriverAI_SecTest_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempRoot);
    }

    [Fact]
    public void PathSecurityValidator_RealJunctionPoint_ReturnsFalse()
    {
        var realTarget = Path.Combine(_tempRoot, "RealTarget");
        var junctionPath = Path.Combine(_tempRoot, "JunctionLink");
        Directory.CreateDirectory(realTarget);

        // Створюємо реальний junction через cmd /c mklink /J
        using var proc = Process.Start(new ProcessStartInfo
        {
            FileName = "cmd.exe",
            Arguments = $"/c mklink /J \"{junctionPath}\" \"{realTarget}\"",
            CreateNoWindow = true,
            UseShellExecute = false
        });
        proc?.WaitForExit(3000);

        Assert.True(Directory.Exists(junctionPath), "Failed to create junction for test.");

        var validator = new PathSecurityValidator(new WindowsFileSecurityReader());
        var nestedPath = Path.Combine(junctionPath, "driver.inf");

        Assert.False(validator.IsPathSafe(nestedPath, _tempRoot));
    }

    [Fact]
    public void ValidateSecureDirectory_RealInsecureDacl_ReturnsFalse()
    {
        var insecureDir = Path.Combine(_tempRoot, "InsecureDir");
        var dirInfo = Directory.CreateDirectory(insecureDir);

        // Явно додаємо групі Users право на запис
        var security = dirInfo.GetAccessControl();
        var usersSid = new SecurityIdentifier(WellKnownSidType.BuiltinUsersSid, null);
        security.AddAccessRule(new FileSystemAccessRule(
            usersSid,
            FileSystemRights.Write,
            InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit,
            PropagationFlags.None,
            AccessControlType.Allow));
        dirInfo.SetAccessControl(security);

        var validator = new PathSecurityValidator(new WindowsFileSecurityReader());
        var result = validator.ValidateSecureDirectory(insecureDir);

        Assert.False(result.IsValid);
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_tempRoot))
                Directory.Delete(_tempRoot, recursive: true);
        }
        catch
        {
            // Ігноруємо помилки очищення тимчасових файлів
        }
    }
}