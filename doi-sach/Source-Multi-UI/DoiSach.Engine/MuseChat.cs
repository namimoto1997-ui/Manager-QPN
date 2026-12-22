using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace DoiSach.Engine
{
    // Chỉ dùng cổng nội bộ. Không lấy URL từ cấu hình Ollama.
    public sealed class MuseChat : IChatModel
    {
        public const string Endpoint = "http://127.0.0.1:18610/v1";
        public const string Spark = "muse-spark";
        readonly string key;
        readonly string endpoint;
        readonly int timeout;
        readonly HttpClient client;
        public string Provider => "Muse2API";
        public string Model => Spark;
        public string BaseUrl => endpoint;
        public bool LastImageSent { get; private set; }
        public string LastImageNote => null;

        public static string NormalizeUrl(string address)
        {
            if (string.IsNullOrWhiteSpace(address)) return Endpoint;
            if (!Uri.TryCreate(address.Trim(), UriKind.Absolute, out var uri) ||
                (uri.Scheme != "http" && uri.Scheme != "https") ||
                uri.UserInfo.Length > 0 || uri.Query.Length > 0 || uri.Fragment.Length > 0)
                throw new AiError("Kiểm tra địa chỉ Muse2API (http:// hoặc https://).");
            var url = uri.AbsoluteUri.TrimEnd('/');
            foreach (var suffix in new[] { "/chat/completions", "/responses", "/models" })
                if (url.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
                    url = url.Substring(0, url.Length - suffix.Length);
            return url == uri.GetLeftPart(UriPartial.Authority) ? url + "/v1" : url;
        }

        public MuseChat(string apiKey, int seconds, HttpClient http = null)
            : this(apiKey, seconds, Endpoint, http) { }

        public MuseChat(string apiKey, int seconds, string baseUrl, HttpClient http = null)
        {
            endpoint = NormalizeUrl(baseUrl);
            if (string.IsNullOrWhiteSpace(apiKey)) throw new AiError("Cần nhập API key Muse2API trong Cài đặt AI.");
            key = apiKey.Trim();
            if (key.Any(char.IsWhiteSpace)) throw new AiError("API key Muse2API không được chứa khoảng trắng.");
            timeout = Math.Max(1, seconds);
            client = http ?? Http.Client;
        }

        async Task<string> Send(string path, string json, int seconds, CancellationToken ct)
        {
            using (var cancel = CancellationTokenSource.CreateLinkedTokenSource(ct))
            using (var req = new HttpRequestMessage(json == null ? HttpMethod.Get : HttpMethod.Post, endpoint + path))
            {
                cancel.CancelAfter(TimeSpan.FromSeconds(seconds));
                req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
                if (json != null) req.Content = new StringContent(json, Encoding.UTF8, "application/json");
                try
                {
                    using (var response = await client.SendAsync(req, cancel.Token).ConfigureAwait(false))
                    {
                        int code = (int)response.StatusCode;
                        if (code == 401 || code == 403) throw new AiError("Kiểm tra API key và quyền truy cập Muse2API.");
                        if (code == 429) throw new AiError("Muse2API đang giới hạn lượt gọi.");
                        if (code != 200) throw new AiError("Muse2API trả về HTTP " + code + ".");
                        return await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                    }
                }
                catch (OperationCanceledException) when (!ct.IsCancellationRequested)
                { throw new AiError("Muse2API quá thời gian chờ " + seconds + " giây."); }
                catch (HttpRequestException) { throw new AiError("Không kết nối được Muse2API ở " + endpoint + "."); }
            }
        }

        public async Task<List<string>> ListModelsAsync(CancellationToken ct)
        {
            var body = await Send("/models", null, 10, ct).ConfigureAwait(false);
            try { return XingchiChat.ParseModels(body).Where(id => id == Spark).ToList(); }
            catch (Exception e) when (e is AiError || e is KeyNotFoundException || e is MiniJson.JsonException)
            { throw new AiError("Danh sách model Muse2API không hợp lệ."); }
        }

        public async Task<string> CompleteAsync(string system, string user, byte[] image, string imageMime, CancellationToken ct)
        {
            LastImageSent = false;
            var json = XingchiChat.BuildChatBody(Model, system, user, image, imageMime);
            var body = await Send("/chat/completions", json, timeout, ct).ConfigureAwait(false);
            LastImageSent = image != null;
            try
            {
                var text = XingchiChat.ParseChatText(body);
                if (!string.IsNullOrWhiteSpace(text)) return text;
            }
            catch (Exception e) when (e is AiError || e is KeyNotFoundException || e is MiniJson.JsonException) { }
            throw new AiError("Muse2API trả lời rỗng hoặc sai định dạng.");
        }
    }
}
