# Todoly

This application is a **mostly** vibe coded clone of [Microsoft Todo](https://support.microsoft.com/en-us/planner/to-do-to-planner#:~:text=Microsoft%20To%20Do%20apps%20will%20retire%20on%20June%2030%2C%202027.%20This%20includes%20To%20Do%20on%20the%20web%2C%20Windows%2C%20Mac%2C%20iOS%2C%20and%20Android%2C%20for%20both%20work%20or%20school%20accounts%20and%20personal%20Microsoft%20accounts.) built using Avalonia on .NET .

Following the sunset of Microsoft Todo, I built this due to no known cross-platform alternative that is as lightweight as Microsoft Todo. That being said I will maintain this app for my personal use and the community through hand coding or more vibecoding.

Feel free to send PRs to make this app better.

Both Human and AI assisted PRs are welcome!

## Desktop TUI and standalone MCP server

`Todoly.Cli` is a pure .NET terminal app (no Avalonia dependency). Run it without arguments for the interactive UI, including My Day, Important, Planned, and All Tasks views, search, task editing, and list browsing. It also supports non-interactive CLI commands for scripts and terminals:

```powershell
dotnet run --project Todoly.Cli/Todoly.Cli.csproj
# Direct commands (add --json for machine-readable output)
dotnet run --project Todoly.Cli/Todoly.Cli.csproj -- tasks --view my-day
dotnet run --project Todoly.Cli/Todoly.Cli.csproj -- add "Buy groceries" --my-day --important --priority high
dotnet run --project Todoly.Cli/Todoly.Cli.csproj -- complete TASK_ID
dotnet run --project Todoly.Cli/Todoly.Cli.csproj -- help
```

The standalone `Todoly.McpServer` project is separate from the TUI and can run on its own. It supports stdio (the MCP client launches `Todoly.McpServer.dll`) and local Streamable HTTP (`http://127.0.0.1:47821/mcp`). The Desktop Settings page, TUI, and CLI can all start and stop the managed HTTP server. See [MCP setup for VS Code/Copilot, Claude Code/Desktop, Cursor, and other harnesses](docs/MCP_SETUP.md) for configuration examples and troubleshooting.

```powershell
dotnet run --project Todoly.McpServer/Todoly.McpServer.csproj
# Or run the managed local HTTP server directly
dotnet run --project Todoly.McpServer/Todoly.McpServer.csproj -- --http
```

The MCP server exposes task/list read, search, create, update, completion, and deletion tools. Every CLI and Desktop build/publish bundles the server and its dependencies in a `todoly-mcp` subfolder beside the app. The TUI, GUI, and CLI MCP controls launch this bundled copy automatically; users do not need to download or install the server separately. The separately buildable `Todoly.McpServer` project is available for harnesses that launch an independent stdio server.

The desktop app, TUI, and MCP server share the same local SQLite database. The TUI shows its resolved database path in the header, and the desktop Settings page shows the same path. Set `TODOLY_DATA_DIRECTORY` consistently for all processes to use a separate profile. When the desktop app is already open, task and list changes made by the TUI appear when the desktop window is activated again.

## Self-hosted sync backend

Todoly is offline-first: the local SQLite database is always the source of truth, and sync is
optional. Any server implementing the open **Todoly Sync Protocol v1** can be used by entering
only its URL, username, and password in the app. The full wire contract, reference architecture,
conflict rules, storage schema, security requirements, and conformance checklist for building your
own backend (in any language) are in [docs/SYNC_PROTOCOL.md](docs/SYNC_PROTOCOL.md).
