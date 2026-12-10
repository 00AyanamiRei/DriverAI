using System.Diagnostics;
using System.Runtime.Versioning;
using System.Security;

namespace DriverAI.Services;

[SupportedOSPlatform("windows")]
public sealed class WindowsToastService
{
    public Task ShowUpdatesAvailableAsync(int count, CancellationToken ct = default)
    {
        var title = SecurityElement.Escape("DriverAI");
        var body = SecurityElement.Escape($"Знайдено оновлень драйверів: {count}. Відкрийте DriverAI для встановлення.");

        var script = $@"
[Windows.UI.Notifications.ToastNotificationManager, Windows.UI.Notifications, ContentType = WindowsRuntime] | Out-Null
[Windows.Data.Xml.Dom.XmlDocument, Windows.Data.Xml.Dom.XmlDocument, ContentType = WindowsRuntime] | Out-Null
$xml = New-Object Windows.Data.Xml.Dom.XmlDocument
$xml.LoadXml('<toast><visual><binding template=""ToastGeneric""><text>{title}</text><text>{body}</text></binding></visual></toast>')
$toast = [Windows.UI.Notifications.ToastNotification]::new($xml)
[Windows.UI.Notifications.ToastNotificationManager]::CreateToastNotifier('DriverAI').Show($toast)
";

        using var process = new Process
        {
            StartInfo = new ProcessStartInfo
            {
                FileName = "powershell.exe",
                Arguments = $"-NoProfile -NonInteractive -WindowStyle Hidden -Command \"{script.Replace("\"", "\\\"")}\"",
                UseShellExecute = false,
                CreateNoWindow = true
            }
        };

        process.Start();
        return process.WaitForExitAsync(ct);
    }
}