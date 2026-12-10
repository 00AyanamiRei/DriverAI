using System.Runtime.Versioning;
using DriverAI.Core.Security;
using Xunit;

namespace DriverAI.Tests;

[SupportedOSPlatform("windows")]
public sealed class CatSignatureVerifierTests : IDisposable
{
    private readonly string _tempFile;

    public CatSignatureVerifierTests()
    {
        _tempFile = Path.Combine(Path.GetTempPath(), $"test_cat_{Guid.NewGuid():N}.cat");
    }

    [Fact]
    public void VerifyCatalogFile_MissingFile_ReturnsFalseWithMinusOneStatus()
    {
        var missingPath = Path.Combine(Path.GetTempPath(), $"missing_{Guid.NewGuid():N}.cat");

        var isValid = CatSignatureVerifier.VerifyCatalogFile(missingPath, out var status);

        Assert.False(isValid);
        Assert.Equal(-1, status);
    }

    [Fact]
    public void VerifyCatalogFile_UnsignedTempFile_ReturnsFalseWithNonZeroStatus()
    {
        File.WriteAllText(_tempFile, "not a valid signed catalog");

        var isValid = CatSignatureVerifier.VerifyCatalogFile(_tempFile, out var status);

        Assert.False(isValid);
        Assert.NotEqual(0, status);
    }

    public void Dispose()
    {
        try
        {
            if (File.Exists(_tempFile))
                File.Delete(_tempFile);
        }
        catch { }
    }
}