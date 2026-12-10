using System.Runtime.Versioning;
using DriverAI.Core.Models;
using DriverAI.Core.Services;
using DriverAI.Core.Services.Security;
using Xunit;

namespace DriverAI.Tests;

[SupportedOSPlatform("windows")]
public sealed class WindowsServicesTests
{
    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task TaskScheduler_EnableWithEmptyPath_ReturnsFalse(string exePath)
    {
        var sut = new WindowsTaskSchedulerService();

        var result = await sut.SetWeeklyCheckAsync(enabled: true, exePath);

        Assert.False(result);
    }

    [Fact]
    public async Task TaskScheduler_EnableWithMissingExe_ReturnsFalse()
    {
        var sut = new WindowsTaskSchedulerService();
        var missingExe = Path.Combine(Path.GetTempPath(), $"missing_{Guid.NewGuid():N}.exe");

        var result = await sut.SetWeeklyCheckAsync(enabled: true, missingExe);

        Assert.False(result);
    }

    [Fact]
    public async Task TaskScheduler_Disable_CompletesWithoutThrowing()
    {
        var sut = new WindowsTaskSchedulerService();

        // Повертає true, якщо задачу видалено (0) або її не існувало (1)
        var result = await sut.SetWeeklyCheckAsync(enabled: false, string.Empty);

        Assert.True(result);
    }

    [Fact]
    public void EventLogService_GetRecentDriverEvents_ReturnsListWithoutThrowing()
    {
        var sut = new WindowsEventLogService();

        var events = sut.GetRecentDriverEvents(maxEvents: 5, daysBack: 1);

        Assert.NotNull(events);
        Assert.True(events.Count <= 5);
    }

    [Fact]
    public void SystemEventCorrelation_CanBeInstantiated()
    {
        var now = DateTimeOffset.UtcNow;
        var item = new SystemEventCorrelation(
            TimeCreated: now,
            ProviderName: "Microsoft-Windows-Kernel-PnP",
            EventId: 410,
            Level: "Information",
            Message: "Device started");

        Assert.Equal(now, item.TimeCreated);
        Assert.Equal("Microsoft-Windows-Kernel-PnP", item.ProviderName);
        Assert.Equal(410, item.EventId);
        Assert.Equal("Information", item.Level);
        Assert.Equal("Device started", item.Message);
    }
}