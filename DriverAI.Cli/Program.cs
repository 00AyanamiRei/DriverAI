using DriverAI.Core.Ipc;
using DriverAI.Core.Services;

if (args.Length == 0)
{
    PrintHelp();
    return 1;
}

var command = args[0].ToLowerInvariant();

try
{
    return command switch
    {
        "scan" => await HandleScanAsync(args.Skip(1).ToArray()),
        "backup" => await HandleBackupAsync(args.Skip(1).ToArray()),
        "--help" or "-h" or "help" => PrintHelp(),
        _ => UnknownCommand(command)
    };
}
catch (Exception ex)
{
    Console.Error.WriteLine($"Error: {ex.Message}");
    return 1;
}

static async Task<int> HandleScanAsync(string[] options)
{
    var asJson = options.Any(o => o.Equals("--json", StringComparison.OrdinalIgnoreCase));

    var scanner = new WmiDriverScanner();
    var drivers = await scanner.ScanAsync();

    if (asJson)
    {
        var exporter = new InventoryExportService();
        Console.WriteLine(exporter.ExportToJson(drivers));
    }
    else
    {
        Console.WriteLine($"Found {drivers.Count} drivers:");
        foreach (var d in drivers)
        {
            var err = (d.ErrorCode ?? 0) != 0 ? $" [ERR {d.ErrorCode}]" : string.Empty;
            Console.WriteLine($"- {d.DeviceName} | {d.DriverVersion} | {d.InfName ?? "No INF"}{err}");
        }
    }

    return 0;
}

static async Task<int> HandleBackupAsync(string[] options)
{
    var backupAll = options.Any(o => o.Equals("--all", StringComparison.OrdinalIgnoreCase));
    if (!backupAll)
    {
        Console.Error.WriteLine("Missing required flag: --all");
        Console.Error.WriteLine("Usage: driverai backup --all");
        return 1;
    }

    var elevatedPath = Path.Combine(AppContext.BaseDirectory, "DriverAI.Elevated.exe");
    await using var ipcClient = new ElevatedIpcClient(elevatedPath);
    var backupService = new BackupService(ipcClient);

    var scanner = new WmiDriverScanner();
    var drivers = await scanner.ScanAsync();

    var progress = new Progress<OperationProgress>(p =>
        Console.WriteLine($"[{p.Percentage}%] {p.Message}"));

    Console.WriteLine("Starting full third-party driver backup...");
    var backups = await backupService.BackupAllThirdPartyAsync(drivers, progress);
    Console.WriteLine($"Backup complete. Exported {backups.Count} driver packages.");

    return 0;
}

static int PrintHelp()
{
    Console.WriteLine("""
        DriverAI CLI
        Usage:
          driverai scan [--json]    Scan installed drivers (optionally output JSON)
          driverai backup --all     Export all third-party drivers via Elevated service
        """);
    return 0;
}

static int UnknownCommand(string cmd)
{
    Console.Error.WriteLine($"Unknown command: {cmd}");
    PrintHelp();
    return 1;
}