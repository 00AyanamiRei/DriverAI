using DriverAI.Core.Interfaces;
using DriverAI.Core.Security;
using DriverAI.Elevated;
using DriverAI.Elevated.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Serilog;

var pipeName = args.Length >= 2 && args[0] == "--pipe"
    ? args[1]
    : "DriverAI_Elevated_Pipe";

var fileReader = new WindowsFileSecurityReader();
var validator = new PathSecurityValidator(fileReader);
var secureLogsDir = SecureLogDirectory.EnsureAndValidate(validator);

var loggerConfig = new LoggerConfiguration()
    .MinimumLevel.Information();

if (secureLogsDir is not null)
{
    loggerConfig.WriteTo.File(
        Path.Combine(secureLogsDir, "elevated-.log"),
        rollingInterval: RollingInterval.Day,
        retainedFileCountLimit: 14);
}

Log.Logger = loggerConfig.CreateLogger();

var services = new ServiceCollection();
services.AddLogging(builder => builder.AddSerilog(Log.Logger, dispose: true));
services.AddSingleton<IFileSecurityReader>(fileReader);
services.AddSingleton(validator);
services.AddSingleton(sp => new PipeServer(
    pipeName,
    sp.GetRequiredService<PathSecurityValidator>(),
    new WmiRestorePointService()));

await using var provider = services.BuildServiceProvider();
var logger = provider.GetRequiredService<ILogger<Program>>();

if (secureLogsDir is null)
{
    logger.LogWarning("Secure log directory validation failed. File logging is disabled.");
}

using var cts = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true;
    cts.Cancel();
};

try
{
    var server = provider.GetRequiredService<PipeServer>();
    await server.RunAsync(cts.Token);
}
catch (OperationCanceledException)
{
    logger.LogInformation("Elevated server stopped by cancellation.");
}
catch (Exception ex)
{
    logger.LogCritical(ex, "Unhandled exception in DriverAI.Elevated.");
    throw;
}
finally
{
    await Log.CloseAndFlushAsync();
}