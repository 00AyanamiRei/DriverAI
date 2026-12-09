using DriverAI.Core.Models;

namespace DriverAI.Core.Services;

public static class DriverUpdateEvaluator
{
    public static bool IsOutdated(
        DriverInfo driver,
        IReadOnlyList<DriverUpdateInfo> availableUpdates,
        int ageThresholdYears = 2)
    {
        bool hasAvailableUpdate = availableUpdates.Any(u => MatchesDriver(u, driver));
        if (hasAvailableUpdate)
            return true;

        if (driver.DriverDate is { } date)
        {
            var cutoff = DateOnly.FromDateTime(DateTime.Today.AddYears(-ageThresholdYears));
            return date < cutoff;
        }

        return false;
    }

    public static bool MatchesDriver(DriverUpdateInfo update, DriverInfo driver)
    {
        if (!string.IsNullOrWhiteSpace(update.HardwareId) &&
            driver.HardwareIds.Any(id => string.Equals(id, update.HardwareId, StringComparison.OrdinalIgnoreCase)))
        {
            return true;
        }

        if (!string.IsNullOrWhiteSpace(update.DriverModel) &&
            driver.DeviceName.Contains(update.DriverModel, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return false;
    }
}