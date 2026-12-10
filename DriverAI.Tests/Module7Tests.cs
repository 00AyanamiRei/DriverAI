using System.Text.Json;
using DriverAI.Core.Models;
using DriverAI.Core.Services;
using DriverAI.Core.Services.Security;
using Xunit;

namespace DriverAI.Tests;

public sealed class DriverHashAuditorTests : IDisposable
{
    private readonly string _tempDir;

    public DriverHashAuditorTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"DriverAI_SecTests_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempDir);
    }

    [Fact]
    public void CheckFile_DetectsMatchingHashFromBlocklist()
    {
        var sysFile = Path.Combine(_tempDir, "vuln.sys");
        File.WriteAllBytes(sysFile, [1, 2, 3, 4, 5]);
        var expectedHash = DriverHashAuditor.ComputeSha256(sysFile);

        var json = JsonSerializer.Serialize(new[]
        {
            new VulnerableDriverEntry(expectedHash, "vuln.sys", "LOLDrivers", "Known vulnerable driver")
        });

        var auditor = new DriverHashAuditor();
        auditor.LoadFromJson(json);

        var finding = auditor.CheckFile("Test Device", "oem99.inf", sysFile);

        Assert.NotNull(finding);
        Assert.Equal("LOLDrivers", finding.Source);
        Assert.Equal(expectedHash, finding.Sha256);
    }

    [Fact]
    public void CheckFile_ReturnsNull_WhenHashIsCleanOrFileMissing()
    {
        var sysFile = Path.Combine(_tempDir, "clean.sys");
        File.WriteAllBytes(sysFile, [9, 8, 7]);

        var auditor = new DriverHashAuditor();
        auditor.AddEntries([new VulnerableDriverEntry("0000", "bad.sys", "MicrosoftBlocklist")]);

        Assert.Null(auditor.CheckFile("Clean Device", "oem1.inf", sysFile));
        Assert.Null(auditor.CheckFile("Missing", null, Path.Combine(_tempDir, "missing.sys")));
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
            Directory.Delete(_tempDir, recursive: true);
    }
}

public sealed class InventoryExportServiceTests
{
    private static IReadOnlyList<DriverInfo> SampleDrivers() =>
    [
        new DriverInfo
        {
            Id = "1",
            DeviceName = "NVIDIA GeForce RTX 4070",
            Manufacturer = "NVIDIA, Inc.",
            Category = DriverCategory.Display,
            DriverVersion = "31.0.15.5123",
            DriverDate = new DateOnly(2025, 1, 15),
            InfName = "oem12.inf",
            IsSigned = true,
            ErrorCode = 0,
            HardwareIds = [@"PCI\VEN_10DE&DEV_2786"]
        }
    ];

    [Fact]
    public void ExportToJson_ContainsDriversAndTotalCount()
    {
        var exporter = new InventoryExportService();
        var json = exporter.ExportToJson(SampleDrivers());

        Assert.Contains("\"TotalDrivers\": 1", json);
        Assert.Contains("NVIDIA GeForce RTX 4070", json);
    }

    [Fact]
    public void ExportToCsv_EscapesCommasAndWritesHeader()
    {
        var exporter = new InventoryExportService();
        var csv = exporter.ExportToCsv(SampleDrivers());

        Assert.StartsWith("DeviceName,Manufacturer,Category,", csv);
        Assert.Contains("\"NVIDIA, Inc.\"", csv);
    }

    [Fact]
    public void ExportToHtml_IncludesTableAndSecurityFindings()
    {
        var exporter = new InventoryExportService();
        var findings = new[]
        {
            new DriverSecurityFinding("Test Device", "oem9.inf", @"C:\vuln.sys", "ABCD", "LOLDrivers", "Test")
        };

        var html = exporter.ExportToHtml(SampleDrivers(), findings);

        Assert.Contains("<table>", html);
        Assert.Contains("NVIDIA GeForce RTX 4070", html);
        Assert.Contains("Security Findings (1)", html);
        Assert.Contains("LOLDrivers", html);
    }
}