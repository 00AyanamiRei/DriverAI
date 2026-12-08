using System.Globalization;
using System.Management;
using System.Runtime.Versioning;
using DriverAI.Core.Interfaces;
using DriverAI.Core.Models;
using System.Diagnostics;
using System.Text;
using System.Xml.Linq;

namespace DriverAI.Core.Services;

[SupportedOSPlatform("windows")]
public sealed class WmiDriverScanner : IDriverScanner
{
    public Task<IReadOnlyList<DriverInfo>> ScanAsync(CancellationToken cancellationToken = default)
    {
        return Task.Run<IReadOnlyList<DriverInfo>>(async () =>
        {
            var results = new List<DriverInfo>();
            var errorCodes = GetDeviceErrorCodes(cancellationToken);

            ScanPnpDrivers(results, errorCodes, cancellationToken);
            ScanPrinterDrivers(results, cancellationToken);
            await ScanDisconnectedDevicesAsync(results, cancellationToken);

            return results;
        }, cancellationToken);
    }

    private static Dictionary<string, int> GetDeviceErrorCodes(CancellationToken ct)
    {
        var map = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        using var searcher = new ManagementObjectSearcher("SELECT DeviceID, ConfigManagerErrorCode FROM Win32_PnPEntity");
        using var collection = searcher.Get();

        foreach (ManagementObject obj in collection)
        {
            ct.ThrowIfCancellationRequested();
            var deviceId = obj["DeviceID"]?.ToString();
            if (!string.IsNullOrWhiteSpace(deviceId) && obj["ConfigManagerErrorCode"] is uint code)
            {
                map[deviceId] = (int)code;
            }
        }

        return map;
    }

    private static void ScanPnpDrivers(
        List<DriverInfo> results,
        Dictionary<string, int> errorCodes,
        CancellationToken ct)
    {
        const string query = """
            SELECT DeviceID, DeviceName, DriverVersion, DriverDate,
                   Manufacturer, DeviceClass, InfName, IsSigned, HardwareID
            FROM Win32_PnPSignedDriver
            """;

        using var searcher = new ManagementObjectSearcher(query);
        using var collection = searcher.Get();

        foreach (ManagementObject obj in collection)
        {
            ct.ThrowIfCancellationRequested();

            var deviceId = obj["DeviceID"]?.ToString();
            var name = obj["DeviceName"]?.ToString();
            if (string.IsNullOrWhiteSpace(deviceId) || string.IsNullOrWhiteSpace(name))
                continue;

            var className = obj["DeviceClass"]?.ToString();
            var hardwareIds = obj["HardwareID"] is string[] ids ? ids : [];
            int? errorCode = errorCodes.TryGetValue(deviceId, out var code) ? code : null;

            results.Add(new DriverInfo
            {
                Id = deviceId,
                DeviceName = name,
                DriverVersion = obj["DriverVersion"]?.ToString(),
                DriverDate = ParseWmiDate(obj["DriverDate"]?.ToString()),
                Manufacturer = obj["Manufacturer"]?.ToString(),
                ClassName = className,
                Category = MapCategory(className),
                InfName = obj["InfName"]?.ToString(),
                IsSigned = obj["IsSigned"] as bool?,
                ErrorCode = errorCode,
                HardwareIds = hardwareIds,
                IsDisconnected = false,
                IsPrinterDriver = false
            });
        }
    }

    private static void ScanPrinterDrivers(List<DriverInfo> results, CancellationToken ct)
    {
        using var searcher = new ManagementObjectSearcher("SELECT Name, Version, InfName FROM Win32_PrinterDriver");
        using var collection = searcher.Get();

        foreach (ManagementObject obj in collection)
        {
            ct.ThrowIfCancellationRequested();

            var name = obj["Name"]?.ToString();
            if (string.IsNullOrWhiteSpace(name))
                continue;

            results.Add(new DriverInfo
            {
                Id = $"PRINTER\\{name}",
                DeviceName = name,
                DriverVersion = obj["Version"]?.ToString(),
                ClassName = "Printer",
                Category = DriverCategory.Printer,
                InfName = obj["InfName"]?.ToString(),
                IsPrinterDriver = true
            });
        }
    }

    private static DateOnly? ParseWmiDate(string? wmiDate)
    {
        if (string.IsNullOrWhiteSpace(wmiDate) || wmiDate.Length < 8)
            return null;

        return DateOnly.TryParseExact(
            wmiDate[..8],
            "yyyyMMdd",
            CultureInfo.InvariantCulture,
            DateTimeStyles.None,
            out var date)
            ? date
            : null;
    }

    private static DriverCategory MapCategory(string? className) => className?.ToUpperInvariant() switch
    {
        "DISPLAY" => DriverCategory.Display,
        "NET" => DriverCategory.Network,
        "MEDIA" or "AUDIOENDPOINT" => DriverCategory.Audio,
        "PRINTER" => DriverCategory.Printer,
        "USB" or "HIDCLASS" or "KEYBOARD" or "MOUSE" or "BLUETOOTH" => DriverCategory.UsbPeripheral,
        "SYSTEM" or "DISKDRIVE" or "SCSIADAPTER" or "HDC" => DriverCategory.System,
        _ => DriverCategory.Other
    };

    private static async Task ScanDisconnectedDevicesAsync(List<DriverInfo> results, CancellationToken ct)
    {
        var existingIds = new HashSet<string>(results.Select(d => d.Id), StringComparer.OrdinalIgnoreCase);

        using var process = new Process
        {
            StartInfo = new ProcessStartInfo
            {
                FileName = "pnputil.exe",
                Arguments = "/enum-devices /disconnected /format xml",
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
                StandardOutputEncoding = Encoding.UTF8
            }
        };

        process.Start();
        var xmlOutput = await process.StandardOutput.ReadToEndAsync(ct);
        await process.WaitForExitAsync(ct);

        if (process.ExitCode != 0 || string.IsNullOrWhiteSpace(xmlOutput))
            return;

        var doc = XDocument.Parse(xmlOutput);
        var devices = doc.Descendants("Device");

        foreach (var device in devices)
        {
            ct.ThrowIfCancellationRequested();

            var instanceId = device.Attribute("InstanceId")?.Value;
            var description = device.Element("DeviceDescription")?.Value;

            if (string.IsNullOrWhiteSpace(instanceId) || string.IsNullOrWhiteSpace(description))
                continue;

            if (!existingIds.Add(instanceId))
                continue;

            var className = device.Element("ClassName")?.Value;

            results.Add(new DriverInfo
            {
                Id = instanceId,
                DeviceName = description,
                Manufacturer = device.Element("ManufacturerName")?.Value,
                ClassName = className,
                Category = MapCategory(className),
                PublishedName = device.Element("DriverName")?.Value,
                IsDisconnected = true,
                IsPrinterDriver = false
            });
        }
    }
}