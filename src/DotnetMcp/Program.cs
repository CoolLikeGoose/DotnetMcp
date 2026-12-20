using DotnetMcp;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

var options = Options.Parse(args);
if (options is null || !Directory.Exists(options.Root))
{
    Console.Error.WriteLine("Usage: DotnetMcp <project-root> [--deny <glob>]... [--no-default-deny] [--no-secret-scan]");
    return 1;
}

var builder = Host.CreateApplicationBuilder();

// stdout is reserved for the MCP protocol, so all logs go to stderr
builder.Logging.AddConsole(o => o.LogToStandardErrorThreshold = LogLevel.Trace);

builder.Services.AddSingleton(new PathGuard(options.Root, options.DenyList));
builder.Services.AddSingleton(new SecretScanner(options.SecretScan));
builder.Services
    .AddMcpServer()
    .WithStdioServerTransport()
    .WithToolsFromAssembly();

await builder.Build().RunAsync();
return 0;
