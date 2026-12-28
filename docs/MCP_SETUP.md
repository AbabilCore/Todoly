# Todoly MCP setup

Todoly exposes the same local tasks and lists through two MCP transports:

- **stdio**: the MCP client starts `Todoly.McpServer` as a child process. Usually the simplest choice for a single client.
- **Streamable HTTP**: the client connects to `http://127.0.0.1:47821/mcp`. Use this when you want several harnesses to share one server process, or when controlling the server from Todoly Desktop or the TUI.

The MCP server is a separate executable from `Todoly.Cli`; it can be used without starting the TUI. Building or publishing Todoly CLI or Desktop automatically bundles the server and its dependencies under `todoly-mcp` beside the app, and the in-app MCP controls use that bundle. Both transports use the shared Todoly database. If you set `TODOLY_DATA_DIRECTORY`, set it to the same directory for Todoly Desktop, the CLI, and the MCP server.

## Build the server

From the repository root, build the standalone server:

```powershell
dotnet build .\Todoly.McpServer\Todoly.McpServer.csproj
```

For a Debug build, its DLL is:

```text
<repository>\Todoly.McpServer\bin\Debug\net11.0\Todoly.McpServer.dll
```

Replace `<repository>` in the standalone build example below with the absolute path to your checkout. For normal use, build or publish Todoly CLI or Desktop: both app outputs automatically bundle the MCP server and all its dependencies under `todoly-mcp`. No separate server download is needed, and the in-app MCP controls launch that bundled server. For an MCP harness using stdio, set its command to `dotnet` and its argument to `<Todoly app folder>\\todoly-mcp\\Todoly.McpServer.dll`. The `dotnet` runtime must be installed on the machine that runs the server.

## Visual Studio Code and GitHub Copilot

Create or edit `.vscode\mcp.json` in your workspace. Choose **one** transport configuration below.

### stdio

```json
{
  "servers": {
    "todoly": {
      "type": "stdio",
      "command": "dotnet",
      "args": [
        "C:\\path\\to\\Todoly\\todoly-mcp\\Todoly.McpServer.dll"
      ]
    }
  }
}
```

### Streamable HTTP

Start the HTTP server first (see [Start the managed HTTP server](#start-the-managed-http-server)), then configure:

```json
{
  "servers": {
    "todoly": {
      "type": "http",
      "url": "http://127.0.0.1:47821/mcp"
    }
  }
}
```

Save the file, then use VS Code's **MCP: List Servers** command to start or inspect the connection. Approve the server if VS Code asks. In Copilot Chat, ask it to use the Todoly tools, for example: “Use Todoly to list my task lists.”

## Claude Code

Run one of these commands in a terminal. The stdio command registers a process Claude Code launches; the HTTP command registers the already-running local endpoint.

```powershell
# stdio (use the bundled server from your CLI or Desktop app folder)
claude mcp add --transport stdio todoly -- dotnet "C:\path\to\Todoly\todoly-mcp\Todoly.McpServer.dll"

# Streamable HTTP (start the server first)
claude mcp add --transport http todoly http://127.0.0.1:47821/mcp
```

Use `claude mcp list` to verify the server is registered. Remove it with `claude mcp remove todoly`.

## Claude Desktop

Open Claude Desktop's developer settings and choose **Edit Config** (or open `%APPDATA%\Claude\claude_desktop_config.json`). Add a `todoly` entry under `mcpServers`; keep any other existing server entries. Claude Desktop launches this stdio process when it connects:

```json
{
  "mcpServers": {
    "todoly": {
      "command": "dotnet",
      "args": [
        "C:\\path\\to\\Todoly\\todoly-mcp\\Todoly.McpServer.dll"
      ]
    }
  }
}
```

Save the file and restart Claude Desktop. The local stdio server is started and stopped by Claude Desktop as needed.

## Cursor

Create or edit `.cursor\mcp.json` in your workspace. Use the stdio entry for a client-managed process:

```json
{
  "mcpServers": {
    "todoly": {
      "command": "dotnet",
      "args": [
        "C:\\path\\to\\Todoly\\todoly-mcp\\Todoly.McpServer.dll"
      ]
    }
  }
}
```

For Streamable HTTP, start the server first and use this entry instead:

```json
{
  "mcpServers": {
    "todoly": {
      "url": "http://127.0.0.1:47821/mcp"
    }
  }
}
```

Open Cursor's MCP settings and confirm Todoly is enabled and its tools are listed. Restart or reload the MCP server after changing the configuration.

## Other MCP clients

For other harnesses, use the server's standard transport settings:

- **stdio**: command `dotnet`; one argument, the absolute path to `todoly-mcp\\Todoly.McpServer.dll` inside the CLI or Desktop app folder.
- **Streamable HTTP**: URL `http://127.0.0.1:47821/mcp`; start the HTTP server before connecting.

A minimal stdio config generally has a command plus an argument array. A minimal HTTP config generally has a URL and identifies the transport as HTTP/Streamable HTTP. Follow the harness's MCP configuration documentation for its exact field names and config location.

## Start the managed HTTP server

You can start or stop this shared endpoint in Todoly Desktop Settings or the TUI's **Manage MCP server** menu. From a terminal, use the non-interactive CLI command:

```powershell
dotnet run --project .\Todoly.Cli\Todoly.Cli.csproj -- mcp start
dotnet run --project .\Todoly.Cli\Todoly.Cli.csproj -- mcp status
dotnet run --project .\Todoly.Cli\Todoly.Cli.csproj -- mcp stop
```

Alternatively, run the server directly in a terminal and keep that process open:

```powershell
dotnet run --project .\Todoly.McpServer\Todoly.McpServer.csproj -- --http
```

The managed server binds to loopback only (`127.0.0.1`) on port `47821`. The endpoint is `http://127.0.0.1:47821/mcp`; the health check is `http://127.0.0.1:47821/health`.

> Opening `/mcp` in a browser sends a GET request and returns **HTTP 405**. This is expected: the MCP Streamable HTTP endpoint accepts protocol requests over POST. Configure the URL in an MCP client instead; open `/health` in a browser to check server availability.

The managed server uses a local control token so Todoly can safely stop the process it started. Independently launched HTTP servers are not controllable from the Desktop/TUI controls; stop those from the terminal that launched them.

## Verify the connection

1. In the harness, check that the Todoly server is connected and that its tools are available.
2. Ask the harness to call `list_lists` or `list_tasks` to verify read access.
3. To verify writes, ask it to add a clearly named test task and then list/search for that task. This creates a real task in your shared Todoly database; delete it with `delete_task` when finished.

Todoly exposes these tools:

| Tool | Purpose |
| --- | --- |
| `list_lists` | List task lists and task counts. |
| `list_tasks` | List or search tasks; can include completed tasks. |
| `add_task` | Add a task, optionally with list, notes, due date, importance, My Day, and priority. |
| `update_task` | Change task fields. |
| `complete_task` | Complete or reopen a task. |
| `delete_task` | Permanently delete a task. |
| `create_list` | Create a list. |
| `delete_list` | Delete a list and all its tasks (except the final remaining list). |

Review tool calls before approving them. In particular, `delete_task` and `delete_list` make permanent changes.

## Troubleshooting

- **Server is missing or won't start**: confirm `dotnet` is installed and the DLL path is absolute and exists. Check the harness's MCP server logs for startup errors.
- **HTTP 405 in a browser**: expected for GET `/mcp`; configure the MCP URL in the harness, which sends protocol requests using POST.
- **HTTP 404 at `/mcp`**: update/rebuild the server to the current version and confirm the configured URL ends in `/mcp` (not `/`).
- **HTTP server won't start**: another process may already be using port `47821`. Check `http://127.0.0.1:47821/health`; use the running server if it is Todoly, or stop the conflicting process before starting another.
- **Tasks differ between Desktop, CLI, and MCP**: compare the data directory used by each process. If `TODOLY_DATA_DIRECTORY` is set, all three must use the same value.
- **Tools do not appear**: reconnect or restart the harness after saving its MCP configuration, then inspect the harness's server logs and tool list.
