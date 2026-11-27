using MelonLoader;
using UnityEngine;

[assembly: MelonInfo(typeof(MCP.Core), MCP.Info.Name, MCP.Info.Version, MCP.Info.Author, MCP.Info.Github)]
[assembly: MelonGame("7th Beat Games", "A Dance of Fire and Ice")]

namespace MCP;

public class Core : MelonMod {
    public override void OnInitializeMelon() {
        Application.runInBackground = true;

        var category = MelonPreferences.CreateCategory(Info.Name, Info.Name);
        var host = category.CreateEntry("Host", "127.0.0.1", "Host", "Bind address. Keep 127.0.0.1 to stay local.");
        var port = category.CreateEntry("Port", 8765, "Port", "HTTP port for the MCP endpoint.");
        var token = category.CreateEntry("Token", "", "Token", "Optional bearer token. Required when Host is not loopback.");
        var timeout = category.CreateEntry("RequestTimeoutSeconds", 60, "Request Timeout", "Seconds a tool call may wait for the game thread (10-600).");
        var screenshotWidth = category.CreateEntry("ScreenshotWidth", 960, "Screenshot Width", "Default screenshot width in pixels (64-1920).");
        var maxBatchCalls = category.CreateEntry("MaxBatchCalls", 100, "Max Batch Calls", "Maximum tool calls in one batch (1-1000).");
        var logRequests = category.CreateEntry("LogRequests", false, "Log Requests", "Log every tool call to the MelonLoader console.");

        Config.RequestTimeoutSeconds = Config.ClampTimeout(timeout.Value);
        Config.ScreenshotWidth = Config.ClampScreenshotWidth(screenshotWidth.Value);
        Config.MaxBatchCalls = Config.ClampBatchCalls(maxBatchCalls.Value);
        Config.LogRequests = logRequests.Value;

        ToolCatalog.SelfCheck();
        McpServer.Start(host.Value, port.Value, token.Value);
    }

    public override void OnUpdate() => GameThread.Drain();

    public override void OnApplicationQuit() => McpServer.Stop();
}
