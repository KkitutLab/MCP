using MelonLoader;

namespace MCP;

internal static class Log {
    public static void Msg(string message) {
        try {
            MelonLogger.Msg(message);
        } catch { }
    }

    public static void Warning(string message) {
        try {
            MelonLogger.Warning(message);
        } catch { }
    }

    public static void Error(string message) {
        try {
            MelonLogger.Error(message);
        } catch { }
    }
}
