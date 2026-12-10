using DriverAI.Core.Models;
using System.Diagnostics.Eventing.Reader;
using System.Runtime.Versioning;

namespace DriverAI.Core.Services.Security;

public sealed class WindowsEventLogService
{
    [SupportedOSPlatform("windows")]
    public IReadOnlyList<SystemEventCorrelation> GetRecentDriverEvents(int maxEvents = 50, int daysBack = 7)
    {
        var results = new List<SystemEventCorrelation>();
        var cutoff = DateTime.UtcNow.AddDays(-daysBack).ToString("o");

        // Фільтруємо Kernel-PnP, Service Control Manager, BugCheck (1001), WHEA-Logger
        var xPath = $"""
            *[System[
                TimeCreated[@SystemTime >= '{cutoff}'] and (
                    Provider[@Name='Microsoft-Windows-Kernel-PnP'] or
                    Provider[@Name='Service Control Manager'] or
                    (Provider[@Name='Microsoft-Windows-WER-SystemErrorReporting'] and EventID=1001) or
                    (Provider[@Name='BugCheck'] and EventID=1001) or
                    Provider[@Name='Microsoft-Windows-WHEA-Logger']
                )
            ]]
            """;

        try
        {
            var query = new EventLogQuery("System", PathType.LogName, xPath)
            {
                ReverseDirection = true
            };

            using var reader = new EventLogReader(query);
            EventRecord? record;
            while (results.Count < maxEvents && (record = reader.ReadEvent()) is not null)
            {
                using (record)
                {
                    results.Add(new SystemEventCorrelation(
                        TimeCreated: record.TimeCreated?.ToUniversalTime() ?? DateTimeOffset.UtcNow,
                        ProviderName: record.ProviderName ?? "Unknown",
                        EventId: record.Id,
                        Level: record.LevelDisplayName ?? "Info",
                        Message: Truncate(record.FormatDescription() ?? string.Empty, 300)));
                }
            }
        }
        catch
        {
            // Якщо журнал недоступний або обмежені права — повертаємо те, що вдалось прочитати
        }

        return results;
    }

    private static string Truncate(string text, int maxLen) =>
        text.Length <= maxLen ? text : text[..maxLen] + "...";
}