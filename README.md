# MCP

> **M**ake **C**omputer **P**lay ADOFAI.
>
> A real MCP server for the ADOFAI level editor.
>
> Yes, the "AI Slop" thing is a bit. This one actually works.
>
> hahahahahahahahaha lets AI Slop hahahahahahahahaha

No GUI. One config file. The AI gets the editor, the level, the events and the camera.

---

## First, the important part

"AI Slop" is the joke name for the workflow, not a description of the code.
Under the troll branding this is a normal, tested MelonLoader mod:

- A local MCP server over HTTP (JSON-RPC 2.0, Streamable HTTP).
- The mod never calls an AI and stores no API keys. It only listens; T3 Code, OpenCode, Claude Code or any MCP client connects from outside.
- Every game call is queued and executed on Unity's main thread.
- Editor tools for tiles, events, decorations, settings, history, files, playback and screenshots.
- A tested protocol layer and a tested main-thread queue.
- No UI, no popups, no workshop upload, no telemetry.

The point is to let an AI build and inspect a level in a loop:
read the level, edit it, take a screenshot, play it, save it, repeat.

If you only want the joke, skip to [Slop Mode](#slop-mode).
If you want to use it, keep reading.

---

## What it does

While the game is running, the mod hosts an MCP endpoint at `http://127.0.0.1:8765/mcp`.

An AI client can:

- Read the level as raw `.adofai` JSON.
- List tiles with angles, timing and attached events.
- Add/remove tiles, change angles, replace the whole path.
- Add/update/remove action events and decorations.
- Read and write every level setting (song, BPM, offset, colors, background, camera...).
- Undo/redo, save, load and create levels.
- Move the editor camera and take PNG screenshots.
- Fall back to reflection for anything without a dedicated tool.

The editor stays open the whole time. Edits apply immediately, and undo entries are still created.

---

## Requirements

- *A Dance of Fire and Ice* with [MelonLoader](https://melonwiki.xyz/).
- .NET SDK only if you build from source (tests target `net10.0`).

---

## Install

1. Build the mod.
2. Copy `MCP.dll` into the game's `Mods` folder.
3. Launch the game.
4. The MelonLoader console should print `[MCP] listening on http://127.0.0.1:8765/mcp`.

Build:

```bash
dotnet build -c Release
```

Set `GamePath` in `Directory.Build.props` to your game folder. The build copies the DLL into `Mods` automatically.

---

## Config

All settings live in `UserData/MelonPreferences.cfg`. There is no in-game UI and no separate settings file.

```toml
[MCP]
Host = "127.0.0.1"
Port = 8765
Token = ""
RequestTimeoutSeconds = 60
ScreenshotWidth = 960
MaxBatchCalls = 100
LogRequests = false
```

| Key | Meaning |
|---|---|
| `Host` | Bind address. Keep `127.0.0.1` for local use. |
| `Port` | HTTP port. Default `8765`. |
| `Token` | Optional bearer token. Required for a non-loopback host. |
| `RequestTimeoutSeconds` | How long a tool call waits for the game thread (10–600). |
| `ScreenshotWidth` | Default screenshot width in pixels (64–1920). Per-call override exists. |
| `MaxBatchCalls` | Maximum tool calls in one `batch` (1–1000). |
| `LogRequests` | Log every successful tool call to the console. Failures are always logged. |

Restart the game after editing the config.

**Security**: `invoke` can execute game code, and `load_level`/`new_level` touch files. Keep the server on loopback. If you change `Host`, set a `Token`; without one the mod refuses the public bind and falls back to `127.0.0.1`.

---

## How it connects

There is no AI inside the mod and no outbound connection.

The mod is a server that lives inside the running game:

```
T3 Code / OpenCode / Claude Code / any MCP client
              |
              |  HTTP + JSON-RPC 2.0
              v
     http://127.0.0.1:8765/mcp
              |
              v
        ADOFAI + scnEditor
```

Start the game first. The endpoint exists only while the game is running.
The client connects to it; the mod never connects to the client.

---

## Connect an AI

**Claude Code**

```bash
claude mcp add --transport http adofai http://127.0.0.1:8765/mcp
```

With a token:

```bash
claude mcp add --transport http adofai http://127.0.0.1:8765/mcp \
  --header "Authorization: Bearer YOUR_TOKEN"
```

**OpenCode** (`opencode.json`)

```json
{
  "mcp": {
    "adofai": {
      "type": "remote",
      "url": "http://127.0.0.1:8765/mcp",
      "enabled": true,
      "headers": {
        "Authorization": "Bearer YOUR_TOKEN"
      }
    }
  }
}
```

**T3 Code**

Add a remote HTTP MCP server in the app's MCP settings with the same URL and optional bearer header. The exact menu label depends on the T3 Code version.

**Generic client**

```json
{
  "mcpServers": {
    "adofai": {
      "type": "http",
      "url": "http://127.0.0.1:8765/mcp",
      "headers": {
        "Authorization": "Bearer YOUR_TOKEN"
      }
    }
  }
}
```

Omit the `headers` block when `Token` is empty.

The server implements `initialize`, `tools/list`, `tools/call` and `ping`. It answers with JSON by default and with SSE when the client asks only for `text/event-stream`.
The MCP `initialize` response includes workflow instructions, so a connected agent can discover the editor rules without reading this file.

The mod also works outside the editor: `editor_state` reports `editorOpen: false` and editing tools return a clear error instead of crashing.

---

## Tools

30 tools.

**Read**

`editor_state` `get_level` `get_floors` `get_events` `get_event_types` `get_event_info`

**Edit**

`add_floor` `remove_floor` `set_floor` `set_angles` `select_floor`
`add_event` `update_event` `remove_event` `set_settings` `set_level_json`

**History / playback**

`undo` `redo` `play` `stop`

**Files**

`save_level` `load_level` `new_level`

**View**

`set_camera` `screenshot`

**Power tools**

`invoke` `list_members` `find_types`

**Meta**

`batch` `help`

### Editing rules

- `help` returns connection, config and workflow notes; call it if the client hides server instructions.
- Angles are degrees. `0` = straight, `90` = 90-degree turn, `999` = midspin, `-999` = S-spin.
- Tile 0 has no angle. `set_floor` requires index >= 1.
- `add_floor` inserts after a tile; `remove_floor` deletes a tile. Both shift event floors and tile references (`startTile`, `endTile`) to match.
- `get_floors` reports the raw angle used to reach each tile, plus `entryTime` and effective `speed`.
- `get_events` returns list indices. Re-read after adding/removing events.
- `add_event`/`update_event` use the same field names as `.adofai` JSON. `get_event_info` lists the valid fields and defaults.
- Colors are hex strings without `#`, matching `.adofai` (for example `ffffff` or `ff000080`).
- `set_level_json` changes the live level in memory only. `save_level` writes to disk.
- `screenshot` renders the game camera to a PNG. `tile` frames a specific tile first.
- `play` starts preview playback from a tile. You can `screenshot` while it runs.
- `batch` runs several tools in order and reports each result.
- `find_types` → `list_members` → `invoke` reaches anything the dedicated tools do not cover.
- `invoke` targets can be roots (`editor`, `game`, `controller`, `camera`, `selectedFloor`, `song`) or dot paths such as `controller.camy`.

---

## Typical AI workflow

1. `editor_state` — is the editor open, what level is loaded?
2. `get_level` / `get_floors` / `get_events` — understand the current state.
3. `add_floor`, `add_event`, `set_settings`, ... — edit.
4. `screenshot` — verify the view.
5. `play` → `screenshot` — verify in gameplay.
6. `save_level` — write the result.
7. `undo` if the AI has produced a crime scene.

Use `batch` when a step needs many calls. Use `get_event_info` before guessing event fields. Use `screenshot` instead of assuming the edit looks right.

---

## Tests

The test project runs without the game or Unity assemblies. Pure sources are linked directly, like a sane person would.

```bash
./test.sh
```

Coverage includes:

- MCP JSON-RPC: initialize, tools/list, tools/call, ping, notifications, errors, batches, IDs.
- Main-thread queue: ordering, timeout cancellation, exception propagation, drain limits.
- Tool schemas: exact 30-tool set, unique snake_case names, required fields, array item schemas, enums, descriptions.
- Floor math: insert/remove shifts, tile reference boundaries, inverse operations.
- Config clamping and tool result formatting.

Current suite: 79 tests.

---

## Project layout

```
MCP/            mod source (netstandard2.1)
MCP.Tests/      xUnit tests (net10.0, no game DLLs)
AGENTS.md       short guide for coding agents
Directory.Build.props
MCP.sln
test.sh
LICENCE.md
```

The mod uses four small layers:

- `McpServer` — HTTP transport, auth, CORS, request framing.
- `McpProtocol` — JSON-RPC methods, batches, errors (pure, tested).
- `GameThread` — request queue drained from `OnUpdate` (pure, tested).
- `EditorTools` — the actual `scnEditor` integration.

---

## License

GPLv3. See `LICENCE.md`.

This mod claims no rights to the game and ships no game assets.
Back up your levels. Reflection is not a sandbox, and `undo` has limits.

---

## Slop Mode

Okay. Now the bit.

This is the part where you point an AI at a rhythm-game editor and say "make it good".
It will confidently add a 720-degree spin at BPM 400, call it "musical", and save over your file.

That is Slop Mode. It is not a bug. It is a lifestyle.

```
AI: adds 300 tiles
AI: "the level now has a clear difficulty curve"
AI: takes screenshot
AI: screenshot is a pile of overlapping squares
AI: "looks great"
```

hahahahahahahahaha lets AI Slop hahahahahahahahaha

Use it for prototypes, joke levels, mass edits, tedious JSON surgery, or letting an agent do the boring 90% while you fix the last 10%.
Do not let it near a level you love without a backup. The AI does not respect `undo`. For real.

<p align="center">
  <img alt="AI Slop" src="https://img.shields.io/badge/AI-Slop-ff69b4">
  <img alt="No GUI" src="https://img.shields.io/badge/GUI-none-black">
  <img alt="Tests" src="https://img.shields.io/badge/tests-79-brightgreen">
</p>
