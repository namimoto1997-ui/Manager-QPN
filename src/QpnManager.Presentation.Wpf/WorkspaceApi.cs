using System.IO;
using System.Net.Http;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;

namespace QpnManager.Presentation.Wpf;

internal sealed class WorkspaceApi
{
    public required string Key { get; init; }
    public required string Url { get; init; }
    public required string Model { get; init; }
    private static readonly string FilePath = Path.Combine(Environment.GetFolderPath(
        Environment.SpecialFolder.LocalApplicationData), "QpnWorkspace", "ai.dpapi");

    public static WorkspaceApi? Load()
    {
        if (!File.Exists(FilePath)) return null;
        try
        {
            return JsonSerializer.Deserialize<WorkspaceApi>(ProtectedData.Unprotect(
                File.ReadAllBytes(FilePath), null, DataProtectionScope.CurrentUser));
        }
        catch (Exception ex) when (ex is CryptographicException or IOException or JsonException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    public void Save()
    {
        if (string.IsNullOrWhiteSpace(Key) || Key.Any(char.IsWhiteSpace) || string.IsNullOrWhiteSpace(Model))
            throw new ArgumentException("Nhập API key và tên model.");
        if (!Uri.TryCreate(Url, UriKind.Absolute, out var uri) ||
            !(uri.Scheme == "https" || (uri.Scheme == "http" && uri.IsLoopback)) ||
            uri.UserInfo.Length + uri.Query.Length + uri.Fragment.Length > 0)
            throw new ArgumentException("Dùng URL HTTPS hoặc HTTP trên localhost, không kèm khóa hay tham số.");
        var bytes = ProtectedData.Protect(JsonSerializer.SerializeToUtf8Bytes(this), null, DataProtectionScope.CurrentUser);
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        File.WriteAllBytes(FilePath + ".tmp", bytes);
        File.Move(FilePath + ".tmp", FilePath, true);
    }

    public static void Clear()
    {
        if (File.Exists(FilePath)) File.Delete(FilePath);
    }

    public async Task<string> AskAsync(string query, CancellationToken ct)
    {
        using var client = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false }) { Timeout = TimeSpan.FromSeconds(60) };
        client.DefaultRequestHeaders.Authorization = new("Bearer", Key);
        using var response = await client.PostAsJsonAsync(Url.TrimEnd('/') + "/chat/completions",
            new { model = Model, messages = new[] { new { role = "user", content = query } } }, ct);
        if (!response.IsSuccessStatusCode) return $"API trả về HTTP {(int)response.StatusCode}. Kiểm tra khóa, URL và model.";
        using var json = JsonDocument.Parse(await response.Content.ReadAsStreamAsync(ct));
        return json.RootElement.GetProperty("choices")[0].GetProperty("message").GetProperty("content").GetString() ?? "";
    }
}
