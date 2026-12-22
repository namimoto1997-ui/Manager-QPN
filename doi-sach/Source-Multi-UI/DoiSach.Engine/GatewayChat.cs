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
    public sealed class GatewayChat : IChatModel
    {
        readonly HttpClient http;
        readonly string endpoint, key;
        readonly int timeout;
        readonly bool million;
        public string Provider { get; }
        public string Model { get; private set; }
        public bool LastImageSent { get; private set; }
        public string LastImageNote => null;

        public static string NormalizeUrl(string address)
        {
            if (!Uri.TryCreate(address?.Trim(), UriKind.Absolute, out var uri) || uri.Scheme != "https" ||
                uri.UserInfo.Length > 0 || uri.Query.Length > 0 || uri.Fragment.Length > 0)
                throw new AiError("Nhập địa chỉ API HTTPS của dịch vụ, không kèm khóa.");
            var url = uri.AbsoluteUri.TrimEnd('/');
            foreach (var suffix in new[] { "/chat/completions", "/responses", "/models" })
                if (url.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
                    url = url.Substring(0, url.Length - suffix.Length);
            return url == uri.GetLeftPart(UriPartial.Authority) ? url + "/v1" : url;
        }

        public GatewayChat(AiSettings settings, string apiKey, int seconds, HttpClient client = null)
        {
            endpoint = NormalizeUrl(settings.GatewayUrl);
            million = settings.UsesMillionPreset;
            Provider = settings.DisplayProvider;
            Model = settings.ActiveModel?.Trim();
            if (string.IsNullOrWhiteSpace(apiKey) || apiKey.Trim().Any(char.IsWhiteSpace))
                throw new AiError("Kiểm tra API key " + Provider + ".");
            key = apiKey.Trim();
            timeout = seconds;
            http = client ?? Http.Client;
        }

        async Task<string> Send(string route, string body, CancellationToken ct)
        {
            using (var request = new HttpRequestMessage(body == null ? HttpMethod.Get : HttpMethod.Post, endpoint + route))
            using (var limit = CancellationTokenSource.CreateLinkedTokenSource(ct))
            {
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
                if (body != null) request.Content = new StringContent(body, Encoding.UTF8, "application/json");
                limit.CancelAfter(TimeSpan.FromSeconds(body == null ? 15 : timeout));
                try
                {
                    using (var response = await http.SendAsync(request, limit.Token).ConfigureAwait(false))
                    {
                        var code = (int)response.StatusCode;
                        if ((code == 404 || code == 405) && route == "/responses") return null;
                        if (code == 401 || code == 403) throw new AiError("Khóa không hợp lệ hoặc thiếu quyền.");
                        if (!response.IsSuccessStatusCode) throw new AiError(Provider + " trả về HTTP " + code + ".");
                        return await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                    }
                }
                catch (OperationCanceledException) when (!ct.IsCancellationRequested) { throw new AiError("Hết thời gian chờ " + Provider + "."); }
                catch (HttpRequestException) { throw new AiError("Không kết nối được " + Provider + "."); }
            }
        }

        public async Task<List<string>> ListModelsAsync(CancellationToken ct)
        {
            var response = await Send("/models", null, ct).ConfigureAwait(false);
            try { return XingchiChat.ParseModels(response); }
            catch (Exception ex) when (ex is AiError || ex is KeyNotFoundException || ex is MiniJson.JsonException)
            { throw new AiError("Không đọc được danh sách model. Nhập tên model thủ công."); }
        }

        public async Task<string> PickModel(CancellationToken ct)
        {
            if (!string.IsNullOrWhiteSpace(Model)) return Model;
            var models = await ListModelsAsync(ct).ConfigureAwait(false);
            var selected = models.Where(m => m.StartsWith("gpt-", StringComparison.OrdinalIgnoreCase) &&
                !m.ToLowerInvariant().Contains("image") && !m.ToLowerInvariant().Contains("audio"))
                .OrderByDescending(m => m, StringComparer.OrdinalIgnoreCase).FirstOrDefault();
            if (selected == null && models.Count == 1) selected = models[0];
            return Model = selected ?? throw new AiError("Chọn một model hỗ trợ chữ và ảnh trong danh sách.");
        }

        public async Task<string> CompleteAsync(string system, string user, byte[] image, string mime, CancellationToken ct)
        {
            LastImageSent = false;
            if (million && image != null)
                throw new AiError("Cấu hình 100milionseek chỉ xử lý chữ. Kiểm tra thông tin trên ảnh QPN.");
            await PickModel(ct).ConfigureAwait(false);
            var response = million ? null : await Send("/responses", XingchiChat.BuildResponsesBody(Model, system, user, image, mime), ct).ConfigureAwait(false);
            bool chat = response == null;
            if (chat) response = await Send("/chat/completions", XingchiChat.BuildChatBody(Model, system, user, image, mime), ct).ConfigureAwait(false);
            LastImageSent = image != null;
            try
            {
                var text = chat ? XingchiChat.ParseChatText(response) : XingchiChat.ParseResponsesText(response);
                if (!string.IsNullOrWhiteSpace(text)) return text;
            }
            catch (Exception ex) when (ex is AiError || ex is KeyNotFoundException || ex is MiniJson.JsonException) { }
            throw new AiError(Provider + " trả về kết quả rỗng hoặc không đúng định dạng.");
        }
    }
}
