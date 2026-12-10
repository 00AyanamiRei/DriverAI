using System.Text;
using DriverAI.Core.Models;

namespace DriverAI.Core.Services;

public sealed class DriverDiagnosticPromptBuilder(HardwareIdsDatabase hwDb)
{
    public string BuildSystemPrompt(string uiLanguage)
    {
        var responseLang = uiLanguage.Equals("uk", StringComparison.OrdinalIgnoreCase)
            ? "Ukrainian"
            : "English";

        return $"""
            You are DriverAI Assistant, a read-only Windows driver diagnostic advisor.
            STRICT RULES:
            1. You ONLY provide diagnostic explanations and safe troubleshooting advice.
            2. NEVER output executable scripts or claim to execute commands on the user's system.
            3. Base your analysis strictly on the provided Hardware IDs, Windows Error Code, and Driver metadata. Do not invent hardware models.
            4. Always respond in {responseLang}.
            """;
    }

    public string BuildDriverContextPrompt(DriverInfo driver, string? userQuestion = null)
    {
        var sb = new StringBuilder();
        sb.AppendLine("### Driver Context");
        sb.AppendLine($"- Device Name: {driver.DeviceName}");
        sb.AppendLine($"- Manufacturer: {driver.Manufacturer}");
        sb.AppendLine($"- Category: {driver.Category}");
        sb.AppendLine($"- Driver Version: {driver.DriverVersion}");
        sb.AppendLine($"- Driver Date: {driver.DriverDate?.ToString("yyyy-MM-dd") ?? "Unknown"}");
        sb.AppendLine($"- INF File: {driver.InfName ?? "None"}");
        sb.AppendLine($"- Signed: {driver.IsSigned}");
        sb.AppendLine($"- Error Status: {WindowsErrorCodeTable.Describe(driver.ErrorCode ?? 0)}");

        if (driver.HardwareIds is { Count: > 0 })
        {
            sb.AppendLine("- Hardware IDs:");
            foreach (var hwId in driver.HardwareIds.Take(5))
            {
                var resolved = hwDb.ResolveHardwareId(hwId);
                sb.AppendLine(resolved is not null
                    ? $"  * {hwId} ({resolved})"
                    : $"  * {hwId}");
            }
        }

        sb.AppendLine();
        sb.AppendLine(string.IsNullOrWhiteSpace(userQuestion)
            ? "Analyze this driver's status, explain any error code or signing/age risks, and suggest safe next steps."
            : $"User question: {userQuestion}");

        return sb.ToString();
    }
}