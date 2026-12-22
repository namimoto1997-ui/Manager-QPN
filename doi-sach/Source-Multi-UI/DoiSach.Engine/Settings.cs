using System;
using System.IO;
using System.Text;

namespace DoiSach.Engine
{
    public interface IKeyProtector { byte[] Protect(byte[] plain); byte[] Unprotect(byte[] blob); }

    /// <summary>Xingchi key on disk, encrypted with the protector (DPAPI CurrentUser in the add-in). The key is never shown again or logged.</summary>
    public sealed class KeyStore
    {
        readonly IKeyProtector _p;
        public string FilePath { get; }
        public KeyStore(string dir, IKeyProtector p) : this(dir, p, "xingchi.key") { }
        KeyStore(string dir, IKeyProtector p, string name) { _p = p; FilePath = Path.Combine(dir, name); }
        public KeyStore Muse => new KeyStore(Path.GetDirectoryName(FilePath) ?? "", _p, "muse2api.key");

        // Khóa đã lưu chỉ sử dụng được với đúng dịch vụ và địa chỉ đã chọn.
        public KeyStore For(AiSettings settings)
        {
            if (settings.Provider == "muse2api") return Muse;
            if (settings.Provider == "xingchi") return this;
            if (!settings.IsGateway) throw new AiError("Dịch vụ không dùng API key.");
            using (var sha = System.Security.Cryptography.SHA256.Create())
            {
                var url = GatewayChat.NormalizeUrl(settings.GatewayUrl);
                var hash = BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(url))).Replace("-", "");
                return new KeyStore(Path.GetDirectoryName(FilePath) ?? "", _p, settings.Provider + "-" + hash + ".key");
            }
        }

        public bool HasKey => File.Exists(FilePath) && new FileInfo(FilePath).Length > 0;

        public void Save(string key)
        {
            if (string.IsNullOrWhiteSpace(key)) throw new ArgumentException("Key rỗng.");
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
            File.WriteAllBytes(FilePath, _p.Protect(Encoding.UTF8.GetBytes(key.Trim())));
        }

        /// <summary>Empty string when missing or unreadable (e.g. copied from another Windows account).</summary>
        public string Load()
        {
            try { return HasKey ? Encoding.UTF8.GetString(_p.Unprotect(File.ReadAllBytes(FilePath))) : ""; }
            catch { return ""; }
        }

        public void Delete() { try { if (File.Exists(FilePath)) File.Delete(FilePath); } catch { } }
    }

    public sealed class SettingsStore
    {
        public string FilePath { get; }
        public SettingsStore(string dir) { FilePath = Path.Combine(dir, "settings.json"); }
        public AiSettings Load() => File.Exists(FilePath) ? AiSettings.FromJson(File.ReadAllText(FilePath, Encoding.UTF8)) : new AiSettings();
        public void Save(AiSettings s)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
            File.WriteAllText(FilePath, MiniJson.Serialize(s.ToDict()), new UTF8Encoding(false));
        }
    }

    public static class AiFactory
    {
        /// <summary>Null when AI is off or not configured (engine then runs on rules only). note says why.</summary>
        public static IChatModel Create(AiSettings s, KeyStore keys, out string note)
        {
            note = null;
            if (!s.Enabled) { note = "AI đang tắt — chạy hoàn toàn bằng quy tắc."; return null; }
            try
            {
                if (s.IsGateway) return new GatewayChat(s, keys?.For(s).Load(), s.TimeoutSeconds);
                if (s.Provider == "muse2api")
                    return new MuseChat(keys?.Muse.Load(), s.TimeoutSeconds, s.MuseUrl);
                if (s.Provider == "ollama")
                {
                    if (string.IsNullOrWhiteSpace(s.OllamaModel)) { note = "Chưa chọn model Ollama — chạy bằng quy tắc."; return null; }
                    return new OllamaChat(s.OllamaUrl, s.OllamaModel, s.TimeoutSeconds);
                }
                var key = keys?.Load() ?? "";
                if (key.Length == 0) { note = "Chưa lưu API key Xingchi — chạy bằng quy tắc."; return null; }
                return new XingchiChat(key, s.XingchiModel, s.TimeoutSeconds);
            }
            catch (AiError e) { note = e.Message; return null; }
        }

        /// <summary>Model đọc ảnh (thời gian chờ dài vì model local chậm). Ollama: ô "Model đọc ảnh"; rỗng hoặc Xingchi = cùng model chữ.</summary>
        public static IChatModel CreateVision(AiSettings s, KeyStore keys, int minTimeoutSeconds = 180)
        {
            if (!s.Enabled) return null;
            var t = Math.Max(s.TimeoutSeconds, minTimeoutSeconds);
            try
            {
                if (s.IsGateway) return new GatewayChat(s, keys?.For(s).Load(), t);
                if (s.Provider == "muse2api")
                    return new MuseChat(keys?.Muse.Load(), t, s.MuseUrl);
                if (s.Provider == "ollama")
                {
                    var m = string.IsNullOrWhiteSpace(s.OllamaVisionModel) ? s.OllamaModel : s.OllamaVisionModel;
                    return string.IsNullOrWhiteSpace(m) ? null : new OllamaChat(s.OllamaUrl, m, t);
                }
                var key = keys?.Load() ?? "";
                return key.Length == 0 ? null : new XingchiChat(key, s.XingchiModel, t);
            }
            catch (AiError) { return null; }
        }
    }
}
