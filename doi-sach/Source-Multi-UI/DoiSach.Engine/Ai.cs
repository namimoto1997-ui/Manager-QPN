using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace DoiSach.Engine
{
    /// <summary>User-safe AI failure (never contains the key, the prompt or the raw response).</summary>
    public sealed class AiError : Exception { public AiError(string m) : base(m) { } }

    public interface IChatModel
    {
        string Provider { get; }
        string Model { get; }
        Task<List<string>> ListModelsAsync(CancellationToken ct);
        /// <summary>Send system + user text (+ optional PNG/JPEG). Returns the model's text reply.</summary>
        Task<string> CompleteAsync(string system, string user, byte[] image, string imageMime, CancellationToken ct);
        /// <summary>True when the last CompleteAsync really sent the image.</summary>
        bool LastImageSent { get; }
        /// <summary>Vietnamese note when the image was dropped (model has no vision).</summary>
        string LastImageNote { get; }
    }

    public sealed class AiSettings
    {
        public bool Enabled = true;
        public string Provider = "xingchi"; // xingchi | ollama | muse2api
        public const string MillionEndpoint = "https://100milionseek.top/v1";
        public const string MillionDefault = "deepseek-v4.1-flash-free";
        public string MillionUrl = MillionEndpoint, MillionModel = MillionDefault;
        public bool UsesMillionPreset => Provider == "100milion" && MillionUrl == MillionEndpoint;
        // Giữ tên trường cũ để các bản đã cài vẫn đọc được cấu hình và khóa theo URL.
        public const string FostaUrl = "https://codex.fosta.app/v1";
        public const string FostaModel = "gpt-6.2-sol";
        public string PostaUrl = FostaUrl, PostaModel = FostaModel;
        public bool UsesFostaPreset => PostaUrl == FostaUrl;
        public bool IsGateway => Provider == "100milion" || Provider == "codexposta";
        public string DisplayProvider => Provider == "muse2api" ? "Muse2API" : Provider == "ollama" ? "Ollama" :
            Provider == "100milion" ? (UsesMillionPreset ? "100milionseek" : "API tùy chỉnh") : Provider == "codexposta" ? (UsesFostaPreset ? "Codex Fosta" : "API tùy chỉnh") : "Xingchi";
        public string GatewayUrl => Provider == "100milion" ? MillionUrl : PostaUrl;
        public string ActiveModel => Provider == "100milion" ? MillionModel : Provider == "codexposta" ? PostaModel :
            Provider == "muse2api" ? MuseChat.Spark : Provider == "ollama" ? OllamaModel : XingchiModel;
        public string XingchiModel = XingchiChat.DefaultModel;
        public string MuseUrl = MuseChat.Endpoint;
        public string OllamaUrl = "http://localhost:11434";
        public const string DefaultTextModel = "qwen3:4b";      // Gia 08/12: model chữ
        public const string DefaultVisionModel = "qwen2.5vl:3b"; // Gia 08/12: model đọc ảnh
        /// <summary>Model chữ (Góp ý sửa, dòng đầu slide cải tiến, phân loại slide).</summary>
        public string OllamaModel = DefaultTextModel;
        /// <summary>Model đọc ảnh (phiếu QPN, ảnh chụp trong Góp ý sửa). Rỗng = dùng model chữ.</summary>
        public string OllamaVisionModel = DefaultVisionModel;
        public int TimeoutSeconds = 30;
        /// <summary>Shared rules.json (UNC). Empty = local %APPDATA%\DoiSachAddin\rules.json.</summary>
        public string SharedRulesPath = "";

        public Dictionary<string, object> ToDict() => new Dictionary<string, object>
        {
            ["millionUrl"] = MillionUrl, ["millionModel"] = MillionModel,
            ["postaUrl"] = PostaUrl, ["postaModel"] = PostaModel,
            ["enabled"] = Enabled, ["provider"] = Provider, ["xingchiModel"] = XingchiModel,
            ["museUrl"] = string.IsNullOrWhiteSpace(MuseUrl) ? MuseChat.Endpoint : MuseUrl.Trim(),
            ["ollamaUrl"] = OllamaUrl, ["ollamaModel"] = OllamaModel, ["ollamaVisionModel"] = OllamaVisionModel ?? "", ["timeoutSeconds"] = (double)TimeoutSeconds,
            ["sharedRulesPath"] = SharedRulesPath ?? "",
        };

        public static AiSettings FromJson(string json)
        {
            var s = new AiSettings();
            try
            {
                if (MiniJson.Parse(json) is Dictionary<string, object> d)
                {
                    if (d.TryGetValue("enabled", out var e) && e is bool b) s.Enabled = b;
                    if (d.TryGetValue("provider", out var p) && p is string ps && (ps == "xingchi" || ps == "ollama" || ps == "muse2api" || ps == "100milion" || ps == "codexposta")) s.Provider = ps;
                    string Read(string key) => d.TryGetValue(key, out var val) && val is string str ? str.Trim() : "";
                    var millionAddress = Read("millionUrl").TrimEnd('/');
                    if (millionAddress.Length > 0) s.MillionUrl = millionAddress;
                    s.MillionModel = Read("millionModel");
                    if (s.MillionUrl == MillionEndpoint && s.MillionModel.Length == 0) s.MillionModel = MillionDefault;
                    var address = Read("postaUrl").TrimEnd('/');
                    if (address.Length > 0) s.PostaUrl = address;
                    s.PostaModel = Read("postaModel");
                    if (s.UsesFostaPreset && s.PostaModel.Length == 0) s.PostaModel = FostaModel;
                    if (d.TryGetValue("xingchiModel", out var xm) && xm is string xs && xs.Trim().Length > 0) s.XingchiModel = xs.Trim();
                    var museAddress = Read("museUrl").TrimEnd('/');
                    if (museAddress.Length > 0) s.MuseUrl = museAddress;
                    if (d.TryGetValue("ollamaUrl", out var ou) && ou is string us && us.Trim().Length > 0) s.OllamaUrl = us.Trim();
                    if (d.TryGetValue("ollamaModel", out var om) && om is string oms) s.OllamaModel = oms.Trim();
                    if (d.TryGetValue("ollamaVisionModel", out var ov) && ov is string ovs) s.OllamaVisionModel = ovs.Trim();
                    else
                    {
                        // settings cũ chỉ có 1 model: model vl → thành model ảnh, model chữ = qwen3:4b
                        if (OllamaChat.NameLooksVision(s.OllamaModel)) { s.OllamaVisionModel = s.OllamaModel; s.OllamaModel = DefaultTextModel; }
                        else if (s.OllamaModel.Length == 0) s.OllamaModel = DefaultTextModel;
                    }
                    if (d.TryGetValue("sharedRulesPath", out var sp) && sp is string sps) s.SharedRulesPath = sps.Trim();
                    if (d.TryGetValue("timeoutSeconds", out var t) && t is double td) s.TimeoutSeconds = (int)Math.Max(5, Math.Min(300, td));
                }
            }
            catch (MiniJson.JsonException) { }
            return s;
        }
    }

    public static class Http
    {
        static HttpClient _client;
        /// <summary>One shared client, redirects disabled (the Bearer key must never follow a redirect), TLS 1.2 on .NET Framework.</summary>
        public static HttpClient Client
        {
            get
            {
                if (_client != null) return _client;
#if NETFRAMEWORK
                ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
                ServicePointManager.DefaultConnectionLimit = Math.Max(ServicePointManager.DefaultConnectionLimit, 16);
#endif
                _client = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false }) { Timeout = Timeout.InfiniteTimeSpan };
                return _client;
            }
        }
    }

    /// <summary>Xingchi gateway (OpenAI-compatible). Checked live 07/12/2026: /v1/chat/completions is disabled on this gateway
    /// ("chat_completions_disabled") so /v1/responses is used first; chat/completions is only a fallback when /responses is 404.</summary>
    public sealed class XingchiChat : IChatModel
    {
        public const string BaseUrl = "https://api.xingchiapi.com/v1";
        public const string DefaultModel = "gpt-6.1-sol";
        readonly HttpClient _http; readonly string _key; readonly int _timeout;
        public string Provider => "Xingchi";
        public string Model { get; }
        public bool LastImageSent { get; private set; }
        public string LastImageNote { get; private set; }

        public XingchiChat(string key, string model, int timeoutSeconds, HttpClient http = null)
        {
            if (string.IsNullOrWhiteSpace(key)) throw new AiError("Chưa lưu API key Xingchi (vào Cài đặt AI để nhập).");
            _key = key.Trim(); Model = string.IsNullOrWhiteSpace(model) ? DefaultModel : model.Trim();
            _timeout = Math.Max(5, Math.Min(300, timeoutSeconds)); _http = http ?? Http.Client;
        }

        HttpRequestMessage Req(HttpMethod m, string path, string body = null)
        {
            var r = new HttpRequestMessage(m, BaseUrl + path);
            r.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _key);
            if (body != null) r.Content = new StringContent(body, Encoding.UTF8, "application/json");
            return r;
        }

        public static AiError ErrorFor(int status, string body)
        {
            var code = "";
            try { code = ((MiniJson.Parse(body ?? "") as Dictionary<string, object>)?["error"] as Dictionary<string, object>)?["code"] as string ?? ""; } catch { }
            if (code == "client_not_allowed") return new AiError("Xingchi từ chối: cổng này chỉ cho các app lập trình (Codex, Claude Code, Cline…), chặn ứng dụng gọi trực tiếp như add-in.");
            if (code == "chat_completions_disabled") return new AiError("Xingchi đã tắt /chat/completions.");
            switch (status)
            {
                case 401: case 403: return new AiError("API key Xingchi không hợp lệ hoặc không có quyền.");
                case 429: return new AiError("Xingchi đang giới hạn lượt gọi hoặc tài khoản hết hạn mức.");
                case 404: return new AiError("Model hoặc API Xingchi không tồn tại; kiểm tra Model ID.");
                default: return new AiError("Xingchi trả về HTTP " + status + ".");
            }
        }

        async Task<(int status, string body)> Send(HttpRequestMessage req, int timeoutSec, CancellationToken ct)
        {
            using (var cts = CancellationTokenSource.CreateLinkedTokenSource(ct))
            {
                cts.CancelAfter(TimeSpan.FromSeconds(timeoutSec));
                try
                {
                    using (req)
                    using (var resp = await _http.SendAsync(req, cts.Token).ConfigureAwait(false))
                        return ((int)resp.StatusCode, await resp.Content.ReadAsStringAsync().ConfigureAwait(false));
                }
                catch (OperationCanceledException) when (!ct.IsCancellationRequested) { throw new AiError("Xingchi không trả lời trong " + timeoutSec + " giây."); }
                catch (HttpRequestException) { throw new AiError("Không kết nối được Xingchi; kiểm tra mạng."); }
            }
        }

        public async Task<List<string>> ListModelsAsync(CancellationToken ct)
        {
            var (st, body) = await Send(Req(HttpMethod.Get, "/models"), 10, ct).ConfigureAwait(false);
            if (st != 200) throw ErrorFor(st, body);
            return ParseModels(body);
        }

        public static List<string> ParseModels(string body)
        {
            try
            {
                var data = (MiniJson.Parse(body) as Dictionary<string, object>)?["data"] as List<object>;
                if (data == null) throw new AiError("Danh sách model Xingchi không đúng định dạng.");
                return data.OfType<Dictionary<string, object>>().Select(o => o.TryGetValue("id", out var id) ? id as string : null)
                    .Where(x => !string.IsNullOrEmpty(x)).Distinct().OrderBy(x => x, StringComparer.Ordinal).ToList();
            }
            catch (MiniJson.JsonException) { throw new AiError("Danh sách model Xingchi không đúng định dạng."); }
        }

        public static string BuildResponsesBody(string model, string system, string user, byte[] image, string mime)
        {
            var content = new List<object> { new Dictionary<string, object> { ["type"] = "input_text", ["text"] = user } };
            if (image != null) content.Add(new Dictionary<string, object> { ["type"] = "input_image", ["image_url"] = "data:" + (mime ?? "image/png") + ";base64," + Convert.ToBase64String(image) });
            var d = new Dictionary<string, object>
            {
                ["model"] = model,
                ["instructions"] = system ?? "",
                ["input"] = new List<object> { new Dictionary<string, object> { ["role"] = "user", ["content"] = content } },
                ["max_output_tokens"] = 1500.0,
                ["stream"] = false,
            };
            return MiniJson.Serialize(d, false);
        }

        public static string BuildChatBody(string model, string system, string user, byte[] image, string mime)
        {
            object userContent = user;
            if (image != null)
                userContent = new List<object>
                {
                    new Dictionary<string, object> { ["type"] = "text", ["text"] = user },
                    new Dictionary<string, object> { ["type"] = "image_url", ["image_url"] = new Dictionary<string, object> { ["url"] = "data:" + (mime ?? "image/png") + ";base64," + Convert.ToBase64String(image) } },
                };
            var d = new Dictionary<string, object>
            {
                ["model"] = model,
                ["messages"] = new List<object>
                {
                    new Dictionary<string, object> { ["role"] = "system", ["content"] = system ?? "" },
                    new Dictionary<string, object> { ["role"] = "user", ["content"] = userContent },
                },
                ["stream"] = false, ["max_tokens"] = 1500.0,
            };
            return MiniJson.Serialize(d, false);
        }

        /// <summary>Text from a /v1/responses reply: output_text, or output[].content[].text.</summary>
        public static string ParseResponsesText(string body)
        {
            var d = MiniJson.Parse(body) as Dictionary<string, object> ?? throw new AiError("Xingchi trả về kết quả không đúng định dạng.");
            if (d.TryGetValue("output_text", out var ot) && ot is string ots && ots.Length > 0) return ots;
            var sb = new StringBuilder();
            if (d.TryGetValue("output", out var o) && o is List<object> items)
                foreach (var it in items.OfType<Dictionary<string, object>>())
                    if (it.TryGetValue("content", out var c) && c is List<object> parts)
                        foreach (var p in parts.OfType<Dictionary<string, object>>())
                            if (p.TryGetValue("text", out var t) && t is string ts) sb.Append(ts);
            if (sb.Length == 0) throw new AiError("Xingchi trả về kết quả rỗng.");
            return sb.ToString();
        }

        public static string ParseChatText(string body)
        {
            var d = MiniJson.Parse(body) as Dictionary<string, object>;
            var msg = ((d?["choices"] as List<object>)?.FirstOrDefault() as Dictionary<string, object>)?["message"] as Dictionary<string, object>;
            return msg?["content"] as string ?? throw new AiError("Xingchi trả về kết quả không đúng định dạng.");
        }

        static bool LooksLikeImageRejected(int st, string body) =>
            st == 400 && body != null && (body.IndexOf("image", StringComparison.OrdinalIgnoreCase) >= 0 || body.IndexOf("vision", StringComparison.OrdinalIgnoreCase) >= 0 || body.IndexOf("multimodal", StringComparison.OrdinalIgnoreCase) >= 0);

        public async Task<string> CompleteAsync(string system, string user, byte[] image, string imageMime, CancellationToken ct)
        {
            LastImageSent = false; LastImageNote = null;
            var (st, body) = await Send(Req(HttpMethod.Post, "/responses", BuildResponsesBody(Model, system, user, image, imageMime)), _timeout, ct).ConfigureAwait(false);
            if (image != null && LooksLikeImageRejected(st, body))
            {
                LastImageNote = "Model " + Model + " không nhận ảnh — đã gửi chữ + thông tin shape thay ảnh.";
                image = null;
                (st, body) = await Send(Req(HttpMethod.Post, "/responses", BuildResponsesBody(Model, system, user, null, null)), _timeout, ct).ConfigureAwait(false);
            }
            if (st == 404)
            {
                (st, body) = await Send(Req(HttpMethod.Post, "/chat/completions", BuildChatBody(Model, system, user, image, imageMime)), _timeout, ct).ConfigureAwait(false);
                if (st != 200) throw ErrorFor(st, body);
                LastImageSent = image != null;
                try { return ParseChatText(body); } catch (MiniJson.JsonException) { throw new AiError("Xingchi trả về kết quả không đúng định dạng."); }
            }
            if (st != 200) throw ErrorFor(st, body);
            LastImageSent = image != null;
            try { return ParseResponsesText(body); } catch (MiniJson.JsonException) { throw new AiError("Xingchi trả về kết quả không đúng định dạng."); }
        }
    }

    /// <summary>Local Ollama: /api/tags, /api/show (capabilities → vision), /api/chat with images[].</summary>
    public sealed class OllamaChat : IChatModel
    {
        readonly HttpClient _http; readonly string _url; readonly int _timeout;
        public string Provider => "Ollama";
        public string Model { get; }
        public bool LastImageSent { get; private set; }
        public string LastImageNote { get; private set; }

        public OllamaChat(string url, string model, int timeoutSeconds, HttpClient http = null)
        {
            _url = (string.IsNullOrWhiteSpace(url) ? "http://localhost:11434" : url.Trim()).TrimEnd('/');
            Model = model?.Trim() ?? "";
            _timeout = Math.Max(5, Math.Min(300, timeoutSeconds)); _http = http ?? Http.Client;
        }

        async Task<(int, string)> Send(HttpMethod m, string path, string body, int timeout, CancellationToken ct)
        {
            using (var cts = CancellationTokenSource.CreateLinkedTokenSource(ct))
            {
                cts.CancelAfter(TimeSpan.FromSeconds(timeout));
                try
                {
                    using (var req = new HttpRequestMessage(m, _url + path))
                    {
                        if (body != null) req.Content = new StringContent(body, Encoding.UTF8, "application/json");
                        using (var resp = await _http.SendAsync(req, cts.Token).ConfigureAwait(false))
                            return ((int)resp.StatusCode, await resp.Content.ReadAsStringAsync().ConfigureAwait(false));
                    }
                }
                catch (OperationCanceledException) when (!ct.IsCancellationRequested) { throw new AiError("Ollama không trả lời trong " + timeout + " giây."); }
                catch (HttpRequestException) { throw new AiError("Không kết nối được Ollama ở " + _url + "; kiểm tra Ollama đã chạy chưa."); }
            }
        }

        public async Task<List<string>> ListModelsAsync(CancellationToken ct)
        {
            var (st, body) = await Send(HttpMethod.Get, "/api/tags", null, 8, ct).ConfigureAwait(false);
            if (st != 200) throw new AiError("Ollama trả về HTTP " + st + ".");
            try
            {
                var models = (MiniJson.Parse(body) as Dictionary<string, object>)?["models"] as List<object> ?? new List<object>();
                return models.OfType<Dictionary<string, object>>().Select(m => (m.TryGetValue("name", out var n) ? n : m.TryGetValue("model", out var mm) ? mm : null) as string)
                    .Where(x => !string.IsNullOrEmpty(x)).Distinct().OrderBy(x => x, StringComparer.Ordinal).ToList();
            }
            catch (MiniJson.JsonException) { throw new AiError("Danh sách model Ollama không đúng định dạng."); }
        }

        /// <summary>Vision support from /api/show "capabilities" (newer Ollama); falls back to the model name.</summary>
        public async Task<bool> SupportsVisionAsync(CancellationToken ct)
        {
            try
            {
                var (st, body) = await Send(HttpMethod.Post, "/api/show", MiniJson.Serialize(new Dictionary<string, object> { ["model"] = Model }, false), 8, ct).ConfigureAwait(false);
                if (st == 200 && MiniJson.Parse(body) is Dictionary<string, object> d && d.TryGetValue("capabilities", out var c) && c is List<object> caps)
                    return caps.OfType<string>().Contains("vision");
            }
            catch (AiError) { }
            catch (MiniJson.JsonException) { }
            return NameLooksVision(Model);
        }

        /// <summary>Model có chế độ thinking (gửi think:false). Model khác gửi think sẽ bị Ollama báo lỗi nên chỉ bật theo tên.</summary>
        public static bool Thinks(string m)
        {
            var l = (m ?? "").ToLowerInvariant();
            return l.Contains("qwen3") || l.Contains("deepseek-r1") || l.Contains("qwq");
        }

        static readonly System.Text.RegularExpressions.Regex ThinkBlock = new System.Text.RegularExpressions.Regex(@"<think>.*?(</think>|$)", System.Text.RegularExpressions.RegexOptions.Singleline | System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        /// <summary>Bỏ khối &lt;think&gt;…&lt;/think&gt; nếu model vẫn trả về.</summary>
        public static string StripThink(string s)
        {
            if (s == null) return null;
            s = ThinkBlock.Replace(s, "");
            // bản qwen3:4b "thinking" trên máy ollama bỏ qua think:false, đôi khi không có thẻ mở <think> → bỏ mọi thứ trước </think>
            int k = s.LastIndexOf("</think>", StringComparison.OrdinalIgnoreCase);
            if (k >= 0) s = s.Substring(k + 8);
            return s.Trim();
        }

        public static bool NameLooksVision(string m)
        {
            var l = (m ?? "").ToLowerInvariant();
            return new[] { "vl", "llava", "vision", "minicpm-v", "gemma3", "moondream", "bakllava", "llama4", "mistral-small3.1" }.Any(l.Contains);
        }

        public static string BuildChatBody(string model, string system, string user, byte[] image)
        {
            var um = new Dictionary<string, object> { ["role"] = "user", ["content"] = user };
            if (image != null) um["images"] = new List<object> { Convert.ToBase64String(image) };
            var body = MiniJson.Serialize(new Dictionary<string, object>
            {
                ["model"] = model,
                ["messages"] = new List<object> { new Dictionary<string, object> { ["role"] = "system", ["content"] = system ?? "" }, um },
["stream"] = false, ["keep_alive"] = "10m",
                ["options"] = new Dictionary<string, object> { ["temperature"] = 0.0, ["seed"] = 0.0 },
            }, false);
            // qwen3 / deepseek-r1 có chế độ thinking: tắt (chậm, lẫn khối <think> vào câu trả lời)
            if (Thinks(model)) body = body.Substring(0, body.Length - 1) + ",\"think\":false}";
            // JSON mode only when the prompt asks for JSON: forcing it on a plain-text request (QPN reading) makes small vision models answer "{}"
            if ((system ?? "").IndexOf("JSON", StringComparison.OrdinalIgnoreCase) >= 0 || (user ?? "").IndexOf("JSON", StringComparison.OrdinalIgnoreCase) >= 0)
                body = body.Substring(0, body.Length - 1) + ",\"format\":\"json\"}";
            return body;
        }

        public async Task<string> CompleteAsync(string system, string user, byte[] image, string imageMime, CancellationToken ct)
        {
            LastImageSent = false; LastImageNote = null;
            if (string.IsNullOrEmpty(Model)) throw new AiError("Chưa chọn model Ollama (vào Cài đặt AI).");
            if (image != null && !await SupportsVisionAsync(ct).ConfigureAwait(false))
            {
                LastImageNote = "Model " + Model + " không có vision — đã gửi chữ + thông tin shape thay ảnh.";
                image = null;
            }
            var (st, body) = await Send(HttpMethod.Post, "/api/chat", BuildChatBody(Model, system, user, image), _timeout, ct).ConfigureAwait(false);
            if (st == 404) throw new AiError("Ollama không có model " + Model + ".");
            if (st != 200) throw new AiError("Ollama trả về HTTP " + st + ".");
            LastImageSent = image != null;
            try
            {
                var msg = (MiniJson.Parse(body) as Dictionary<string, object>)?["message"] as Dictionary<string, object>;
                return StripThink(msg?["content"] as string ?? throw new AiError("Ollama trả về kết quả không đúng định dạng."));
            }
            catch (MiniJson.JsonException) { throw new AiError("Ollama trả về kết quả không đúng định dạng."); }
        }
    }

    /// <summary>Engine-side AI helper: strict prompts, strict parsing, short timeout; any failure → null so the engine uses rules.</summary>
    public sealed class AiAssist : IAiAssist, IAiMuc, IAiMucBatch, IAiQpn
    {
        readonly IChatModel _m;
        readonly ThreadLocal<string> _lastError = new ThreadLocal<string>();
        public string LastError { get => _lastError.Value; private set => _lastError.Value = value; }
        int _failures;

        readonly IChatModel _vision;
        readonly Func<byte[], byte[]> _shrink;
        int _visionFailures;

        /// <param name="visionModel">Same model with a longer timeout for image reading (local vision models are slow). Null = use <paramref name="model"/>.</param>
        /// <param name="shrink">Turns any picture into a PNG ≤ 1568 px (add-in side, System.Drawing). Null = send as is (png/jpeg only).</param>
        /// <param name="rules">Quy tắc (data\quy-tac.json) — prompt đọc QPN lấy từ đây. Null = mặc định.</param>
        public AiAssist(IChatModel model, IChatModel visionModel = null, Func<byte[], byte[]> shrink = null, QuyTac rules = null)
        { _m = model; _vision = visionModel ?? model; _shrink = shrink; Rules = rules ?? QuyTac.Default; }

        public QuyTac Rules { get; set; }

        string WithCustomRules(string systemPrompt)
        {
            if (Rules?.CustomRules == null || Rules.CustomRules.Count == 0) return systemPrompt;
            return systemPrompt + "\n\nQuy tắc bổ sung của người dùng:\n- " + string.Join("\n- ", Rules.CustomRules);
        }

        /// <summary>Đọc Model / Part name / Occur Date / SymptomText (nguyên văn cả khối) / Symptom trên ảnh phiếu QPN.</summary>
        public string ReadQpnFields(byte[] image, string mime) => Vision(image, mime, Rules.QpnFieldsPrompt);

        public string ReadQpnSymptom(byte[] image, string mime) => Vision(image, mime, Rules.QpnSymptomPrompt);

        string Vision(byte[] image, string mime, string userPrompt)
        {
            LastError = null;
            if (image == null || image.Length == 0) return null;
            if (_visionFailures >= 1) return null;
            try
            {
                if (_shrink != null) { image = _shrink(image); mime = "image/png"; }
                else if (mime != "image/png" && mime != "image/jpeg") return null;
                if (image == null) return null;
                var t = Task.Run(() => _vision.CompleteAsync(WithCustomRules(Rules.QpnSystemPrompt), userPrompt, image, mime, CancellationToken.None));
                var reply = t.GetAwaiter().GetResult();
                if (!_vision.LastImageSent) { Interlocked.Increment(ref _visionFailures); LastError = _vision.Provider + ": model " + _vision.Model + " không đọc được ảnh" + (string.IsNullOrEmpty(_vision.LastImageNote) ? "" : " (" + _vision.LastImageNote + ")") + " — không lấy được tên lỗi từ ảnh QPN."; return null; }
                return reply;
            }
            catch (AiError e) { Interlocked.Increment(ref _visionFailures); LastError = _vision.Provider + ": " + e.Message; return null; }
            catch (Exception e) { Interlocked.Increment(ref _visionFailures); LastError = _vision.Provider + ": lỗi " + e.GetType().Name; return null; }
        }

        string Ask(string system, string user)
        {
            LastError = null;
            if (_failures >= 2) { LastError = _m.Provider + " lỗi liên tiếp, bỏ qua AI cho phần còn lại của file."; return null; }
            try
            {
                var t = Task.Run(() => _m.CompleteAsync(system, user, null, null, CancellationToken.None));
                return t.GetAwaiter().GetResult();
            }
            catch (AiError e) { Interlocked.Increment(ref _failures); LastError = _m.Provider + ": " + e.Message; return null; }
            catch (Exception e) { Interlocked.Increment(ref _failures); LastError = _m.Provider + ": lỗi " + e.GetType().Name; return null; }
        }

        const string ProdSystem = "Bạn đọc nội dung 1 slide 'Cải tiến trong sản xuất' của báo cáo đối sách QC (tiếng Việt). " +
            "Chỉ trích ra 3 thông tin, KHÔNG viết lại nội dung khác. Trả về đúng 1 JSON: {\"loi\":\"tên lỗi ngắn, chữ thường, không có chữ 'lỗi'\",\"congdoan\":\"tên công đoạn ngắn, không có chữ 'công đoạn'\",\"ngay\":\"dd/mm/yyyy hoặc rỗng\"}. " +
            "Chỉ dùng từ có trong slide; không chắc thì để chuỗi rỗng.";

        public ProductionInfo ExtractProductionInfo(string slideText, string coverText, int index)
        {
            var reply = Ask(ProdSystem, "Bìa: " + coverText + "\n\nSlide cải tiến số " + index + ":\n" + slideText);
            if (reply == null) return null;
            var json = MiniJson.ExtractObject(reply);
            try
            {
                var d = MiniJson.Parse(json ?? "") as Dictionary<string, object>;
                if (d == null) { LastError = _m.Provider + ": trả lời không phải JSON."; return null; }
                string S(string k) => d.TryGetValue(k, out var v) ? (v as string)?.Trim() : null;
                var info = new ProductionInfo { Loi = S("loi"), CongDoan = S("congdoan"), Ngay = S("ngay") };
                // grounding: lỗi / công đoạn must appear in the slide or cover text, otherwise ignored
                var hay = Txt.Low(slideText + "\n" + coverText);
                if (info.Loi != null && !hay.Contains(Txt.Low(info.Loi))) info.Loi = null;
                if (info.CongDoan != null && !hay.Contains(Txt.Low(info.CongDoan))) info.CongDoan = null;
                return info;
            }
            catch (MiniJson.JsonException) { LastError = _m.Provider + ": trả lời không phải JSON hợp lệ."; return null; }
        }

        const string ClsSystem = "Phân loại 1 slide báo cáo đối sách QC vào mục: 1=Hiện trạng & nguyên nhân, 2=Xử lý tạm thời, 3=Cải tiến trong sản xuất, 4=Cải tiến/kiểm soát trong kiểm tra, 5=Hiệu quả & đối sách lâu dài, 0=không thuộc mục nào. Trả về đúng JSON {\"section\": số}.";

        const string MucSystem = "Phân loại 1 slide báo cáo đối sách QC (tiếng Việt) vào đúng 1 mục của mẫu: 2=Hiện trạng (phiếu QPN), 3=Nguyên nhân, " +
            "4=Xử lí tạm thời, 5=Đối sách cải tiến (cải tiến sản xuất, ảnh trước/sau), 6=Đối sách kiểm soát (kiểm soát/kiểm tra), " +
            "7=Hiệu quả cải tiến (bảng hiệu quả, quản lí về sau), 0=không rõ. Slide có cả hiện trạng và nguyên nhân thì chọn 2. Trả về đúng JSON {\"muc\": số}.";

        const string MucBatchSystem = "Phân loại nhiều slide báo cáo đối sách QC (tiếng Việt) vào đúng 1 mục của mẫu cho từng slide: " +
            "2=Hiện trạng (phiếu QPN), 3=Nguyên nhân, 4=Xử lí tạm thời, 5=Đối sách cải tiến (cải tiến sản xuất, ảnh trước/sau), " +
            "6=Đối sách kiểm soát (kiểm soát/kiểm tra), 7=Hiệu quả cải tiến (bảng hiệu quả, quản lí về sau). " +
            "Slide có cả hiện trạng và nguyên nhân thì chọn 2. " +
            "Trả về ĐÚNG 1 JSON dạng {\"slides\":[{\"id\":số_slide,\"muc\":số}, ...]}, không giải thích.";

        public Dictionary<int, int> ClassifyMucs(IList<KeyValuePair<int, string>> slides)
        {
            var result = new Dictionary<int, int>();
            if (slides == null || slides.Count == 0) return result;
            if (slides.Count == 1)
            {
                var single = ClassifyMuc(slides[0].Value);
                if (single == null && LastError != null) return null;
                if (single.HasValue) result[slides[0].Key] = single.Value;
                return result;
            }
            var allowed = new HashSet<int>(slides.Select(x => x.Key));
            var sb = new StringBuilder();
            foreach (var kv in slides)
                sb.Append("Slide #").Append(kv.Key).Append(":\n").Append(kv.Value ?? "").Append("\n\n");
            var reply = Ask(WithCustomRules(MucBatchSystem), sb.ToString().TrimEnd());
            if (reply == null) return null;
            try
            {
                var d = MiniJson.Parse(MiniJson.ExtractObject(reply) ?? "") as Dictionary<string, object>;
                if (d == null) { LastError = _m.Provider + ": trả lời không phải JSON hợp lệ."; return result; }
                if (d.TryGetValue("slides", out var so) && so is List<object> list)
                {
                    foreach (var item in list.OfType<Dictionary<string, object>>())
                    {
                        int id = item.TryGetValue("id", out var io) && io is double idd && idd == Math.Floor(idd) ? (int)idd
                            : item.TryGetValue("id", out var ios) && ios is string ids && int.TryParse(ids, out var pid) ? pid : 0;
                        int muc = item.TryGetValue("muc", out var mo) && mo is double md && md == Math.Floor(md) ? (int)md
                            : item.TryGetValue("muc", out var mos) && mos is string ms && int.TryParse(ms, out var pm) ? pm : 0;
                        if (allowed.Contains(id) && muc >= 2 && muc <= 7) result[id] = muc;
                    }
                    return result;
                }
                foreach (var kv in d)
                {
                    if (int.TryParse(kv.Key.TrimStart('#'), out var id) && allowed.Contains(id))
                    {
                        int muc = kv.Value is double md && md == Math.Floor(md) ? (int)md
                            : kv.Value is string ms && int.TryParse(ms, out var pm) ? pm : 0;
                        if (muc >= 2 && muc <= 7) result[id] = muc;
                    }
                }
                return result;
            }
            catch (MiniJson.JsonException) { LastError = _m.Provider + ": trả lời không phải JSON hợp lệ."; return result; }
        }

        public int? ClassifyMuc(string slideText)
        {
            var reply = Ask(WithCustomRules(MucSystem), slideText);
            if (reply == null) return null;
            try
            {
                var d = MiniJson.Parse(MiniJson.ExtractObject(reply) ?? "") as Dictionary<string, object>;
                if (d != null && d.TryGetValue("muc", out var v) && v is double n && n >= 2 && n <= 7 && n == Math.Floor(n)) return (int)n;
                return null;
            }
            catch (MiniJson.JsonException) { LastError = _m.Provider + ": trả lời không phải JSON hợp lệ."; return null; }
        }

        public int? ClassifySlide(string slideText)
        {
            var reply = Ask(WithCustomRules(ClsSystem), slideText);
            if (reply == null) return null;
            try
            {
                var d = MiniJson.Parse(MiniJson.ExtractObject(reply) ?? "") as Dictionary<string, object>;
                if (d != null && d.TryGetValue("section", out var v) && v is double n && n >= 1 && n <= 5 && n == Math.Floor(n)) return (int)n;
                return null;
            }
            catch (MiniJson.JsonException) { LastError = _m.Provider + ": trả lời không phải JSON hợp lệ."; return null; }
        }
    }
}
