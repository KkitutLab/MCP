namespace MCP;

public static class Config {
    public static int RequestTimeoutSeconds = 60;
    public static int ScreenshotWidth = 960;
    public static int MaxBatchCalls = 100;
    public static bool LogRequests;

    internal static int ClampTimeout(int value) => Math.Clamp(value, 10, 600);
    internal static int ClampScreenshotWidth(int value) => Math.Clamp(value, 64, 1920);
    internal static int ClampBatchCalls(int value) => Math.Clamp(value, 1, 1000);
}
