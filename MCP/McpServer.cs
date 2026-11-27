using System.Net;
using System.Net.Sockets;
using System.Text;
using Newtonsoft.Json.Linq;

namespace MCP;

internal static class McpServer {
    private const int MaxBodyBytes = 32 * 1024 * 1024;
    private static readonly byte[] HeaderSeparator = Encoding.ASCII.GetBytes("\r\n\r\n");

    private static TcpListener listener;
    private static Thread thread;
    private static volatile bool running;
    private static string authToken = "";

    public static void Start(string host, int port, string token) {
        Stop();
        authToken = (token ?? "").Trim();

        if(!IPAddress.TryParse(host ?? "", out var address)) {
            if(string.Equals(host, "localhost", StringComparison.OrdinalIgnoreCase)) {
                address = IPAddress.Loopback;
            } else {
                Log.Warning($"[MCP] invalid Host '{host}', using 127.0.0.1");
                address = IPAddress.Loopback;
            }
        }

        if(!IPAddress.IsLoopback(address) && authToken.Length == 0) {
            Log.Warning("[MCP] Token is required for a non-loopback Host; binding to 127.0.0.1 instead");
            address = IPAddress.Loopback;
        }

        if(port <= 0 || port > 65535) {
            Log.Warning($"[MCP] invalid Port {port}, using 8765");
            port = 8765;
        }

        try {
            listener = new TcpListener(address, port);
            listener.Start();
            running = true;
            thread = new Thread(Loop) { IsBackground = true, Name = "AdofaiMcpHttp" };
            thread.Start();
            Log.Msg($"[MCP] listening on http://{address}:{port}/mcp" + (authToken.Length > 0 ? " (token required)" : ""));
            Log.Msg("[MCP] external MCP clients (T3 Code, OpenCode, Claude Code, ...) connect to this endpoint; the mod never calls an AI service.");
            Log.Msg("[MCP] settings: UserData/MelonPreferences.cfg [MCP]. Restart the game after changing them.");
        } catch(Exception ex) {
            running = false;
            listener = null;
            Log.Error($"[MCP] failed to listen on {address}:{port}: {ex.Message}");
        }
    }

    public static void Stop() {
        running = false;
        try {
            listener?.Stop();
        } catch { }
        listener = null;
        thread = null;
    }

    private static void Loop() {
        while(running) {
            try {
                if(!listener.Pending()) {
                    Thread.Sleep(15);
                    continue;
                }

                var client = listener.AcceptTcpClient();
                ThreadPool.QueueUserWorkItem(_ => Handle(client));
            } catch(ObjectDisposedException) {
                return;
            } catch(SocketException) {
                if(running) {
                    Thread.Sleep(50);
                }
            } catch(Exception ex) {
                if(running) {
                    Log.Warning($"[MCP] accept failed: {ex.Message}");
                }
            }
        }
    }

    private static void Handle(TcpClient client) {
        try {
            using(client) {
                client.ReceiveTimeout = 120000;
                client.SendTimeout = 120000;
                var stream = client.GetStream();
                var request = ReadRequest(stream);
                if(request == null) {
                    WriteJson(stream, 400, "Bad Request", McpProtocol.ErrorBody(-32700, "parse error"));
                    return;
                }

                var path = request.Target.Split('?')[0];
                if(request.Method == "OPTIONS") {
                    WriteEmpty(stream, 204, "No Content");
                    return;
                }

                if(request.Method == "GET" && path == "/") {
                    WriteJson(stream, 200, "OK", new JObject {
                        ["name"] = "ADOFAI MCP",
                        ["version"] = Info.Version,
                        ["endpoint"] = "/mcp"
                    }.ToString());
                    return;
                }

                if(request.Method == "GET") {
                    WriteJson(stream, 405, "Method Not Allowed", McpProtocol.ErrorBody(-32600, "use POST /mcp"));
                    return;
                }

                if(request.Method == "DELETE") {
                    WriteEmpty(stream, 200, "OK");
                    return;
                }

                if(request.Method != "POST") {
                    WriteJson(stream, 405, "Method Not Allowed", McpProtocol.ErrorBody(-32600, "unsupported method"));
                    return;
                }

                if(authToken.Length > 0 && !IsAuthorized(request)) {
                    WriteJson(stream, 401, "Unauthorized", McpProtocol.ErrorBody(-32001, "invalid or missing bearer token"));
                    return;
                }

                var response = ProcessBody(request.Body);
                if(response == null) {
                    WriteEmpty(stream, 202, "Accepted");
                } else if(WantsSse(request)) {
                    Write(stream, 200, "OK", "text/event-stream; charset=utf-8", "event: message\ndata: " + response + "\n\n");
                } else {
                    WriteJson(stream, 200, "OK", response);
                }
            }
        } catch(Exception ex) {
            Log.Warning($"[MCP] connection failed: {ex.Message}");
        }
    }

    private static string ProcessBody(string body) {
        return McpProtocol.Process(
            body,
            ToolCatalog.Definitions,
            ExecuteTool,
            ex => Log.Error($"[MCP] request failed: {ex}"));
    }

    private static JObject ExecuteTool(string name, JObject arguments) {
        var started = Environment.TickCount;
        ToolResult result;
        try {
            result = GameThread.Run(() => ToolCatalog.Call(name, arguments), Config.RequestTimeoutSeconds * 1000);
        } catch(Exception ex) {
            result = ToolResult.Error(ex.GetBaseException().Message);
        }

        var elapsed = Environment.TickCount - started;
        if(result.IsError) {
            Log.Warning($"[MCP] {name} failed after {elapsed}ms: {result.TextContent()}");
        } else if(Config.LogRequests) {
            Log.Msg($"[MCP] {name} ok in {elapsed}ms");
        }

        return new JObject {
            ["content"] = result.Content,
            ["isError"] = result.IsError
        };
    }

    private static bool WantsSse(Request request) {
        return request.Headers.TryGetValue("Accept", out var accept) &&
            accept != null &&
            accept.IndexOf("text/event-stream", StringComparison.OrdinalIgnoreCase) >= 0 &&
            accept.IndexOf("application/json", StringComparison.OrdinalIgnoreCase) < 0;
    }

    private static bool IsAuthorized(Request request) {
        if(!request.Headers.TryGetValue("Authorization", out var header) || header == null) {
            return false;
        }

        const string prefix = "Bearer ";
        if(!header.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) {
            return false;
        }

        return string.Equals(header.Substring(prefix.Length).Trim(), authToken, StringComparison.Ordinal);
    }

    private static Request ReadRequest(NetworkStream stream) {
        using var buffer = new MemoryStream();
        var chunk = new byte[8192];
        int headerEnd = -1;
        int contentLength = 0;

        while(true) {
            if(buffer.Length > MaxBodyBytes) {
                return null;
            }

            int read;
            try {
                read = stream.Read(chunk, 0, chunk.Length);
            } catch(IOException) {
                return null;
            }

            if(read <= 0) {
                break;
            }

            buffer.Write(chunk, 0, read);
            var data = buffer.GetBuffer();
            int length = (int)buffer.Length;

            if(headerEnd < 0) {
                headerEnd = IndexOf(data, length, HeaderSeparator);
                if(headerEnd < 0) {
                    continue;
                }

                var head = Encoding.UTF8.GetString(data, 0, headerEnd);
                contentLength = ParseContentLength(head);
                if(contentLength < 0 || contentLength > MaxBodyBytes) {
                    return null;
                }
            }

            if(length - (headerEnd + 4) >= contentLength) {
                break;
            }
        }

        if(headerEnd < 0) {
            return null;
        }

        var headerText = Encoding.UTF8.GetString(buffer.GetBuffer(), 0, headerEnd);
        var lines = headerText.Split(new[] { "\r\n" }, StringSplitOptions.None);
        var requestLine = lines.Length > 0 ? lines[0].Split(' ') : Array.Empty<string>();
        if(requestLine.Length < 2) {
            return null;
        }

        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        for(int i = 1; i < lines.Length; i++) {
            int colon = lines[i].IndexOf(':');
            if(colon <= 0) {
                continue;
            }

            headers[lines[i].Substring(0, colon).Trim()] = lines[i].Substring(colon + 1).Trim();
        }

        var bodyStart = headerEnd + 4;
        var bodyLength = Math.Max(0, Math.Min(contentLength, (int)buffer.Length - bodyStart));
        var body = bodyLength == 0 ? "" : Encoding.UTF8.GetString(buffer.GetBuffer(), bodyStart, bodyLength);

        return new Request {
            Method = requestLine[0],
            Target = requestLine[1],
            Headers = headers,
            Body = body
        };
    }

    private static int IndexOf(byte[] data, int length, byte[] pattern) {
        for(int i = 0; i <= length - pattern.Length; i++) {
            bool match = true;
            for(int j = 0; j < pattern.Length; j++) {
                if(data[i + j] != pattern[j]) {
                    match = false;
                    break;
                }
            }

            if(match) {
                return i;
            }
        }

        return -1;
    }

    private static int ParseContentLength(string header) {
        foreach(var line in header.Split(new[] { "\r\n" }, StringSplitOptions.None)) {
            int colon = line.IndexOf(':');
            if(colon <= 0) {
                continue;
            }

            if(string.Equals(line.Substring(0, colon).Trim(), "Content-Length", StringComparison.OrdinalIgnoreCase)) {
                return int.TryParse(line.Substring(colon + 1).Trim(), out var value) ? Math.Max(0, value) : 0;
            }
        }

        return 0;
    }

    private static void WriteEmpty(NetworkStream stream, int status, string statusText) {
        Write(stream, status, statusText, "text/plain", "");
    }

    private static void WriteJson(NetworkStream stream, int status, string statusText, string body) {
        Write(stream, status, statusText, "application/json; charset=utf-8", body);
    }

    private static void Write(NetworkStream stream, int status, string statusText, string contentType, string body) {
        var bytes = Encoding.UTF8.GetBytes(body ?? "");
        var header = new StringBuilder()
            .Append("HTTP/1.1 ").Append(status).Append(' ').Append(statusText).Append("\r\n")
            .Append("Content-Type: ").Append(contentType).Append("\r\n")
            .Append("Content-Length: ").Append(bytes.Length).Append("\r\n")
            .Append("Access-Control-Allow-Origin: *\r\n")
            .Append("Access-Control-Allow-Headers: Content-Type, Authorization, Mcp-Session-Id, Mcp-Protocol-Version\r\n")
            .Append("Access-Control-Allow-Methods: POST, GET, DELETE, OPTIONS\r\n")
            .Append("Connection: close\r\n\r\n")
            .ToString();

        var headerBytes = Encoding.ASCII.GetBytes(header);
        stream.Write(headerBytes, 0, headerBytes.Length);
        if(bytes.Length > 0) {
            stream.Write(bytes, 0, bytes.Length);
        }
        stream.Flush();
    }

    private sealed class Request {
        public string Method;
        public string Target;
        public Dictionary<string, string> Headers;
        public string Body;
    }
}
