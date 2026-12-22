using System;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Forms;
using DoiSach.Engine;

[assembly: ComVisible(false)]

namespace DoiSach.AddIn
{
    // ---- Office interfaces declared locally (no PIA / Extensibility.dll needed) ----
    [ComImport, Guid("B65AD801-ABAF-11D0-BB8B-00A0C90F2744"), InterfaceType(ComInterfaceType.InterfaceIsDual)]
    public interface IDTExtensibility2
    {
        [DispId(1)] void OnConnection([MarshalAs(UnmanagedType.IDispatch)] object application, int connectMode, [MarshalAs(UnmanagedType.IDispatch)] object addInInst, [MarshalAs(UnmanagedType.SafeArray, SafeArraySubType = VarEnum.VT_VARIANT)] ref Array custom);
        [DispId(2)] void OnDisconnection(int removeMode, [MarshalAs(UnmanagedType.SafeArray, SafeArraySubType = VarEnum.VT_VARIANT)] ref Array custom);
        [DispId(3)] void OnAddInsUpdate([MarshalAs(UnmanagedType.SafeArray, SafeArraySubType = VarEnum.VT_VARIANT)] ref Array custom);
        [DispId(4)] void OnStartupComplete([MarshalAs(UnmanagedType.SafeArray, SafeArraySubType = VarEnum.VT_VARIANT)] ref Array custom);
        [DispId(5)] void OnBeginShutdown([MarshalAs(UnmanagedType.SafeArray, SafeArraySubType = VarEnum.VT_VARIANT)] ref Array custom);
    }

    [ComImport, Guid("000C0396-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsDual)]
    public interface IRibbonExtensibility
    {
        [DispId(1)] string GetCustomUI(string ribbonID);
    }

    sealed class DpapiProtector : IKeyProtector
    {
        static readonly byte[] Entropy = Encoding.UTF8.GetBytes("DoiSachAddin.xingchi.v1");
        public byte[] Protect(byte[] p) => ProtectedData.Protect(p, Entropy, DataProtectionScope.CurrentUser);
        public byte[] Unprotect(byte[] b) => ProtectedData.Unprotect(b, Entropy, DataProtectionScope.CurrentUser);
    }

    static class Env
    {
        public static string Dir => RuleStore.DefaultDir();
        /// <summary>Rules store resolved fresh on every use: shared file (Cài đặt → File quy tắc dùng chung) when reachable, else local.</summary>
        public static RuleStore Rules => OpenRules(out _);
        public static RuleStore OpenRules(out string warning)
        {
            string shared = "";
            try { shared = Settings.Load().SharedRulesPath; } catch { }
            var st = RuleStore.Resolve(shared, Dir, out warning);
            if (warning != null) Log(warning);
            return st;
        }
        public static SettingsStore Settings => new SettingsStore(Dir);
        public static KeyStore Keys => new KeyStore(Dir, new DpapiProtector());
        public const string Title = "Đối sách";

        /// <summary>Errors only — never keys, never slide content.</summary>
        public static void Log(string msg)
        {
            try
            {
                Directory.CreateDirectory(Dir);
                var f = Path.Combine(Dir, "log.txt");
                if (File.Exists(f) && new FileInfo(f).Length > 512 * 1024) File.Delete(f);
                File.AppendAllText(f, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + msg + Environment.NewLine, Encoding.UTF8);
            }
            catch { }
        }

        public static void Error(string what, Exception e)
        {
            Log(what + ": " + e);
            MessageBox.Show(what + ":\n" + e.Message, Title, MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    [ComVisible(true)]
    [Guid("4BA8E1B5-8EE0-40BE-80E4-D095697E6A07")]
    [ProgId("DoiSach.AddIn.Connect")]
    [ClassInterface(ClassInterfaceType.AutoDispatch)]
    public class Connect : IDTExtensibility2, IRibbonExtensibility
    {
        dynamic _app;

        public void OnConnection(object application, int connectMode, object addInInst, ref Array custom)
        {
            try { Env.Log("OnConnection, mode=" + connectMode); } catch { }
            _app = application;
        }
        public void OnDisconnection(int removeMode, ref Array custom) { _app = null; }
        public void OnAddInsUpdate(ref Array custom) { }
        public void OnStartupComplete(ref Array custom) { }
        public void OnBeginShutdown(ref Array custom) { }

        public string GetCustomUI(string ribbonID)
        {
            try { Env.Log("GetCustomUI " + ribbonID); } catch { }
            using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("DoiSach.AddIn.Ribbon.xml"))
            using (var r = new StreamReader(s, Encoding.UTF8))
                return r.ReadToEnd();
        }

        // ---- ribbon callbacks (Office passes IRibbonControl; we don't need it) ----
        public void OnRibbonLoad(object ribbon) { }

        public void OnNormalize(object control)
        {
            try { new Actions(_app).Normalize(null); }
            catch (Exception e) { Env.Error("Lỗi khi chuẩn hóa", e); }
        }

        public void OnRules(object control)
        {
            try { using (var f = new RulesForm()) f.ShowDialog(new PptOwner(_app)); }
            catch (Exception e) { Env.Error("Lỗi mở Quy tắc", e); }
        }

        public void OnFeedback(object control)
        {
            try { new Actions(_app).Feedback(); }
            catch (Exception e) { Env.Error("Lỗi Góp ý sửa", e); }
        }

        public void OnUndoRules(object control)
        {
            try
            {
                var st = Env.Rules;
                if (!st.CanUndo) { MessageBox.Show("Chưa có bản quy tắc cũ để hoàn tác.", Env.Title); return; }
                if (MessageBox.Show("Quay về bộ quy tắc trước lần lưu gần nhất?", Env.Title, MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
                st.Undo();
                MessageBox.Show("Đã hoàn tác quy tắc.", Env.Title);
            }
            catch (Exception e) { Env.Error("Lỗi hoàn tác", e); }
        }

        public void OnAiSettings(object control)
        {
            try { using (var f = new SettingsForm()) f.ShowDialog(new PptOwner(_app)); }
            catch (Exception e) { Env.Error("Lỗi Cài đặt AI", e); }
        }

        public void OnAbout(object control)
        {
            var v = Assembly.GetExecutingAssembly().GetName().Version;
            MessageBox.Show("Add-in Đối sách " + v + "\nChuẩn hóa báo cáo đối sách theo mẫu chuẩn (chạy offline bằng quy tắc; AI là tùy chọn).\n\nThư mục cài đặt/quy tắc: " + Env.Dir, Env.Title);
        }
    }

    /// <summary>Lets dialogs sit on top of the PowerPoint window.</summary>
    sealed class PptOwner : IWin32Window
    {
        public IntPtr Handle { get; }
        public PptOwner(dynamic app)
        {
            try { Handle = new IntPtr((int)app.HWND); } catch { Handle = IntPtr.Zero; }
        }
    }
}
