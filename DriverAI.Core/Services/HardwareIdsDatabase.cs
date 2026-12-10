using System.Text.RegularExpressions;

namespace DriverAI.Core.Services;

public sealed partial class HardwareIdsDatabase
{
    private readonly Dictionary<string, string> _pciVendors = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<(string Vendor, string Device), string> _pciDevices = new();
    private readonly Dictionary<string, string> _usbVendors = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<(string Vendor, string Product), string> _usbDevices = new();

    public void LoadPciIds(string content) => ParseIds(content, _pciVendors, _pciDevices);
    public void LoadUsbIds(string content) => ParseIds(content, _usbVendors, _usbDevices);

    public string? ResolveHardwareId(string? hardwareId)
    {
        if (string.IsNullOrWhiteSpace(hardwareId))
            return null;

        var pciMatch = PciRegex().Match(hardwareId);
        if (pciMatch.Success)
        {
            var ven = pciMatch.Groups["ven"].Value.ToUpperInvariant();
            var dev = pciMatch.Groups["dev"].Value.ToUpperInvariant();
            _pciVendors.TryGetValue(ven, out var vendorName);
            _pciDevices.TryGetValue((ven, dev), out var deviceName);
            return FormatResult("PCI", ven, dev, vendorName, deviceName);
        }

        var usbMatch = UsbRegex().Match(hardwareId);
        if (usbMatch.Success)
        {
            var vid = usbMatch.Groups["vid"].Value.ToUpperInvariant();
            var pid = usbMatch.Groups["pid"].Value.ToUpperInvariant();
            _usbVendors.TryGetValue(vid, out var vendorName);
            _usbDevices.TryGetValue((vid, pid), out var deviceName);
            return FormatResult("USB", vid, pid, vendorName, deviceName);
        }

        return null;
    }

    private static string? FormatResult(string bus, string vId, string dId, string? vendor, string? device)
    {
        if (vendor is null && device is null)
            return null;

        return $"{bus} [{vId}:{dId}] -> Vendor: {vendor ?? "Unknown"}, Device: {device ?? "Unknown"}";
    }

    private static void ParseIds(
        string content,
        Dictionary<string, string> vendors,
        Dictionary<(string, string), string> devices)
    {
        string? currentVendor = null;
        using var reader = new StringReader(content);
        string? line;
        while ((line = reader.ReadLine()) is not null)
        {
            if (string.IsNullOrWhiteSpace(line) || line.StartsWith('#'))
                continue;

            // Зупиняємось на секції класів (C 00 ...)
            if (line.StartsWith("C ", StringComparison.Ordinal))
                break;

            // Рівень 2 (subdevice: дві табуляції) — пропускаємо
            if (line.StartsWith("\t\t", StringComparison.Ordinal))
                continue;

            // Рівень 1 (device: одна табуляція)
            if (line.StartsWith('\t'))
            {
                if (currentVendor is null || line.Length < 7)
                    continue;

                var trimmed = line.AsSpan(1);
                var spaceIdx = trimmed.IndexOf(' ');
                if (spaceIdx > 0)
                {
                    var devId = trimmed[..spaceIdx].ToString().ToUpperInvariant();
                    var devName = trimmed[(spaceIdx + 1)..].Trim().ToString();
                    devices[(currentVendor, devId)] = devName;
                }
                continue;
            }

            // Рівень 0 (vendor)
            var vSpaceIdx = line.IndexOf(' ');
            if (vSpaceIdx > 0)
            {
                currentVendor = line[..vSpaceIdx].ToUpperInvariant();
                vendors[currentVendor] = line[(vSpaceIdx + 1)..].Trim();
            }
        }
    }

    [GeneratedRegex(@"PCI\\VEN_(?<ven>[0-9A-Fa-f]{4})&DEV_(?<dev>[0-9A-Fa-f]{4})", RegexOptions.IgnoreCase)]
    private static partial Regex PciRegex();

    [GeneratedRegex(@"USB\\VID_(?<vid>[0-9A-Fa-f]{4})&PID_(?<pid>[0-9A-Fa-f]{4})", RegexOptions.IgnoreCase)]
    private static partial Regex UsbRegex();
}