using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using DoiSach.Engine;

namespace DoiSach.App
{
    static class Program
    {
        public const string Version = ChuanHoa.Version;

        /// <summary>Thư mục dữ liệu: cạnh exe (portable). Không ghi được thì %APPDATA%\ChuanHoaDoiSach.</summary>
        public static string DataDir { get; private set; }

        [STAThread]
        static void Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += (s, e) => ShowError(e.Exception);
            AppDomain.CurrentDomain.UnhandledException += (s, e) => { Log("Unhandled: " + e.ExceptionObject); };
            DataDir = PickDataDir();
            if (args.Length > 0 && (args[0] == "--selftest" || args[0] == "--selftest-muse"))
            {
                if (args.Length != 3) { Environment.ExitCode = 1; return; }
                SelfTest(args[1], args[2], args[0] == "--selftest-muse");
                return;
            }
            Log("Mở app " + Version);
            using (var f = new MainForm(args.Where(File.Exists).ToArray())) Application.Run(f);
        }

        /// <summary>Kiểm tra trên máy thật: chuẩn hóa (Muse2API khi yêu cầu) + xuất ảnh preview qua PowerPoint, ghi kết quả ra outDir\selftest.txt.</summary>
        static void SelfTest(string pptx, string outDir, bool muse)
        {
            Environment.ExitCode = 1;
            Directory.CreateDirectory(outDir);
            var sb = new StringBuilder();
            try
            {
                var o = Path.Combine(outDir, muse ? "muse_chuan-hoa.pptx" : "selftest_chuan-hoa.pptx");
                var rules = Rules111();
                if (RulesNote != null) sb.AppendLine(RulesNote);
                CachingAi ai = null;
                if (muse)
                {
                    var settings = LoadSettings();
                    if (!settings.Enabled || settings.Provider != "muse2api")
                        throw new InvalidOperationException("Bật Muse2API trong Cài đặt AI trước khi chạy.");
                    var inner = CreateAi(settings, out var note);
                    if (inner == null) throw new InvalidOperationException(note);
                    ai = new CachingAi(inner);
                    sb.AppendLine("Muse2API / " + MuseChat.Spark);
                }
                var r = new ChuanHoa(ai) { AiClassifyAll = muse, Rules = rules, ModelItems = ModelItems(),
                    Spelling = Spelling(), MqisCode = MqisFor(pptx) }.Run(pptx, o);
                sb.AppendLine(r.Summary());
                if (r.NotDoiSach) return;
                sb.AppendLine("AI phân loại " + r.Slides.Count(x => x.ByAi) + " slide. Nguồn QPN: " + r.Qpn?.Source);
                Environment.ExitCode = muse && r.AiErrors.Count > 0 ? 2 : rules.NormalizeCover && !r.CoverUpdated ? 3 : 0;
                sb.AppendLine("ten file chuan: " + r.SuggestedFileName);
                sb.AppendLine((rules.NormalizeCover && !r.CoverUpdated ? "normalize PARTIAL (bìa chưa chuẩn hóa): " : "normalize OK: ") + r.SlidesBefore + " -> " + r.SlidesAfter + " muc=" + string.Join(",", r.Slides.ConvertAll(x => x.Muc)));
                using (var rd = new Renderer())
                {
                    try
                    {
                        var t = rd.ExportAsync(o, Path.Combine(outDir, "png"), null, 960, 150);
                        var files = t.GetAwaiter().GetResult();
                        sb.AppendLine("render OK: " + files.Count + " png");
                    }
                    catch (Exception e) { sb.AppendLine("render FAIL: " + e.Message); }
                }
            }
            catch (Exception e) { sb.AppendLine("FAIL: " + e); }
            finally { File.WriteAllText(Path.Combine(outDir, muse ? "muse-test.txt" : "selftest.txt"), sb.ToString(), Encoding.UTF8); }
        }

        static string PickDataDir()
        {
            var exeDir = AppDomain.CurrentDomain.BaseDirectory;
            var d = Path.Combine(exeDir, "data");
            try
            {
                Directory.CreateDirectory(d);
                var probe = Path.Combine(d, ".probe");
                File.WriteAllText(probe, "ok"); File.Delete(probe);
                return d;
            }
            catch
            {
                d = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ChuanHoaDoiSach");
                Directory.CreateDirectory(d);
                return d;
            }
        }

        static readonly object LogLock = new object();
        public static void Log(string msg)
        {
            try
            {
                lock (LogLock)
                {
                    var p = Path.Combine(DataDir ?? Path.GetTempPath(), "log.txt");
                    if (File.Exists(p) && new FileInfo(p).Length > 2_000_000) File.Delete(p);
                    File.AppendAllText(p, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " " + msg + Environment.NewLine, Encoding.UTF8);
                }
            }
            catch { }
        }

        public static void ShowError(Exception e)
        {
            Log("Lỗi: " + e);
            try { MessageBox.Show("Có lỗi: " + e.Message + "\r\n\r\nApp vẫn chạy tiếp. Chi tiết ghi trong data\\log.txt.", "Chuẩn hóa Đối sách", MessageBoxButtons.OK, MessageBoxIcon.Warning); } catch { }
        }

        // ---------------- settings + rules
        public static AiSettings LoadSettings()
        {
            var st = new SettingsStore(DataDir);
            if (!File.Exists(st.FilePath))
            {
                var s = new AiSettings { Provider = "ollama", OllamaUrl = "http://192.168.103.20:11434", TimeoutSeconds = 90, Enabled = true };
                st.Save(s);
                return s;
            }
            return st.Load();
        }

        public static void SaveSettings(AiSettings s) => new SettingsStore(DataDir).Save(s);

        public static string SaveLocationPath => Path.Combine(DataDir, "save-location.json");
        public static SaveLocationConfig LoadSaveLocation() => new SaveLocationStore(DataDir).Load();
        public static void SaveSaveLocation(SaveLocationConfig cfg) => new SaveLocationStore(DataDir).Save(cfg);

        /// <summary>Bảng Model–Item (data\Bang-Model-Item.csv). Chưa có thì tạo từ bảng mặc định; anh sửa file để thêm model.</summary>
        public static System.Collections.Generic.IList<System.Collections.Generic.KeyValuePair<string, string>> ModelItems()
        {
            var f = Path.Combine(DataDir, Rules111().ModelItemFile);
            try
            {
                if (!File.Exists(f))
                {
                    var sb = new StringBuilder("Model,Item\r\n");
                    foreach (var kv in ModelItemTable.Default) sb.Append(kv.Key).Append(',').Append(kv.Value).Append("\r\n");
                    File.WriteAllText(f, sb.ToString(), new UTF8Encoding(true));
                }
                var t = ModelItemTable.LoadCsv(f);
                return t != null && t.Count > 0 ? t : ModelItemTable.Default;
            }
            catch (Exception e) { Log("Bang-Model-Item: " + e.Message); return ModelItemTable.Default; }
        }

        /// <summary>Từ điển sửa chính tả (data\chinh-ta.txt, mỗi dòng "sai => đúng"). Chỉ thay đúng từ trong từ điển.</summary>
        public static System.Collections.Generic.IList<System.Collections.Generic.KeyValuePair<string, string>> Spelling()
        {
            var f = Path.Combine(DataDir, Rules111().SpellingFile);
            try
            {
                if (!File.Exists(f)) File.WriteAllText(f, SpellDict.ToText(SpellDict.Default), new UTF8Encoding(true));
                return SpellDict.Parse(File.ReadAllText(f, Encoding.UTF8));
            }
            catch (Exception e) { Log("chinh-ta: " + e.Message); return SpellDict.Default; }
        }

        public static RuleStore Rules()
        {
            var rs = new RuleStore(DataDir);
            if (!File.Exists(rs.FilePath)) rs.Save(RuleSet.CreateDefault7());
            return rs;
        }

        static QuyTac _rules;
        public static string RulesNote;
        public static string RulesPath => Path.Combine(DataDir, "quy-tac.json");
        /// <summary>Toàn bộ quy tắc ở data\quy-tac.json (tạo mặc định lần đầu). Sửa file → mở lại app là áp dụng.</summary>
        public static QuyTac Rules111()
        {
            if (_rules == null)
            {
                _rules = QuyTac.LoadOrCreate(RulesPath, out RulesNote);
                if (RulesNote != null) Log(RulesNote);
            }
            return _rules;
        }

        public static QuyTac SaveRules(QuyTac rules)
        {
            QuyTac.Save(RulesPath, rules);
            _rules = rules;
            RulesNote = null;
            Log("Đã cập nhật quy-tac.json");
            return _rules;
        }

        // ---- mã MQIS lưu theo từng file (data\mqis.json: đường dẫn file gốc → mã)
        static Dictionary<string, string> _mqis;
        static string MqisPath => Path.Combine(DataDir, "mqis.json");
        public static string MqisFor(string file)
        {
            LoadMqis();
            return file != null && _mqis.TryGetValue(file, out var v) ? v : "";
        }
        public static void SaveMqis(string file, string code)
        {
            if (file == null) return;
            LoadMqis();
            if (string.IsNullOrWhiteSpace(code)) _mqis.Remove(file); else _mqis[file] = code.Trim();
            try { File.WriteAllText(MqisPath, MiniJson.Serialize(_mqis.ToDictionary(kv => kv.Key, kv => (object)kv.Value)), new UTF8Encoding(false)); }
            catch (Exception e) { Log("mqis.json: " + e.Message); }
        }
        static void LoadMqis()
        {
            if (_mqis != null) return;
            _mqis = new Dictionary<string, string>();
            try
            {
                if (!File.Exists(MqisPath)) return;
                var d = MiniJson.Parse(File.ReadAllText(MqisPath, Encoding.UTF8)) as Dictionary<string, object>;
                if (d != null) foreach (var kv in d) if (kv.Value is string v) _mqis[kv.Key] = v;
            }
            catch { }
        }

        /// <summary>Model chữ + model đọc ảnh (Gia 08/12). Null khi tắt AI.</summary>
        sealed class WindowsProtector : IKeyProtector
        {
            public byte[] Protect(byte[] data) => ProtectedData.Protect(data, null, DataProtectionScope.CurrentUser);
            public byte[] Unprotect(byte[] data) => ProtectedData.Unprotect(data, null, DataProtectionScope.CurrentUser);
        }

        public static KeyStore Keys => new KeyStore(DataDir, new WindowsProtector());

        public static IChatModel CreateChatModel(AiSettings s, out string note) => AiFactory.Create(s, Keys, out note);

        public static IAiAssist CreateAi(AiSettings s, out string note)
        {
            var text = AiFactory.Create(s, Keys, out note);
            if (text == null) return null;
            return new AiAssist(text, AiFactory.CreateVision(s, Keys, 300), ImageUtil.ToPngMax, Rules111());
        }
    }
}
