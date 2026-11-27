# AGENTS.md

This repository is a MelonLoader mod for *A Dance of Fire and Ice* that exposes the level editor (`scnEditor`) through an MCP server.

## Key fact

The mod does **not** call an AI and does **not** open an outbound connection.
It only runs an HTTP server inside the game. An external MCP client (T3 Code, OpenCode, Claude Code, etc.) connects to it.

```
external MCP client -> http://HOST:PORT/mcp -> ADOFAI -> scnEditor
```

The endpoint exists only while the game is running.

## Build

```bash
dotnet build -c Release
```

`Directory.Build.props` sets `GamePath`. The build copies `MCP.dll` into `<GamePath>/Mods`.

## Test

```bash
./test.sh
```

Tests run on plain .NET without game DLLs. The test project links the pure sources (`McpProtocol`, `GameThread`, `ToolDefinitions`, `FloorMath`, `Config`, `ToolResult`, `Info`).

## Run

1. Launch the game with MelonLoader.
2. Console prints `[MCP] listening on ...`.
3. Connect a client to `http://127.0.0.1:8765/mcp`.

Config is `UserData/MelonPreferences.cfg`, section `[MCP]`:
`Host`, `Port`, `Token`, `RequestTimeoutSeconds`, `ScreenshotWidth`, `MaxBatchCalls`, `LogRequests`.

Restart the game after changing config. Non-loopback `Host` requires `Token`.

## Connect

Claude Code:

```bash
claude mcp add --transport http adofai http://127.0.0.1:8765/mcp
```

OpenCode (`opencode.json`):

```json
{
  "mcp": {
    "adofai": {
      "type": "remote",
      "url": "http://127.0.0.1:8765/mcp",
      "enabled": true
    }
  }
}
```

T3 Code: add a remote HTTP MCP server with the same URL in its MCP settings.

With a token, send `Authorization: Bearer <token>`.

## Tool contract

Call `help` if the client does not show server instructions. Otherwise call `editor_state` first. Every editing tool fails cleanly when no editor is open.

Core rules:

- Angles are degrees. `0` straight, `90` turn, `999` midspin, `-999` S-spin.
- Tile 0 has no angle; `set_floor` needs index >= 1.
- `get_floors` returns raw angles, `entryTime`, `speed` and event indices per tile.
- `add_floor` / `remove_floor` shift event floors and `startTile`/`endTile` references.
- `get_events` indices are list positions; re-read after add/remove.
- `add_event` / `update_event` use `.adofai` field names; `get_event_info` lists them.
- Colors are hex strings without `#` (`ffffff`, `ff000080`).
- `set_level_json` is memory only. `save_level` writes files.
- `screenshot` renders the game camera to PNG; `tile` frames a tile first.
- `play` starts preview from a tile; `screenshot` works while it runs.
- `batch` runs tools in order with per-call results.
- `find_types` -> `list_members` -> `invoke` is the reflection escape hatch.

## Code layout

- `MCP/McpServer.cs` - HTTP transport, auth, framing.
- `MCP/McpProtocol.cs` - JSON-RPC, batches, errors (pure).
- `MCP/GameThread.cs` - main-thread request queue (pure).
- `MCP/EditorTools.cs` - `scnEditor` integration and reflection.
- `MCP/ToolDefinitions.cs` - tool schemas (pure).
- `MCP/FloorMath.cs` - floor/reference shifting math (pure).
- `MCP/Core.cs` - MelonLoader entry, config registration.

## Safety

- Keep `Host` on loopback. `invoke` executes arbitrary game code.
- `load_level` and `new_level` replace the open level; save first.
- `new_level` refuses to overwrite without `force: true`.
- Backups are cheaper than AI-generated regret.
