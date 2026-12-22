using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace DoiSach.App
{
    public sealed class RenderError : Exception { public RenderError(string m, Exception inner = null) : base(m, inner) { } }

    /// <summary>Xuất ảnh slide bằng PowerPoint (COM, chạy ẩn) trên 1 luồng STA riêng — giao diện không bị treo.</summary>
    public sealed class Renderer : IDisposable
    {
        readonly BlockingCollection<Action> _q = new BlockingCollection<Action>();
        readonly Thread _t;
        dynamic _app;
        bool _weStarted;

        public Renderer()
        {
            _t = new Thread(() => { foreach (var a in _q.GetConsumingEnumerable()) a(); }) { IsBackground = true, Name = "PowerPoint" };
            _t.SetApartmentState(ApartmentState.STA);
            _t.Start();
        }

        Task<T> Run<T>(Func<T> f, int timeoutSec)
        {
            var tcs = new TaskCompletionSource<T>();
            _q.Add(() => { try { tcs.TrySetResult(f()); } catch (Exception e) { tcs.TrySetException(e); } });
            return Task.WhenAny(tcs.Task, Task.Delay(TimeSpan.FromSeconds(timeoutSec))).ContinueWith(t =>
            {
                if (t.Result != tcs.Task) throw new RenderError("PowerPoint không phản hồi sau " + timeoutSec + " giây (preview tạm tắt, file vẫn chuẩn hóa/lưu được).");
                return tcs.Task.GetAwaiter().GetResult();
            });
        }

        dynamic App()
        {
            if (_app != null) return _app;
            var t = Type.GetTypeFromProgID("PowerPoint.Application");
            if (t == null) throw new RenderError("Máy chưa cài PowerPoint — không xuất được ảnh preview.");
            try { _app = Activator.CreateInstance(t); }
            catch (Exception e) { throw new RenderError("Không mở được PowerPoint (" + Hr(e) + ").", e); }
            try { _weStarted = (int)_app.Presentations.Count == 0; } catch { _weStarted = true; }
            return _app;
        }

        static string Hr(Exception e) => e is COMException c ? "mã 0x" + c.ErrorCode.ToString("X8") + (c.ErrorCode == unchecked((int)0x80004005) ? " E_FAIL — Office chưa kích hoạt hoặc PowerPoint đang bận" : "") : e.GetType().Name + ": " + e.Message;

        internal static T RetryBusy<T>(Func<T> action, Action<int> pause = null)
        {
            for (int attempt = 0; ; attempt++)
            {
                try { return action(); }
                catch (COMException e) when ((e.ErrorCode == unchecked((int)0x80010001) || e.ErrorCode == unchecked((int)0x8001010A)) && attempt < 5)
                {
                    (pause ?? Thread.Sleep)(200 * (attempt + 1));
                }
            }
        }

        /// <summary>Xuất slide (1-based; null = tất cả) ra PNG trong outDir. Trả về đường dẫn theo số slide.</summary>
        public Task<Dictionary<int, string>> ExportAsync(string pptx, string outDir, IList<int> only, int width = 1280, int timeoutSec = 180) => Run(() =>
        {
            Directory.CreateDirectory(outDir);
            var res = new Dictionary<int, string>();
            dynamic pres = null;
            try
            {
                var app = App();
                try { pres = RetryBusy(() => app.Presentations.Open(pptx, -1, 0, 0)); }   // ReadOnly, Untitled=false, WithWindow=false
                catch (Exception e) { throw new RenderError("PowerPoint không mở được file để xem trước (" + Hr(e) + ").", e); }
                float sw = (float)pres.PageSetup.SlideWidth, sh = (float)pres.PageSetup.SlideHeight;
                int h = (int)Math.Round(width * sh / sw);
                int n = (int)pres.Slides.Count;
                var list = only ?? BuildAll(n);
                foreach (var i in list)
                {
                    if (i < 1 || i > n) continue;
                    var f = Path.Combine(outDir, "s" + i.ToString("000") + "_" + DateTime.Now.Ticks + ".png");
                    try { RetryBusy(() => { pres.Slides.Item(i).Export(f, "PNG", width, h); return 0; }); res[i] = f; }
                    catch (Exception e) { throw new RenderError("Xuất ảnh slide " + i + " lỗi (" + Hr(e) + ").", e); }
                }
                return res;
            }
            finally
            {
                if (pres != null) { try { pres.Close(); } catch { } try { Marshal.FinalReleaseComObject(pres); } catch { } }
            }
        }, timeoutSec);

        static List<int> BuildAll(int n) { var l = new List<int>(); for (int i = 1; i <= n; i++) l.Add(i); return l; }

        public void Dispose()
        {
            var app = _app;
            if (app != null)
            {
                try
                {
                    Run(() =>
                    {
                        try { if (_weStarted && (int)app.Presentations.Count == 0) app.Quit(); } catch { }
                        try { Marshal.FinalReleaseComObject(app); } catch { }
                        return 0;
                    }, 10).Wait(12000);
                }
                catch { }
            }
            _q.CompleteAdding();
        }
    }
}
