using DriverAI.Core.Models;
using DriverAI.Core.Services;
using Xunit;

namespace DriverAI.Tests;

public sealed class DriverUpdateEvaluatorTests
{
    private static DriverUpdateInfo CreateUpdate(string? hardwareId = null, string? driverModel = null) =>
        new DriverUpdateInfo("upd-1", "Test Update", null, null, null, null, null, null, default, null, null) with
        {
            HardwareId = hardwareId,
            DriverModel = driverModel
        };

    [Fact]
    public void IsOutdated_WhenUpdateAvailable_ReturnsTrueEvenIfDriverIsNew()
    {
        var driver = new DriverInfo
        {
            Id = "1",
            DeviceName = "NVIDIA GeForce RTX 4070",
            DriverDate = DateOnly.FromDateTime(DateTime.Today),
            HardwareIds = [@"PCI\VEN_10DE&DEV_2786"]
        };

        var updates = new[]
        {
            CreateUpdate(hardwareId: @"pci\ven_10de&dev_2786")
        };

        Assert.True(DriverUpdateEvaluator.IsOutdated(driver, updates));
    }

    [Fact]
    public void IsOutdated_NoUpdatesAndDriverOlderThanThreshold_ReturnsTrue()
    {
        var driver = new DriverInfo
        {
            Id = "2",
            DeviceName = "Old Audio Device",
            DriverDate = DateOnly.FromDateTime(DateTime.Today.AddYears(-3))
        };

        Assert.True(DriverUpdateEvaluator.IsOutdated(driver, [], ageThresholdYears: 2));
    }

    [Fact]
    public void IsOutdated_NoUpdatesAndDriverNewerThanThreshold_ReturnsFalse()
    {
        var driver = new DriverInfo
        {
            Id = "3",
            DeviceName = "Recent Audio Device",
            DriverDate = DateOnly.FromDateTime(DateTime.Today.AddMonths(-6))
        };

        Assert.False(DriverUpdateEvaluator.IsOutdated(driver, [], ageThresholdYears: 2));
    }

    [Fact]
    public void IsOutdated_NoUpdatesAndNullDate_ReturnsFalse()
    {
        var driver = new DriverInfo
        {
            Id = "4",
            DeviceName = "Unknown Date Device",
            DriverDate = null
        };

        Assert.False(DriverUpdateEvaluator.IsOutdated(driver, []));
    }

    [Fact]
    public void MatchesDriver_ByHardwareIdCaseInsensitive_ReturnsTrue()
    {
        var driver = new DriverInfo
        {
            Id = "5",
            DeviceName = "Realtek PCIe GbE Family Controller",
            HardwareIds = [@"PCI\VEN_10EC&DEV_8168"]
        };
        var update = CreateUpdate(hardwareId: @"pci\ven_10ec&dev_8168");

        Assert.True(DriverUpdateEvaluator.MatchesDriver(update, driver));
    }

    [Fact]
    public void MatchesDriver_ByDriverModelSubstring_ReturnsTrue()
    {
        var driver = new DriverInfo
        {
            Id = "6",
            DeviceName = "Intel(R) Wi-Fi 6E AX211 160MHz"
        };
        var update = CreateUpdate(driverModel: "ax211");

        Assert.True(DriverUpdateEvaluator.MatchesDriver(update, driver));
    }

    [Fact]
    public void MatchesDriver_NoMatchOrEmptyFields_ReturnsFalse()
    {
        var driver = new DriverInfo
        {
            Id = "7",
            DeviceName = "Standard Mouse",
            HardwareIds = [@"HID\VID_046D"]
        };
        var update = CreateUpdate(hardwareId: "   ", driverModel: "Keyboard");

        Assert.False(DriverUpdateEvaluator.MatchesDriver(update, driver));
    }
}