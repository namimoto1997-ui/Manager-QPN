using System;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace DoiSach.Mcp
{
    /// <summary>Minimal MCP server over stdio (newline-delimited JSON-RPC 2.0). stdout = protocol only; logs go to stderr.</summary>
    public sealed class McpServer
    {
        public const string Version = "1.0.2";
        readonly DoiSachTools _t;
        public McpServer(DoiSachTools t) { _t = t; }

        static readonly JsonSerializerOptions Js = new JsonSerializerOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

        /// <summary>Handle one message; returns the response line or null for notifications.</summary>
        public string Handle(string line)
        {
            JsonObject req;
            try { req = JsonNode.Parse(line) as JsonObject; }
            catch (JsonException) { return Err(null, -32700, "Parse error"); }
            if (req == null) return Err(null, -32600, "Invalid Request");
            var id = req["id"]?.DeepClone();
            var method = (string)req["method"];
            var prm = req["params"] as JsonObject;
            if (id == null) return null; // notification (initialized, cancelled…)
            try
            {
                switch (method)
                {
                    case "initialize":
                        var pv = (string)prm?["protocolVersion"] ?? "2025-06-18";
                        return Ok(id, new JsonObject
                        {
                            ["protocolVersion"] = pv,
                            ["capabilities"] = new JsonObject { ["tools"] = new JsonObject { ["listChanged"] = false } },
                            ["serverInfo"] = new JsonObject { ["name"] = "doisach-mcp", ["version"] = Version },
                            ["instructions"] = "Công cụ chuẩn hóa file đối sách PPTX (add-in Đối sách). Chỉ làm việc trong thư mục cho phép; không bao giờ ghi đè file gốc.",
                        });
                    case "ping": return Ok(id, new JsonObject());
                    case "tools/list": return Ok(id, new JsonObject { ["tools"] = DoiSachTools.ToolList() });
                    case "tools/call":
                        var name = (string)prm?["name"];
                        try
                        {
                            var res = _t.Call(name, prm?["arguments"] as JsonObject);
                            return Ok(id, Content(res.ToJsonString(Js), false));
                        }
                        catch (Exception e) when (e is ToolError || e is IOException || e is UnauthorizedAccessException || e is InvalidDataException || e is InvalidOperationException || e is System.Xml.XmlException)
                        {
                            return Ok(id, Content(e is ToolError ? e.Message : e.GetType().Name + ": " + e.Message, true));
                        }
                    default: return Err(id, -32601, "Method not found: " + method);
                }
            }
            catch (Exception e) { return Err(id, -32603, e.GetType().Name + ": " + e.Message); }
        }

        static JsonObject Content(string text, bool isError) => new JsonObject
        {
            ["content"] = new JsonArray(new JsonObject { ["type"] = "text", ["text"] = text }),
            ["isError"] = isError,
        };
        static string Ok(JsonNode id, JsonNode result) => new JsonObject { ["jsonrpc"] = "2.0", ["id"] = id, ["result"] = result }.ToJsonString(Js);
        static string Err(JsonNode id, int code, string msg) => new JsonObject { ["jsonrpc"] = "2.0", ["id"] = id, ["error"] = new JsonObject { ["code"] = code, ["message"] = msg } }.ToJsonString(Js);

        public static int Main(string[] args)
        {
            var utf8 = new UTF8Encoding(false);
            Console.InputEncoding = utf8;
            var stdout = new StreamWriter(Console.OpenStandardOutput(), utf8) { AutoFlush = true, NewLine = "\n" };
            var stdin = new StreamReader(Console.OpenStandardInput(), utf8);
            var cfgPath = Environment.GetEnvironmentVariable("DOISACH_MCP_CONFIG");
            if (string.IsNullOrEmpty(cfgPath)) cfgPath = Path.Combine(AppContext.BaseDirectory, "doisach-mcp.json");
            var cfg = McpConfig.Load(cfgPath);
            if (args.Length > 0 && args[0] == "--version") { stdout.WriteLine("doisach-mcp " + Version); return 0; }
            Console.Error.WriteLine("doisach-mcp " + Version + " roots=" + string.Join(";", cfg.AllowedRoots) + " rules=" + (cfg.RulesFile ?? cfg.RulesDir));
            var srv = new McpServer(new DoiSachTools(cfg));
            string line;
            while ((line = stdin.ReadLine()) != null)
            {
                if (line.Trim().Length == 0) continue;
                var resp = srv.Handle(line);
                if (resp != null) stdout.WriteLine(resp);
            }
            return 0;
        }
    }
}
