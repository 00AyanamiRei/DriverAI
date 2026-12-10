using System.Runtime.Versioning;
using DriverAI.Core.Security;
using Xunit;

namespace DriverAI.Tests;

[SupportedOSPlatform("windows")]
public sealed class WindowsFileSecurityReaderTests : IDisposable
{
    private readonly string _tempDir;
    private readonly string _tempFile;
    private readonly WindowsFileSecurityReader _sut = new();

    public WindowsFileSecurityReaderTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"DriverAI_SecTests_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempDir);

        _tempFile = Path.Combine(_tempDir, "test.txt");
        File.WriteAllText(_tempFile, "security test");
    }

    [Fact]
    public void Exists_ExistingFileAndDirectory_ReturnsTrue()
    {
        Assert.True(_sut.Exists(_tempFile));
        Assert.True(_sut.Exists(_tempDir));
    }

    [Fact]
    public void Exists_MissingPath_ReturnsFalse()
    {
        var missing = Path.Combine(_tempDir, "missing.txt");
        Assert.False(_sut.Exists(missing));
    }

    [Fact]
    public void IsReparsePoint_NormalFileAndMissingPath_ReturnsFalse()
    {
        Assert.False(_sut.IsReparsePoint(_tempFile));
        Assert.False(_sut.IsReparsePoint(Path.Combine(_tempDir, "missing.txt")));
    }

    [Fact]
    public void GetFullPath_RelativePath_ReturnsNormalizedFullPath()
    {
        var unnormalized = Path.Combine(_tempDir, ".", "sub", "..", "test.txt");
        var fullPath = _sut.GetFullPath(unnormalized);

        Assert.Equal(Path.GetFullPath(_tempFile), fullPath);
    }

    [Fact]
    public void GetFinalPath_ExistingFileAndDirectory_ReturnsResolvedPathWithoutDevicePrefix()
    {
        var finalFile = _sut.GetFinalPath(_tempFile);
        var finalDir = _sut.GetFinalPath(_tempDir);

        Assert.NotNull(finalFile);
        Assert.False(finalFile.StartsWith(@"\\?\", StringComparison.Ordinal));
        Assert.EndsWith("test.txt", finalFile, StringComparison.OrdinalIgnoreCase);

        Assert.NotNull(finalDir);
        Assert.False(finalDir.StartsWith(@"\\?\", StringComparison.Ordinal));
    }

    [Fact]
    public void GetFinalPath_MissingPath_ReturnsNull()
    {
        var missing = Path.Combine(_tempDir, "does_not_exist.txt");
        Assert.Null(_sut.GetFinalPath(missing));
    }

    [Fact]
    public void GetOwnerSid_ExistingFileAndDirectory_ReturnsValidSid()
    {
        var fileSid = _sut.GetOwnerSid(_tempFile);
        var dirSid = _sut.GetOwnerSid(_tempDir);

        Assert.False(string.IsNullOrWhiteSpace(fileSid));
        Assert.StartsWith("S-1-", fileSid);

        Assert.False(string.IsNullOrWhiteSpace(dirSid));
        Assert.StartsWith("S-1-", dirSid);
    }

    [Fact]
    public void GetOwnerSid_MissingPath_ReturnsNull()
    {
        var missing = Path.Combine(_tempDir, "missing.txt");
        Assert.Null(_sut.GetOwnerSid(missing));
    }

    [Fact]
    public void GetAccessRules_ExistingFileAndDirectory_ReturnsRules()
    {
        var fileRules = _sut.GetAccessRules(_tempFile);
        var dirRules = _sut.GetAccessRules(_tempDir);

        Assert.NotEmpty(fileRules);
        Assert.NotEmpty(dirRules);
    }

    [Fact]
    public void GetAccessRules_MissingPath_ReturnsEmpty()
    {
        var missing = Path.Combine(_tempDir, "missing.txt");
        Assert.Empty(_sut.GetAccessRules(missing));
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_tempDir))
                Directory.Delete(_tempDir, recursive: true);
        }
        catch { }
    }
}