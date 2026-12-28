using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Todoly.Services;

public static class McpServerDefaults
{
    public const int Port = 47821;
    public const string ControlTokenEnvironmentVariable = "TODOLY_MCP_CONTROL_TOKEN";
    public const string ControlTokenHeader = "X-Todoly-Control-Token";
    public static string Endpoint => $"http://127.0.0.1:{Port}/mcp";
}

public sealed record McpServerStatus(bool IsRunning, bool IsManaged, int? ProcessId, string Endpoint);

public static class McpServerController
{
    private static readonly SemaphoreSlim StartLock = new(1, 1);
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private static readonly Uri BaseUri = new($"http://127.0.0.1:{McpServerDefaults.Port}/");
    private static readonly HttpClient HttpClient = new() { Timeout = TimeSpan.FromSeconds(2) };
    private static string InstanceFile => Path.Combine(StateStore.DataDirectory, "mcp-server.json");

    public static async Task<McpServerStatus> GetStatusAsync(CancellationToken cancellationToken = default)
    {
        var health = await GetHealthAsync(cancellationToken);
        if (health is null)
            return new McpServerStatus(false, false, null, McpServerDefaults.Endpoint);

        var instance = await ReadInstanceAsync(cancellationToken);
        var managed = instance is not null && instance.ProcessId == health.ProcessId;
        return new McpServerStatus(true, managed, health.ProcessId, McpServerDefaults.Endpoint);
    }

    public static async Task<McpServerStatus> StartAsync(CancellationToken cancellationToken = default)
    {
        await StartLock.WaitAsync(cancellationToken);
        try
        {
            Directory.CreateDirectory(StateStore.DataDirectory);
            await using var controlLock = await AcquireControlLockAsync(cancellationToken);
            var status = await GetStatusAsync(cancellationToken);
            if (status.IsRunning)
            {
                if (!status.IsManaged)
                    throw new InvalidOperationException("Another MCP server is already using the local server address.");
                return status;
            }

            var serverAssembly = FindServerAssembly();
            var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
            var startInfo = new ProcessStartInfo("dotnet")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                WorkingDirectory = Path.GetDirectoryName(serverAssembly)!
            };
            startInfo.ArgumentList.Add(serverAssembly);
            startInfo.ArgumentList.Add("--http");
            startInfo.ArgumentList.Add("--port");
            startInfo.ArgumentList.Add(McpServerDefaults.Port.ToString(System.Globalization.CultureInfo.InvariantCulture));
            startInfo.Environment[McpServerDefaults.ControlTokenEnvironmentVariable] = token;

            using var process = new Process { StartInfo = startInfo, EnableRaisingEvents = true };
            var startupOutput = new List<string>();
            var outputLock = new object();
            void CaptureOutput(string streamName, string? line)
            {
                if (line is null)
                    return;
                lock (outputLock)
                {
                    startupOutput.Add($"{streamName}: {line}");
                    if (startupOutput.Count > 20)
                        startupOutput.RemoveAt(0);
                }
            }
            process.OutputDataReceived += (_, eventArgs) => CaptureOutput("stdout", eventArgs.Data);
            process.ErrorDataReceived += (_, eventArgs) => CaptureOutput("stderr", eventArgs.Data);
            var started = false;
            try
            {
                if (!process.Start())
                    throw new InvalidOperationException("The Todoly MCP server process could not be started.");
                started = true;
                process.BeginOutputReadLine();
                process.BeginErrorReadLine();

                await WriteInstanceAsync(new ServerInstance(process.Id, token), cancellationToken);
                for (var attempt = 0; attempt < 50; attempt++)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (process.HasExited)
                    {
                        string output;
                        lock (outputLock)
                            output = string.Join(Environment.NewLine, startupOutput);
                        throw new InvalidOperationException($"The Todoly MCP server exited during startup (exit code {process.ExitCode}). {output}");
                    }

                    var health = await GetHealthAsync(cancellationToken);
                    if (health?.ProcessId == process.Id)
                        return new McpServerStatus(true, true, process.Id, McpServerDefaults.Endpoint);
                    await Task.Delay(TimeSpan.FromMilliseconds(200), cancellationToken);
                }

                throw new TimeoutException("The Todoly MCP server did not become ready within 10 seconds.");
            }
            catch
            {
                if (started && !process.HasExited)
                {
                    process.Kill(entireProcessTree: true);
                    process.WaitForExit();
                }
                DeleteInstanceFile();
                throw;
            }
        }
        finally
        {
            StartLock.Release();
        }
    }

    public static async Task<McpServerStatus> StopAsync(CancellationToken cancellationToken = default)
    {
        Directory.CreateDirectory(StateStore.DataDirectory);
        await using var controlLock = await AcquireControlLockAsync(cancellationToken);
        var status = await GetStatusAsync(cancellationToken);
        if (!status.IsRunning)
        {
            DeleteInstanceFile();
            return status;
        }
        if (!status.IsManaged)
            throw new InvalidOperationException("This MCP server was not started by Todoly and cannot be stopped from here.");

        var instance = await ReadInstanceAsync(cancellationToken)
            ?? throw new InvalidDataException("The MCP server control information is missing.");
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(BaseUri, "control/stop"));
        request.Headers.Add(McpServerDefaults.ControlTokenHeader, instance.ControlToken);
        using var response = await HttpClient.SendAsync(request, cancellationToken);
        if (!response.IsSuccessStatusCode)
            throw new InvalidOperationException($"The MCP server refused the stop request (HTTP {(int)response.StatusCode}).");

        for (var attempt = 0; attempt < 30; attempt++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var health = await GetHealthAsync(cancellationToken);
            if (health is null || health.ProcessId != instance.ProcessId)
            {
                DeleteInstanceFile();
                return new McpServerStatus(false, false, null, McpServerDefaults.Endpoint);
            }
            await Task.Delay(TimeSpan.FromMilliseconds(100), cancellationToken);
        }

        throw new TimeoutException("The Todoly MCP server did not stop within 3 seconds.");
    }

    private static async Task<FileStream> AcquireControlLockAsync(CancellationToken cancellationToken)
    {
        var lockPath = Path.Combine(StateStore.DataDirectory, "mcp-server.lock");
        for (var attempt = 0; attempt < 100; attempt++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                return new FileStream(lockPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            }
            catch (IOException) when (attempt < 99)
            {
                await Task.Delay(TimeSpan.FromMilliseconds(50), cancellationToken);
            }
        }

        throw new TimeoutException("Another Todoly client is changing MCP server state. Try again shortly.");
    }

    private static async Task<ServerHealth?> GetHealthAsync(CancellationToken cancellationToken)
    {
        try
        {
            return await HttpClient.GetFromJsonAsync<ServerHealth>(new Uri(BaseUri, "health"), cancellationToken);
        }
        catch (HttpRequestException)
        {
            return null;
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return null;
        }
    }

    private static async Task<ServerInstance?> ReadInstanceAsync(CancellationToken cancellationToken)
    {
        if (!File.Exists(InstanceFile))
            return null;
        await using var stream = File.OpenRead(InstanceFile);
        return await JsonSerializer.DeserializeAsync<ServerInstance>(stream, JsonOptions, cancellationToken)
            ?? throw new InvalidDataException("The MCP server control information is invalid.");
    }

    private static async Task WriteInstanceAsync(ServerInstance instance, CancellationToken cancellationToken)
    {
        var temporaryFile = InstanceFile + ".tmp";
        await using (var stream = File.Create(temporaryFile))
            await JsonSerializer.SerializeAsync(stream, instance, JsonOptions, cancellationToken);
        File.Move(temporaryFile, InstanceFile, overwrite: true);
    }

    private static void DeleteInstanceFile()
    {
        if (File.Exists(InstanceFile))
            File.Delete(InstanceFile);
    }

    private static string FindServerAssembly()
    {
        var configuredPath = Environment.GetEnvironmentVariable("TODOLY_MCP_SERVER_PATH");
        if (!string.IsNullOrWhiteSpace(configuredPath))
        {
            var fullPath = Path.GetFullPath(configuredPath);
            if (File.Exists(fullPath))
                return fullPath;
            throw new FileNotFoundException("TODOLY_MCP_SERVER_PATH does not point to the MCP server DLL.", fullPath);
        }

        var roots = new[] { AppContext.BaseDirectory, Environment.CurrentDirectory }
            .Select(Path.GetFullPath)
            .Distinct(StringComparer.OrdinalIgnoreCase);
        foreach (var root in roots)
        {
            for (var directory = new DirectoryInfo(root); directory is not null; directory = directory.Parent)
            {
                var besideApplication = Path.Combine(directory.FullName, "Todoly.McpServer.dll");
                if (File.Exists(besideApplication))
                    return besideApplication;

                var adjacent = Path.Combine(directory.FullName, "todoly-mcp", "Todoly.McpServer.dll");
                if (File.Exists(adjacent))
                    return adjacent;

                foreach (var configuration in new[] { "Debug", "Release" })
                {
                    var developmentBuild = Path.Combine(directory.FullName, "Todoly.McpServer", "bin", configuration,
                        "net11.0", "Todoly.McpServer.dll");
                    if (File.Exists(developmentBuild))
                        return developmentBuild;
                }
            }
        }

        throw new FileNotFoundException("The standalone Todoly MCP server was not found. Set TODOLY_MCP_SERVER_PATH to Todoly.McpServer.dll.");
    }

    private sealed record ServerInstance(int ProcessId, string ControlToken);
    private sealed record ServerHealth(string Service, int ProcessId);
}
