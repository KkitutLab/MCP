using Xunit;

namespace MCP.Tests;

public class ConfigTests {
    [Theory]
    [InlineData(10, 10)]
    [InlineData(60, 60)]
    [InlineData(600, 600)]
    [InlineData(0, 10)]
    [InlineData(-5, 10)]
    [InlineData(601, 600)]
    public void ClampTimeout_UsesConfigBounds(int input, int expected) {
        Assert.Equal(expected, Config.ClampTimeout(input));
    }

    [Theory]
    [InlineData(64, 64)]
    [InlineData(960, 960)]
    [InlineData(1920, 1920)]
    [InlineData(1, 64)]
    [InlineData(5000, 1920)]
    public void ClampScreenshotWidth_UsesConfigBounds(int input, int expected) {
        Assert.Equal(expected, Config.ClampScreenshotWidth(input));
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(100, 100)]
    [InlineData(1000, 1000)]
    [InlineData(0, 1)]
    [InlineData(-50, 1)]
    [InlineData(1001, 1000)]
    public void ClampBatchCalls_UsesConfigBounds(int input, int expected) {
        Assert.Equal(expected, Config.ClampBatchCalls(input));
    }
}
