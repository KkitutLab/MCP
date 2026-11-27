using Newtonsoft.Json.Linq;

namespace MCP;

internal static class ToolCatalog {
    public static readonly JArray Definitions = ToolDefinitions.Build();

    private static readonly Dictionary<string, Func<JObject, ToolResult>> Handlers = new() {
        ["help"] = _ => ToolResult.Text(McpProtocol.HelpText),
        ["editor_state"] = _ => EditorTools.State(),
        ["batch"] = args => EditorTools.Batch(args),
        ["get_level"] = _ => EditorTools.GetLevel(),
        ["get_floors"] = _ => EditorTools.GetFloors(),
        ["get_events"] = _ => EditorTools.GetEvents(),
        ["get_event_types"] = _ => EditorTools.GetEventTypes(),
        ["get_event_info"] = args => EditorTools.GetEventInfo(args),
        ["add_floor"] = args => EditorTools.AddFloor(args),
        ["remove_floor"] = args => EditorTools.RemoveFloor(args),
        ["set_floor"] = args => EditorTools.SetFloor(args),
        ["set_angles"] = args => EditorTools.SetAngles(args),
        ["select_floor"] = args => EditorTools.SelectFloor(args),
        ["add_event"] = args => EditorTools.AddEvent(args),
        ["update_event"] = args => EditorTools.UpdateEvent(args),
        ["remove_event"] = args => EditorTools.RemoveEvent(args),
        ["set_settings"] = args => EditorTools.SetSettings(args),
        ["set_level_json"] = args => EditorTools.SetLevelJson(args),
        ["undo"] = _ => EditorTools.Undo(),
        ["redo"] = _ => EditorTools.Redo(),
        ["play"] = args => EditorTools.Play(args),
        ["stop"] = _ => EditorTools.Stop(),
        ["save_level"] = args => EditorTools.SaveLevel(args),
        ["load_level"] = args => EditorTools.LoadLevel(args),
        ["new_level"] = args => EditorTools.NewLevel(args),
        ["set_camera"] = args => EditorTools.SetCamera(args),
        ["screenshot"] = args => EditorTools.Screenshot(args),
        ["invoke"] = args => EditorTools.Invoke(args),
        ["list_members"] = args => EditorTools.ListMembers(args),
        ["find_types"] = args => EditorTools.FindTypes(args)
    };

    public static ToolResult Call(string name, JObject arguments) {
        if(!Handlers.TryGetValue(name, out var handler)) {
            throw new ToolException("unknown tool: " + name);
        }
        return handler(arguments);
    }

    public static void SelfCheck() {
        var defined = new HashSet<string>(StringComparer.Ordinal);
        foreach(var definition in Definitions.OfType<JObject>()) {
            var name = definition["name"]?.ToString();
            if(string.IsNullOrEmpty(name)) {
                Log.Error("[MCP] tool definition without a name");
                continue;
            }

            defined.Add(name);
            if(!Handlers.ContainsKey(name)) {
                Log.Error($"[MCP] tool definition without handler: {name}");
            }
        }

        foreach(var name in Handlers.Keys) {
            if(!defined.Contains(name)) {
                Log.Error($"[MCP] tool handler without definition: {name}");
            }
        }
    }
}
