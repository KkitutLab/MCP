using Newtonsoft.Json.Linq;
using Xunit;

namespace MCP.Tests;

public class McpProtocolTests {
    private static readonly JArray TestTools = new() {
        new JObject {
            ["name"] = "echo",
            ["description"] = "Echo tool.",
            ["inputSchema"] = new JObject { ["type"] = "object", ["properties"] = new JObject() }
        }
    };

    private static JObject Process(string body, Func<string, JObject, JObject> callTool = null, Action<Exception> log = null) {
        callTool ??= (_, _) => Result("ok");
        var response = McpProtocol.Process(body, TestTools, callTool, log);
        Assert.NotNull(response);
        return JObject.Parse(response);
    }

    private static JObject Result(string text) => new() {
        ["content"] = new JArray(new JObject { ["type"] = "text", ["text"] = text }),
        ["isError"] = false
    };

    private static string Request(string method, string id = "1", JObject parameters = null) {
        var request = new JObject { ["jsonrpc"] = "2.0", ["method"] = method };
        if(id != null) {
            request["id"] = id;
        }
        if(parameters != null) {
            request["params"] = parameters;
        }
        return request.ToString();
    }

    [Fact]
    public void Initialize_EchoesRequestedVersion() {
        var response = Process(Request("initialize", "1", new JObject { ["protocolVersion"] = "2025-03-26" }));

        Assert.Equal("2.0", response["jsonrpc"]?.ToString());
        Assert.Equal("1", response["id"]?.ToString());
        Assert.Equal("2025-03-26", response["result"]?["protocolVersion"]?.ToString());
        Assert.NotNull(response["result"]?["capabilities"]?["tools"]);
        Assert.Equal("adofai-mcp", response["result"]?["serverInfo"]?["name"]?.ToString());
        Assert.False(string.IsNullOrWhiteSpace(response["result"]?["instructions"]?.ToString()));
    }

    [Fact]
    public void Initialize_UsesDefaultVersionWithoutParams() {
        var response = Process(Request("initialize"));

        Assert.Equal(McpProtocol.DefaultProtocolVersion, response["result"]?["protocolVersion"]?.ToString());
    }

    [Fact]
    public void Ping_ReturnsEmptyResult() {
        var response = Process(Request("ping", "7"));

        Assert.Equal("7", response["id"]?.ToString());
        Assert.NotNull(response["result"]);
        Assert.Empty((JObject)response["result"]);
    }

    [Fact]
    public void ToolsList_ReturnsInjectedDefinitionsAndCanRepeat() {
        var first = Process(Request("tools/list"));
        var second = Process(Request("tools/list"));

        Assert.Single((JArray)first["result"]?["tools"]);
        Assert.Equal("echo", first["result"]?["tools"]?[0]?["name"]?.ToString());
        Assert.Equal("echo", second["result"]?["tools"]?[0]?["name"]?.ToString());
    }

    [Fact]
    public void ToolsCall_PassesNameAndArguments() {
        string seenName = null;
        JObject seenArguments = null;
        var response = Process(
            Request("tools/call", "3", new JObject {
                ["name"] = "echo",
                ["arguments"] = new JObject { ["value"] = 42 }
            }),
            (name, arguments) => {
                seenName = name;
                seenArguments = arguments;
                return Result("done");
            });

        Assert.Equal("echo", seenName);
        Assert.Equal(42, seenArguments?["value"]?.Value<int>());
        Assert.Equal("done", response["result"]?["content"]?[0]?["text"]?.ToString());
        Assert.False(response["result"]?["isError"]?.Value<bool>() ?? true);
    }

    [Fact]
    public void ToolsCall_MissingName_IsInvalidParams() {
        var response = Process(Request("tools/call", "4", new JObject()));

        Assert.Equal(-32602, response["error"]?["code"]?.Value<int>());
    }

    [Fact]
    public void ToolsCall_HandlerException_IsInternalErrorAndLogged() {
        Exception logged = null;
        var response = Process(
            Request("tools/call", "5", new JObject { ["name"] = "echo" }),
            (_, _) => throw new InvalidOperationException("boom"),
            ex => logged = ex);

        Assert.Equal(-32603, response["error"]?["code"]?.Value<int>());
        Assert.Contains("boom", response["error"]?["message"]?.ToString());
        Assert.IsType<InvalidOperationException>(logged);
    }

    [Fact]
    public void UnknownMethod_IsMethodNotFound() {
        var response = Process(Request("does/not/exist", "6"));

        Assert.Equal(-32601, response["error"]?["code"]?.Value<int>());
    }

    [Fact]
    public void Notifications_DoNotReturnAResponse() {
        Assert.Null(McpProtocol.Process(Request("notifications/initialized", null), TestTools, (_, _) => Result("x")));
        Assert.Null(McpProtocol.Process(Request("notifications/cancelled", null), TestTools, (_, _) => Result("x")));
    }

    [Fact]
    public void InvalidJson_IsParseErrorWithNullId() {
        var response = JObject.Parse(McpProtocol.Process("{nope", TestTools, (_, _) => Result("x")));

        Assert.Equal(-32700, response["error"]?["code"]?.Value<int>());
        Assert.Equal(JTokenType.Null, response["id"]?.Type);
    }

    [Fact]
    public void InvalidRequest_IsInvalidRequest() {
        var response = JObject.Parse(McpProtocol.Process("[]", TestTools, (_, _) => Result("x")));

        Assert.Equal(-32600, response["error"]?["code"]?.Value<int>());
    }

    [Fact]
    public void Batch_ReturnsOnlyResponsesInOrder() {
        var batch = new JArray {
            JObject.Parse(Request("ping", "a")),
            JObject.Parse(Request("notifications/initialized", null)),
            JObject.Parse(Request("missing", "b"))
        };

        var response = JArray.Parse(McpProtocol.Process(batch.ToString(), TestTools, (_, _) => Result("x")));

        Assert.Equal(2, response.Count);
        Assert.Equal("a", response[0]?["id"]?.ToString());
        Assert.Equal("b", response[1]?["id"]?.ToString());
        Assert.Equal(-32601, response[1]?["error"]?["code"]?.Value<int>());
    }

    [Fact]
    public void Batch_WithOnlyNotifications_ReturnsNull() {
        var batch = new JArray { JObject.Parse(Request("notifications/initialized", null)) };

        Assert.Null(McpProtocol.Process(batch.ToString(), TestTools, (_, _) => Result("x")));
    }

    [Fact]
    public void Batch_InvalidEntries_ProduceInvalidRequest() {
        var batch = new JArray { 1, JObject.Parse(Request("ping", "p")) };

        var response = JArray.Parse(McpProtocol.Process(batch.ToString(), TestTools, (_, _) => Result("x")));

        Assert.Equal(2, response.Count);
        Assert.Equal(-32600, response[0]?["error"]?["code"]?.Value<int>());
        Assert.Equal("p", response[1]?["id"]?.ToString());
    }

    [Fact]
    public void NumericId_IsPreserved() {
        var response = Process("{\"jsonrpc\":\"2.0\",\"id\":123,\"method\":\"ping\"}");

        Assert.Equal(JTokenType.Integer, response["id"]?.Type);
        Assert.Equal(123, response["id"]?.Value<int>());
    }

    [Fact]
    public void ResourcesAndPrompts_AreEmptyLists() {
        var resources = Process(Request("resources/list"));
        var prompts = Process(Request("prompts/list"));

        Assert.Empty((JArray)resources["result"]?["resources"]);
        Assert.Empty((JArray)prompts["result"]?["prompts"]);
    }

    [Fact]
    public void ErrorBody_IsJsonRpcError() {
        var error = JObject.Parse(McpProtocol.ErrorBody(-32001, "unauthorized"));

        Assert.Equal("2.0", error["jsonrpc"]?.ToString());
        Assert.Equal(-32001, error["error"]?["code"]?.Value<int>());
        Assert.Equal(JTokenType.Null, error["id"]?.Type);
    }

    [Fact]
    public void Instructions_MentionCoreWorkflow() {
        Assert.Contains("editor_state", McpProtocol.Instructions);
        Assert.Contains("degrees", McpProtocol.Instructions);
        Assert.Contains("batch", McpProtocol.Instructions);
    }

    [Fact]
    public void Instructions_ExplainExternalConnection() {
        Assert.Contains("external MCP client", McpProtocol.Instructions);
        Assert.Contains("never calls", McpProtocol.Instructions);
        Assert.Contains("/mcp", McpProtocol.Instructions);
    }

    [Fact]
    public void HelpText_ExplainsConnectionConfigAndWorkflow() {
        Assert.Contains("127.0.0.1:8765/mcp", McpProtocol.HelpText);
        Assert.Contains("MelonPreferences.cfg", McpProtocol.HelpText);
        Assert.Contains("[MCP]", McpProtocol.HelpText);
        Assert.Contains("external MCP client", McpProtocol.HelpText);
        Assert.Contains("editor_state", McpProtocol.HelpText);
    }
}
