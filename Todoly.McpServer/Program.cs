using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using ModelContextProtocol.Server;
using Todoly.Services;

if (args.Contains("--help", StringComparer.Ordinal) || args.Contains("-h", StringComparer.Ordinal))
{
    Console.WriteLine("Todoly MCP server");
    Console.WriteLine("  No arguments: run an MCP stdio server for MCP clients that launch the process.");
    Console.WriteLine("  --http [--port <port>]: run a standalone loopback HTTP server controlled by the desktop and TUI apps.");
    return 0;
}

if (args.Contains("--http", StringComparer.Ordinal))
    return await RunHttpServerAsync(args);

await RunStdioServerAsync();
return 0;

static async Task RunStdioServerAsync()
{
    var builder = Host.CreateApplicationBuilder(Array.Empty<string>());
    builder.Logging.AddConsole(options => options.LogToStandardErrorThreshold = LogLevel.Trace);
    builder.Services
        .AddMcpServer()
        .WithStdioServerTransport()
        .WithToolsFromAssembly();
    await builder.Build().RunAsync();
}

static async Task<int> RunHttpServerAsync(string[] arguments)
{
    var port = McpServerDefaults.Port;
    for (var index = 0; index < arguments.Length; index++)
    {
        if (arguments[index] != "--port")
            continue;
        if (index + 1 >= arguments.Length || !int.TryParse(arguments[++index], out port) || port is < 1024 or > 65535)
        {
            Console.Error.WriteLine("--port requires a number between 1024 and 65535.");
            return 2;
        }
    }

    var builder = WebApplication.CreateBuilder(Array.Empty<string>());
    builder.WebHost.UseUrls($"http://127.0.0.1:{port}");
    builder.Logging.AddConsole(options => options.LogToStandardErrorThreshold = LogLevel.Trace);
    builder.Services
        .AddMcpServer()
        .WithHttpTransport(options => options.Stateless = true)
        .WithToolsFromAssembly();

    var app = builder.Build();
    app.MapGet("/health", () => Results.Ok(new { service = "Todoly MCP", processId = Environment.ProcessId }));
    app.MapPost("/control/stop", (HttpContext context, IHostApplicationLifetime lifetime) =>
    {
        var expectedToken = Environment.GetEnvironmentVariable(McpServerDefaults.ControlTokenEnvironmentVariable);
        var suppliedToken = context.Request.Headers[McpServerDefaults.ControlTokenHeader].ToString();
        if (string.IsNullOrEmpty(expectedToken) || !TokensMatch(expectedToken, suppliedToken))
            return Results.Unauthorized();

        lifetime.StopApplication();
        return Results.Accepted();
    });
    app.MapMcp("/mcp");
    await app.RunAsync();
    return 0;
}

static bool TokensMatch(string expected, string supplied)
{
    var expectedBytes = Encoding.UTF8.GetBytes(expected);
    var suppliedBytes = Encoding.UTF8.GetBytes(supplied);
    return expectedBytes.Length == suppliedBytes.Length && CryptographicOperations.FixedTimeEquals(expectedBytes, suppliedBytes);
}
