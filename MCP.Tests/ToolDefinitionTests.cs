using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;
using Xunit;

namespace MCP.Tests;

public class ToolDefinitionTests {
    public static readonly string[] ExpectedNames = {
        "help",
        "editor_state",
        "batch",
        "get_level",
        "get_floors",
        "get_events",
        "get_event_types",
        "get_event_info",
        "add_floor",
        "remove_floor",
        "set_floor",
        "set_angles",
        "select_floor",
        "add_event",
        "update_event",
        "remove_event",
        "set_settings",
        "set_level_json",
        "undo",
        "redo",
        "play",
        "stop",
        "save_level",
        "load_level",
        "new_level",
        "set_camera",
        "screenshot",
        "invoke",
        "list_members",
        "find_types"
    };

    private static readonly HashSet<string> JsonTypes = new(StringComparer.Ordinal) {
        "string", "number", "integer", "boolean", "array", "object", "null"
    };

    private static JArray Build() => ToolDefinitions.Build();

    [Fact]
    public void Build_ContainsExactlyTheExpectedToolsInOrder() {
        var names = Build().Select(tool => tool["name"]?.ToString()).ToArray();

        Assert.Equal(ExpectedNames, names);
    }

    [Fact]
    public void Names_AreUniqueAndSnakeCase() {
        var names = Build().Select(tool => tool["name"]?.ToString()).ToArray();

        Assert.Equal(names.Length, names.Distinct(StringComparer.Ordinal).Count());
        Assert.All(names, name => Assert.Matches(new Regex("^[a-z][a-z0-9_]*$"), name));
    }

    [Fact]
    public void EveryDefinition_IsWellFormed() {
        foreach(var tool in Build().OfType<JObject>()) {
            var name = tool["name"]?.ToString();
            Assert.False(string.IsNullOrWhiteSpace(name));
            Assert.False(string.IsNullOrWhiteSpace(tool["description"]?.ToString()));

            var schema = tool["inputSchema"] as JObject;
            Assert.NotNull(schema);
            Assert.Equal("object", schema["type"]?.ToString());
            Assert.IsType<JObject>(schema["properties"]);
        }
    }

    [Fact]
    public void RequiredFields_ExistInProperties() {
        foreach(var tool in Build().OfType<JObject>()) {
            var name = tool["name"]?.ToString();
            var properties = (JObject)tool["inputSchema"]?["properties"];
            var required = tool["inputSchema"]?["required"] as JArray;

            if(required == null) {
                continue;
            }

            foreach(var field in required) {
                Assert.True(properties.ContainsKey(field.ToString()), $"{name} requires missing property {field}");
            }
        }
    }

    [Fact]
    public void Properties_HaveDescriptionsAndValidTypes() {
        foreach(var tool in Build().OfType<JObject>()) {
            var name = tool["name"]?.ToString();
            var properties = (JObject)tool["inputSchema"]?["properties"];

            foreach(var property in properties.Properties()) {
                Assert.False(string.IsNullOrWhiteSpace(property.Value["description"]?.ToString()), $"{name}.{property.Name} has no description");

                var type = property.Value["type"]?.ToString();
                if(type != null) {
                    Assert.Contains(type, JsonTypes);
                }
            }
        }
    }

    [Fact]
    public void ArrayProperties_HaveItemSchemas() {
        foreach(var tool in Build().OfType<JObject>()) {
            var properties = (JObject)tool["inputSchema"]?["properties"];

            foreach(var property in properties.Properties()) {
                if(property.Value["type"]?.ToString() != "array") {
                    continue;
                }

                Assert.IsType<JObject>(property.Value["items"]);
            }
        }
    }

    [Fact]
    public void Enums_AreNonEmpty() {
        foreach(var tool in Build().OfType<JObject>()) {
            var properties = (JObject)tool["inputSchema"]?["properties"];

            foreach(var property in properties.Properties()) {
                if(property.Value["enum"] is not JArray values) {
                    continue;
                }

                Assert.NotEmpty(values);
            }
        }
    }

    [Fact]
    public void BatchSchema_RequiresToolNamePerCall() {
        var batch = Build().OfType<JObject>().Single(tool => tool["name"]?.ToString() == "batch");
        var call = batch["inputSchema"]?["properties"]?["calls"]?["items"];

        Assert.Equal("object", call?["type"]?.ToString());
        Assert.Contains("tool", ((JArray)call?["required"]).Select(value => value.ToString()));
        Assert.Equal("object", call?["properties"]?["arguments"]?["type"]?.ToString());
    }

    [Fact]
    public void InvokeSchema_RequiresTypeAndMember() {
        var invoke = Build().OfType<JObject>().Single(tool => tool["name"]?.ToString() == "invoke");
        var required = ((JArray)invoke["inputSchema"]?["required"]).Select(value => value.ToString()).ToArray();

        Assert.Contains("type", required);
        Assert.Contains("member", required);
    }

    [Fact]
    public void Build_ReturnsIndependentInstances() {
        var first = Build();
        var second = Build();

        first[0]["name"] = "mutated";

        Assert.Equal("help", second[0]?["name"]?.ToString());
    }
}
