using DriverAI.Core.Security;
using DriverAI.Elevated;

var pipeName = args.Length >= 2 && args[0] == "--pipe"
    ? args[1]
    : "DriverAI_Elevated_Pipe";

var validator = new PathSecurityValidator(new WindowsFileSecurityReader());
var server = new PipeServer(pipeName, validator);

using var cts = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true;
    cts.Cancel();
};

await server.RunAsync(cts.Token);