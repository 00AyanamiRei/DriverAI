using DriverAI.Core.Interfaces;
using DriverAI.Core.Security;
using Xunit;

namespace DriverAI.Tests;

public sealed class PathSecurityValidatorTests
{
    private const string Root = @"C:\Windows\System32\DriverStore";

    [Theory]
    [InlineData("", Root)]
    [InlineData("   ", Root)]
    [InlineData(@"C:\Windows\System32\DriverStore\FileRepository\nv.inf", "")]
    [InlineData(null!, Root)]
    public void IsPathSafe_NullOrWhitespace_ReturnsFalse(string? target, string root)
    {
        var validator = new PathSecurityValidator(new FakeFileSecurityReader());
        Assert.False(validator.IsPathSafe(target!, root));
    }

    [Fact]
    public void IsPathSafe_ValidNestedPath_ReturnsTrue()
    {
        var reader = new FakeFileSecurityReader();
        var validator = new PathSecurityValidator(reader);

        var target = @"C:\Windows\System32\DriverStore\FileRepository\nv_disp.inf";
        Assert.True(validator.IsPathSafe(target, Root));
    }

    [Fact]
    public void IsPathSafe_ExactRootPath_ReturnsTrue()
    {
        var validator = new PathSecurityValidator(new FakeFileSecurityReader());
        Assert.True(validator.IsPathSafe(Root, Root));
    }

    [Fact]
    public void IsPathSafe_PathTraversalOutsideRoot_ReturnsFalse()
    {
        var validator = new PathSecurityValidator(new FakeFileSecurityReader());
        var target = @"C:\Windows\System32\DriverStore\..\..\cmd.exe";

        Assert.False(validator.IsPathSafe(target, Root));
    }

    [Fact]
    public void IsPathSafe_SiblingDirectoryWithSamePrefix_ReturnsFalse()
    {
        var validator = new PathSecurityValidator(new FakeFileSecurityReader());
        var target = @"C:\Windows\System32\DriverStoreBackup\evil.inf";

        Assert.False(validator.IsPathSafe(target, Root));
    }

    [Fact]
    public void IsPathSafe_TargetIsReparsePoint_ReturnsFalse()
    {
        var target = @"C:\Windows\System32\DriverStore\FileRepository\nv.inf";
        var reader = new FakeFileSecurityReader(reparsePoints: [target]);
        var validator = new PathSecurityValidator(reader);

        Assert.False(validator.IsPathSafe(target, Root));
    }

    [Fact]
    public void IsPathSafe_IntermediateDirectoryIsReparsePoint_ReturnsFalse()
    {
        var symlinkDir = @"C:\Windows\System32\DriverStore\FileRepository";
        var target = @"C:\Windows\System32\DriverStore\FileRepository\nv.inf";
        var reader = new FakeFileSecurityReader(reparsePoints: [symlinkDir]);
        var validator = new PathSecurityValidator(reader);

        Assert.False(validator.IsPathSafe(target, Root));
    }

    [Fact]
    public void IsPathSafe_RootDirectoryIsReparsePoint_ReturnsFalse()
    {
        var target = @"C:\Windows\System32\DriverStore\FileRepository\nv.inf";
        var reader = new FakeFileSecurityReader(reparsePoints: [Root]);
        var validator = new PathSecurityValidator(reader);

        Assert.False(validator.IsPathSafe(target, Root));
    }

    [Fact]
    public void ValidateSecureDirectory_ValidSystemOwnedDirectory_ReturnsTrue()
    {
        var dir = @"C:\ProgramData\DriverAI\Backups";
        var reader = new FakeFileSecurityReader(
            existingPaths: [dir],
            ownerSid: "S-1-5-18", // SYSTEM
            accessRules:
            [
                new FileAccessRuleInfo("S-1-5-18", IsAllow: true, HasWriteOrModifyRights: true),
                new FileAccessRuleInfo("S-1-5-32-545", IsAllow: true, HasWriteOrModifyRights: false) // Users: Read-only
            ]);

        var validator = new PathSecurityValidator(reader);
        var result = validator.ValidateSecureDirectory(dir);

        Assert.True(result.IsValid);
    }

    [Fact]
    public void ValidateSecureDirectory_UntrustedOwner_ReturnsFalse()
    {
        var dir = @"C:\ProgramData\DriverAI\Backups";
        var reader = new FakeFileSecurityReader(
            existingPaths: [dir],
            ownerSid: "S-1-5-21-1000"); // Звичайний користувач

        var validator = new PathSecurityValidator(reader);
        var result = validator.ValidateSecureDirectory(dir);

        Assert.False(result.IsValid);
        Assert.Contains("owner", result.FailureReason, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ValidateSecureDirectory_UsersHaveWriteAccess_ReturnsFalse()
    {
        var dir = @"C:\ProgramData\DriverAI\Backups";
        var reader = new FakeFileSecurityReader(
            existingPaths: [dir],
            ownerSid: "S-1-5-32-544", // Administrators
            accessRules:
            [
                new FileAccessRuleInfo("S-1-5-32-545", IsAllow: true, HasWriteOrModifyRights: true) // Users: Write!
            ]);

        var validator = new PathSecurityValidator(reader);
        var result = validator.ValidateSecureDirectory(dir);

        Assert.False(result.IsValid);
        Assert.Contains("DACL", result.FailureReason, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ValidateSecureDirectory_FinalPathMismatch_ReturnsFalse()
    {
        var dir = @"C:\ProgramData\DriverAI\Backups";
        var reader = new FakeFileSecurityReader(
            existingPaths: [dir],
            finalPath: @"D:\Redirected\Backups");

        var validator = new PathSecurityValidator(reader);
        var result = validator.ValidateSecureDirectory(dir);

        Assert.False(result.IsValid);
        Assert.Contains("Final path", result.FailureReason, StringComparison.OrdinalIgnoreCase);
    }   

    private sealed class FakeFileSecurityReader : IFileSecurityReader
    {
        private readonly HashSet<string> _reparsePoints;
        private readonly HashSet<string> _existingPaths;
        private readonly string? _finalPath;
        private readonly string? _ownerSid;
        private readonly IReadOnlyList<FileAccessRuleInfo> _accessRules;

        public FakeFileSecurityReader(
            IEnumerable<string>? reparsePoints = null,
            IEnumerable<string>? existingPaths = null,
            string? finalPath = null,
            string? ownerSid = "S-1-5-18",
            IReadOnlyList<FileAccessRuleInfo>? accessRules = null)
        {
            _reparsePoints = new HashSet<string>(reparsePoints ?? [], StringComparer.OrdinalIgnoreCase);
            _existingPaths = new HashSet<string>(existingPaths ?? [], StringComparer.OrdinalIgnoreCase);
            _finalPath = finalPath;
            _ownerSid = ownerSid;
            _accessRules = accessRules ?? [];
        }

        public bool Exists(string path) => _reparsePoints.Contains(path) || _existingPaths.Contains(path);
        public bool IsReparsePoint(string path) => _reparsePoints.Contains(path);
        public string GetFullPath(string path) => Path.GetFullPath(path);
        public string? GetFinalPath(string path) => _finalPath ?? Path.GetFullPath(path);
        public string? GetOwnerSid(string path) => _ownerSid;
        public IReadOnlyList<FileAccessRuleInfo> GetAccessRules(string path) => _accessRules;
    }
}