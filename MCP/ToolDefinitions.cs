using Newtonsoft.Json.Linq;

namespace MCP;

internal static class ToolDefinitions {
    public static JArray Build() {
        return new JArray {
            Tool("help",
                "Return connection, config, workflow and safety notes for this server.",
                new JObject()),

            Tool("editor_state",
                "Read editor, level, playback and camera state. Check this first; editing tools fail when no editor scene is open.",
                new JObject()),

            Tool("batch",
                "Run several tools in one call, in order. Each call reports its own success/error. Use this for multi-step edits.",
                new JObject {
                    ["calls"] = Arr("Calls to run in order.", new JObject {
                        ["type"] = "object",
                        ["properties"] = new JObject {
                            ["tool"] = Str("Tool name."),
                            ["arguments"] = FreeObj("Arguments for that tool.")
                        },
                        ["required"] = new JArray("tool")
                    })
                },
                "calls"),

            Tool("get_level",
                "Return the current level as an .adofai JSON string (settings, actions, decorations).",
                new JObject()),

            Tool("get_floors",
                "List tiles in order: id, raw angle in degrees used to reach the tile (999 = midspin, -999 = S-spin), flags, and event indices on that tile.",
                new JObject()),

            Tool("get_events",
                "List action events and decorations with list index, floor, type and full data. Use the index with update_event/remove_event.",
                new JObject()),

            Tool("get_event_types",
                "List every level event type name, split into actions and decorations.",
                new JObject()),

            Tool("get_event_info",
                "Describe one event type: every property, its type and default value. Read this before add_event/update_event.",
                new JObject { ["type"] = Str("Event type name, for example SetSpeed or AddDecoration.") },
                "type"),

            Tool("add_floor",
                "Insert tiles after a tile and rebuild the path. angle is degrees (0 straight, 45, 90, 180...; 999 midspin). Defaults to after the selected tile.",
                new JObject {
                    ["after"] = Int("Tile id to insert after. Default: selected tile or last tile."),
                    ["angle"] = Num("Turn angle in degrees for the new tile. Default 0."),
                    ["count"] = Int("How many tiles to insert. Default 1.")
                }),

            Tool("remove_floor",
                "Delete tiles and their events; later floor references are renumbered. Tile 0 cannot be removed.",
                new JObject {
                    ["index"] = Int("Tile id to delete."),
                    ["count"] = Int("How many consecutive tiles to delete. Default 1.")
                },
                "index"),

            Tool("set_floor",
                "Set the turn angle used to reach a tile (index >= 1).",
                new JObject {
                    ["index"] = Int("Tile id (1 or greater)."),
                    ["angle"] = Num("Turn angle in degrees.")
                },
                "index", "angle"),

            Tool("set_angles",
                "Replace all raw angleData values at once. Length must be tileCount - 1.",
                new JObject { ["angles"] = Arr("Raw angles in degrees, one per tile after tile 0.", Num("Angle.")) },
                "angles"),

            Tool("select_floor",
                "Select one tile or an inclusive range, optionally moving the editor camera.",
                new JObject {
                    ["index"] = Int("Start tile id."),
                    ["to"] = Int("End tile id for a range selection."),
                    ["jump"] = Bool("Move the editor camera to the selection. Default true.")
                },
                "index"),

            Tool("add_event",
                "Add an action event or decoration using .adofai field names. Defaults to the selected tile.",
                new JObject {
                    ["type"] = Str("Event type name."),
                    ["floor"] = Int("Tile id. Default: selected tile."),
                    ["props"] = FreeObj("Event fields, same names as in .adofai JSON.")
                },
                "type"),

            Tool("update_event",
                "Merge fields into an existing event or decoration and re-apply it.",
                new JObject {
                    ["kind"] = Enum("action or decoration. Default action.", "action", "decoration"),
                    ["index"] = Int("List index from get_events."),
                    ["props"] = FreeObj("Fields to merge."),
                    ["floor"] = Int("Optional new tile id.")
                },
                "index", "props"),

            Tool("remove_event",
                "Remove an action event or decoration by list index.",
                new JObject {
                    ["kind"] = Enum("action or decoration. Default action.", "action", "decoration"),
                    ["index"] = Int("List index from get_events.")
                },
                "index"),

            Tool("set_settings",
                "Merge and apply level settings: song, artist, author, bpm, offset, pitch, volume, track, background, camera, misc.",
                new JObject { ["settings"] = FreeObj("Settings fields, same names as in .adofai JSON.") },
                "settings"),

            Tool("set_level_json",
                "Replace the whole level in memory from .adofai JSON. No file is written.",
                new JObject { ["json"] = Str("Complete .adofai level JSON.") },
                "json"),

            Tool("undo", "Undo the last edit.", new JObject()),
            Tool("redo", "Redo the last undone edit.", new JObject()),

            Tool("play",
                "Start preview playback from a tile (default: current selection).",
                new JObject {
                    ["from"] = Int("Tile id to start from."),
                    ["speed"] = Num("Playback speed multiplier. Default 1.")
                }),

            Tool("stop", "Leave preview playback and return to edit mode.", new JObject()),

            Tool("save_level",
                "Save the level to the current path or to path.",
                new JObject { ["path"] = Str("Optional .adofai path.") }),

            Tool("load_level",
                "Open an .adofai file, replacing the current level.",
                new JObject { ["path"] = Str("Path to .adofai.") },
                "path"),

            Tool("new_level",
                "Create and open a fresh empty level at path. Refuses to overwrite unless force is true.",
                new JObject {
                    ["path"] = Str("Path for the new .adofai."),
                    ["force"] = Bool("Overwrite an existing file. Default false.")
                },
                "path"),

            Tool("set_camera",
                "Move the editor camera and optionally change zoom.",
                new JObject {
                    ["x"] = Num("World X."),
                    ["y"] = Num("World Y."),
                    ["zoom"] = Num("Orthographic size (smaller = closer).")
                }),

            Tool("screenshot",
                "Render the game camera and return a PNG image of the editor or playback view. Use tile to frame a specific tile first.",
                new JObject {
                    ["width"] = Int("Image width in pixels. Default from config, max 1920."),
                    ["tile"] = Int("Optional tile id to center the camera on before capturing.")
                }),

            Tool("invoke",
                "Escape hatch: call any game method or get/set a field or property via reflection. Runs on the main thread.",
                new JObject {
                    ["type"] = Str("Type name, for example scnEditor or ADOFAI.LevelData."),
                    ["member"] = Str("Method, property or field name."),
                    ["target"] = Str("Optional instance: a root (editor, game, conductor, controller, levelData, camera, selectedFloor, song, instance) or a dot path such as controller.camy."),
                    ["args"] = Arr("Method arguments.", new JObject { ["description"] = "Any JSON value." }),
                    ["value"] = new JObject { ["description"] = "Value to set when member is a field/property." }
                },
                "type", "member"),

            Tool("list_members",
                "List members of a game type for use with invoke.",
                new JObject {
                    ["type"] = Str("Type name, for example scnEditor."),
                    ["filter"] = Str("Optional substring filter on member names.")
                },
                "type"),

            Tool("find_types",
                "Search loaded game and Unity types by substring. Use this to discover type names for invoke/list_members.",
                new JObject {
                    ["query"] = Str("Substring of the type name, for example scnEditor or LevelEvent."),
                    ["limit"] = Int("Maximum results. Default 50, max 200.")
                },
                "query")
        };
    }

    private static JObject Tool(string name, string description, JObject properties, params string[] required) {
        var schema = new JObject {
            ["type"] = "object",
            ["properties"] = properties
        };
        if(required.Length > 0) {
            schema["required"] = new JArray(required);
        }

        return new JObject {
            ["name"] = name,
            ["description"] = description,
            ["inputSchema"] = schema
        };
    }

    private static JObject Str(string description) => new() { ["type"] = "string", ["description"] = description };
    private static JObject Int(string description) => new() { ["type"] = "integer", ["description"] = description };
    private static JObject Num(string description) => new() { ["type"] = "number", ["description"] = description };
    private static JObject Bool(string description) => new() { ["type"] = "boolean", ["description"] = description };

    private static JObject Enum(string description, params string[] values) => new() {
        ["type"] = "string",
        ["description"] = description,
        ["enum"] = new JArray(values)
    };

    private static JObject Arr(string description, JObject items) => new() {
        ["type"] = "array",
        ["description"] = description,
        ["items"] = items
    };

    private static JObject FreeObj(string description) => new() {
        ["type"] = "object",
        ["description"] = description,
        ["additionalProperties"] = true
    };
}
