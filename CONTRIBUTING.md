# Contribution Guidelines for Todoly

## Writing new backend

Todoly is offline-first: the local SQLite database is always the source of truth, and sync is
optional. Any server implementing the open **Todoly Sync Protocol v1** can be used by entering
only its URL, username, and password in the app. The full wire contract, reference architecture,
conflict rules, storage schema, security requirements, and conformance checklist for building your
own backend (in any language) are in [docs/SYNC_PROTOCOL.md](docs/SYNC_PROTOCOL.md).

## Building

.NET SDK 11 or later is required to build this project.
The desktop app and bundled MCP server use the framework-dependent .NET 11 and
ASP.NET Core 11 runtimes; the Windows installer installs them if needed.
For Android: Android SDK 37 or higher is required.

Linux desktop packages can be created with the native distro packaging tools.
See [Linux packaging](packaging/linux/README.md) for supported runtime identifiers
and commands.

## AI Instructions

Everyone is free to use AI agents to contribute to this project as long as you provide value to this project and doesn't arise security vulnerabilities or malicious intents.

## No Proprietary Code/SDK/Blobs

YOU MUST NOT CONTRIBUTE ANY NON OSS CODE OR BLOBS TO THIS PROJECT.

## Additional: For Android

Make sure this app runs without Google Mobile Services and/or Huawei Mobile Services.

## Usability

This application should be usable in all UN member states including China where internet usage is regulated.
