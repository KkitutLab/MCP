using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace MCP;

internal sealed class ToolResult {
    public bool IsError;
    public JArray Content = new();
    public JToken Structured;

    public static ToolResult Text(string text) {
        return new ToolResult {
            Content = new JArray(new JObject { ["type"] = "text", ["text"] = text })
        };
    }

    public static ToolResult Json(JToken value) {
        var result = Text(value.ToString(Formatting.None));
        result.Structured = value;
        return result;
    }

    public string TextContent() {
        return string.Join("\n", Content.OfType<JObject>()
            .Where(block => block["type"]?.ToString() == "text")
            .Select(block => block["text"]?.ToString()));
    }

    public static ToolResult Error(string message) {
        var result = Text(message);
        result.IsError = true;
        return result;
    }

    public static ToolResult Image(byte[] png, string caption) {
        return new ToolResult {
            Content = new JArray(
                new JObject { ["type"] = "text", ["text"] = caption },
                new JObject {
                    ["type"] = "image",
                    ["data"] = Convert.ToBase64String(png),
                    ["mimeType"] = "image/png"
                })
        };
    }
}
