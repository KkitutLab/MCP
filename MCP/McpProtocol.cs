using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace MCP;

internal static class McpProtocol {
    public const string DefaultProtocolVersion = "2025-06-18";

    public const string Instructions =
        "This MCP server runs inside the ADOFAI level editor and is controlled by an external MCP client; the mod never calls " +
        "an AI service itself. Connect the client to the game's /mcp endpoint, then work in this order: editor_state -> " +
        "get_level/get_floors/get_events -> edits -> screenshot/play to verify -> save_level. Angles are degrees (0 straight, " +
        "90 turn, 999 midspin); tile 0 has no angle. Event fields use .adofai names; get_event_info lists them. " +
        "add/remove_floor keeps event floors and tile references in sync. Use batch for multi-step edits and " +
        "invoke/list_members for any API without a dedicated tool.";

    public const string HelpText =
        "ADOFAI MCP server. The mod runs inside the game and never calls an AI; an external MCP client connects to the /mcp " +
        "endpoint (default http://127.0.0.1:8765/mcp). Config lives in UserData/MelonPreferences.cfg under [MCP]: Host, Port, " +
        "Token, RequestTimeoutSeconds, ScreenshotWidth, MaxBatchCalls, LogRequests. Restart the game after config changes. " +
        Instructions;

    public static string Process(string body, JArray tools, Func<string, JObject, JObject> callTool, Action<Exception> log = null) {
        JToken token;
        try {
            token = JToken.Parse(body);
        } catch(Exception ex) {
            return ErrorBody(-32700, "parse error: " + ex.Message);
        }

        if(token is JArray batch) {
            if(batch.Count == 0) {
                return ErrorBody(-32600, "invalid request");
            }

            var responses = new JArray();
            foreach(var item in batch) {
                if(item is JObject request) {
                    var response = HandleOne(request, tools, callTool, log);
                    if(response != null) {
                        responses.Add(response);
                    }
                } else {
                    responses.Add(Error(null, -32600, "invalid request"));
                }
            }

            return responses.Count == 0 ? null : responses.ToString(Formatting.None);
        }

        if(token is JObject single) {
            return HandleOne(single, tools, callTool, log)?.ToString(Formatting.None);
        }

        return ErrorBody(-32600, "invalid request");
    }

    public static string ErrorBody(int code, string message) {
        return Error(null, code, message).ToString(Formatting.None);
    }

    private static JObject HandleOne(JObject request, JArray tools, Func<string, JObject, JObject> callTool, Action<Exception> log) {
        var id = request["id"];
        var method = request["method"]?.Type == JTokenType.String ? request["method"].ToString() : null;
        bool notification = id == null || id.Type == JTokenType.Null;

        if(string.IsNullOrEmpty(method)) {
            return notification ? null : Error(id, -32600, "invalid request");
        }

        if(method.StartsWith("notifications/", StringComparison.Ordinal)) {
            return null;
        }

        try {
            switch(method) {
                case "initialize":
                    return Result(id, InitializeResult(request["params"] as JObject));
                case "ping":
                    return Result(id, new JObject());
                case "tools/list":
                    return Result(id, new JObject { ["tools"] = (tools ?? new JArray()).DeepClone() });
                case "tools/call": {
                        var parameters = request["params"] as JObject;
                        var name = parameters?["name"]?.ToString();
                        if(string.IsNullOrEmpty(name)) {
                            return notification ? null : Error(id, -32602, "invalid params: name is required");
                        }

                        var arguments = parameters["arguments"] as JObject ?? new JObject();
                        return Result(id, callTool(name, arguments) ?? new JObject { ["content"] = new JArray() });
                    }
                case "resources/list":
                    return Result(id, new JObject { ["resources"] = new JArray() });
                case "prompts/list":
                    return Result(id, new JObject { ["prompts"] = new JArray() });
                default:
                    return notification ? null : Error(id, -32601, "method not found: " + method);
            }
        } catch(Exception ex) {
            log?.Invoke(ex);
            return notification ? null : Error(id, -32603, ex.GetBaseException().Message);
        }
    }

    private static JObject InitializeResult(JObject parameters) {
        var requested = parameters?["protocolVersion"]?.ToString();
        return new JObject {
            ["protocolVersion"] = string.IsNullOrEmpty(requested) ? DefaultProtocolVersion : requested,
            ["capabilities"] = new JObject { ["tools"] = new JObject() },
            ["serverInfo"] = new JObject { ["name"] = "adofai-mcp", ["version"] = Info.Version },
            ["instructions"] = Instructions
        };
    }

    private static JObject Result(JToken id, JObject result) {
        return new JObject {
            ["jsonrpc"] = "2.0",
            ["id"] = id?.DeepClone() ?? JValue.CreateNull(),
            ["result"] = result
        };
    }

    private static JObject Error(JToken id, int code, string message) {
        return new JObject {
            ["jsonrpc"] = "2.0",
            ["id"] = id?.DeepClone() ?? JValue.CreateNull(),
            ["error"] = new JObject { ["code"] = code, ["message"] = message }
        };
    }
}
