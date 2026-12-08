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

    private sealed class FakeFileSecurityReader : IFileSecurityReader
    {
        private readonly HashSet<string> _reparsePoints;

        public FakeFileSecurityReader(IEnumerable<string>? reparsePoints = null)
        {
            _reparsePoints = new HashSet<string>(
                reparsePoints ?? [],
                StringComparer.OrdinalIgnoreCase);
        }

        public bool Exists(string path) => _reparsePoints.Contains(path);

        public bool IsReparsePoint(string path) => _reparsePoints.Contains(path);

        public string GetFullPath(string path) => Path.GetFullPath(path);
    }
}