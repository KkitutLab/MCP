using Newtonsoft.Json.Linq;
using Xunit;

namespace MCP.Tests;

public class ToolResultTests {
    [Fact]
    public void Text_ProducesOneTextBlock() {
        var result = ToolResult.Text("hello");

        Assert.False(result.IsError);
        Assert.Single(result.Content);
        Assert.Equal("text", result.Content[0]?["type"]?.ToString());
        Assert.Equal("hello", result.Content[0]?["text"]?.ToString());
        Assert.Equal("hello", result.TextContent());
    }

    [Fact]
    public void Json_ExposesStructuredValueAndCompactText() {
        var value = new JObject { ["tiles"] = 12 };
        var result = ToolResult.Json(value);

        Assert.Same(value, result.Structured);
        Assert.Equal("{\"tiles\":12}", result.Content[0]?["text"]?.ToString());
        Assert.Equal(12, JObject.Parse(result.TextContent())["tiles"]?.Value<int>());
    }

    [Fact]
    public void Error_IsMarkedAndKeepsMessage() {
        var result = ToolResult.Error("bad input");

        Assert.True(result.IsError);
        Assert.Equal("bad input", result.TextContent());
    }

    [Fact]
    public void Image_ProducesCaptionAndBase64Png() {
        var bytes = new byte[] { 1, 2, 3, 4 };
        var result = ToolResult.Image(bytes, "camera 64x32");

        Assert.Equal(2, result.Content.Count);
        Assert.Equal("camera 64x32", result.Content[0]?["text"]?.ToString());
        Assert.Equal("image", result.Content[1]?["type"]?.ToString());
        Assert.Equal("image/png", result.Content[1]?["mimeType"]?.ToString());
        Assert.Equal(bytes, Convert.FromBase64String(result.Content[1]?["data"]?.ToString()));
    }
}
