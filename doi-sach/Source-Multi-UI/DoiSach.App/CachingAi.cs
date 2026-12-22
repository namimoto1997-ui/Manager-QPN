using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using DoiSach.Engine;

namespace DoiSach.App
{
    /// <summary>Nhớ câu trả lời AI trong phiên làm việc: chuyển mục / chuẩn hóa lại không phải hỏi AI lại (máy ollama chạy CPU, chậm).</summary>
    public sealed class CachingAi : IAiAssist, IAiMuc, IAiMucBatch, IAiQpn
    {
        IAiAssist _ai;
        /// <summary>Đổi model/AiAssist mới mỗi lần chuẩn hóa (bộ đếm lỗi reset) nhưng giữ bộ nhớ câu trả lời.</summary>
        public IAiAssist Inner { get => _ai; set => _ai = value; }
        readonly Dictionary<string, object> _c = new Dictionary<string, object>();
        readonly System.Threading.ThreadLocal<string> _lastError = new System.Threading.ThreadLocal<string>();
        public CachingAi(IAiAssist ai) { _ai = ai; }
        public string LastError { get => _lastError.Value; private set => _lastError.Value = value; }

        T Get<T>(string key, Func<T> f)
        {
            lock (_c) if (_c.TryGetValue(key, out var v)) { LastError = null; return (T)v; }
            var r = f();
            LastError = _ai.LastError;
            if (r != null || LastError == null) lock (_c) _c[key] = r;   // không nhớ lỗi → lần sau thử lại
            return r;
        }

        public ProductionInfo ExtractProductionInfo(string slideText, string coverText, int index) =>
            Get("p|" + index + "|" + coverText + "|" + slideText, () => _ai.ExtractProductionInfo(slideText, coverText, index));

        public int? ClassifySlide(string slideText) => Get("c|" + slideText, () => _ai.ClassifySlide(slideText));

        public int? ClassifyMuc(string slideText) => Get("m|" + slideText, () => (_ai as IAiMuc)?.ClassifyMuc(slideText));

        public Dictionary<int, int> ClassifyMucs(IList<KeyValuePair<int, string>> slides)
        {
            var result = new Dictionary<int, int>();
            if (slides == null || slides.Count == 0) { LastError = null; return result; }
            var missing = new List<KeyValuePair<int, string>>();
            lock (_c)
            {
                foreach (var kv in slides)
                {
                    if (_c.TryGetValue("m|" + kv.Value, out var cached) && cached is int mv)
                        result[kv.Key] = mv;
                    else
                        missing.Add(kv);
                }
            }
            if (missing.Count == 0) { LastError = null; return result; }
            Dictionary<int, int> fresh = null;
            if (_ai is IAiMucBatch batch)
            {
                fresh = batch.ClassifyMucs(missing);
                LastError = _ai.LastError;
            }
            else if (_ai is IAiMuc single)
            {
                fresh = new Dictionary<int, int>();
                foreach (var kv in missing)
                {
                    var v = single.ClassifyMuc(kv.Value);
                    LastError = _ai.LastError;
                    if (v.HasValue) fresh[kv.Key] = v.Value;
                }
            }
            if (fresh == null) return result.Count > 0 ? result : null;
            var byId = new Dictionary<int, string>();
            foreach (var kv in missing) byId[kv.Key] = kv.Value;
            lock (_c)
            {
                foreach (var kv in fresh)
                {
                    result[kv.Key] = kv.Value;
                    if (byId.TryGetValue(kv.Key, out var txt))
                        _c["m|" + txt] = kv.Value;
                }
            }
            return result;
        }

        public string ReadQpnSymptom(byte[] image, string mime)
        {
            string h;
            using (var s = SHA256.Create()) h = Convert.ToBase64String(s.ComputeHash(image ?? new byte[0]));
            return Get("q|" + h, () => _ai.ReadQpnSymptom(image, mime));
        }

        public string ReadQpnFields(byte[] image, string mime)
        {
            string h;
            using (var s = SHA256.Create()) h = Convert.ToBase64String(s.ComputeHash(image ?? new byte[0]));
            return Get("f|" + h, () => (_ai as IAiQpn)?.ReadQpnFields(image, mime));
        }
    }
}
