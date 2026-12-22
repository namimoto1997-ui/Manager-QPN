using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Forms;
using DoiSach.Engine;

namespace DoiSach.AddIn
{
    /// <summary>Everything that talks to PowerPoint (late bound, UI thread only).</summary>
    sealed class Actions
    {
        readonly dynamic _app;
        readonly IWin32Window _owner;
        public Actions(dynamic app) { _app = app; _owner = new PptOwner(app); }

        dynamic ActivePresentation()
        {
            try { if ((int)_app.Presentations.Count == 0) return null; return _app.ActivePresentation; }
            catch { return null; }
        }

        /// <summary>Normalize the active presentation (or <paramref name="forcedInput"/>). Returns the output path or null.</summary>
        public string Normalize(string forcedInput)
        {
            string input = forcedInput;
            if (input == null)
            {
                var pres = ActivePresentation();
                if (pres == null) { MessageBox.Show(_owner, "Anh mở file đối sách (.pptx) trước rồi bấm lại.", Env.Title); return null; }
                string path = pres.Path, full = pres.FullName;
                if (string.IsNullOrEmpty(path))
                {
                    MessageBox.Show(_owner, "File chưa được lưu. Anh lưu file thành .pptx trước rồi bấm lại.", Env.Title); return null;
                }
                if ((int)pres.Saved == 0)
                {
                    var a = MessageBox.Show(_owner, "File có thay đổi chưa lưu. Lưu file rồi chuẩn hóa?\n(Có = lưu rồi chạy, Không = chạy trên bản đã lưu trước đó)", Env.Title, MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
                    if (a == DialogResult.Cancel) return null;
                    if (a == DialogResult.Yes) pres.Save();
                }
                if (!full.EndsWith(".pptx", StringComparison.OrdinalIgnoreCase))
                {
                    MessageBox.Show(_owner, "Chỉ chuẩn hóa được file .pptx (file đang mở: " + Path.GetFileName(full) + ").\nAnh lưu lại dạng .pptx rồi bấm lại.", Env.Title); return null;
                }
                input = full;
                // Re-running on an output file: offer to start from the original instead.
                var m = Regex.Match(Path.GetFileNameWithoutExtension(full), @"^(.*)_theo-mau( \(\d+\))?$");
                if (m.Success)
                {
                    var orig = Path.Combine(path, m.Groups[1].Value + ".pptx");
                    if (File.Exists(orig) && MessageBox.Show(_owner, "Đây là file đã chuẩn hóa. Chạy lại từ file gốc " + Path.GetFileName(orig) + "?\n(Không = chuẩn hóa tiếp chính file này)", Env.Title, MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
                        input = orig;
                }
            }

            var output = Normalizer.OutputPathFor(input);
            var rules = Env.OpenRules(out var sharedWarn).Load(out var ruleWarn);
            if (sharedWarn != null) ruleWarn = ruleWarn == null ? sharedWarn : sharedWarn + "\n" + ruleWarn;
            var settings = Env.Settings.Load();
            var model = AiFactory.Create(settings, Env.Keys, out var aiNote);
            IChatModel vision = null;
            if (model != null)
            {
                vision = AiFactory.CreateVision(settings, Env.Keys, 180); // model đọc ảnh riêng (qwen2.5vl), máy local chậm ~2 phút/ảnh
            }
            var ai = model == null ? null : new AiAssist(model, vision, ImageUtil.ToPngMax);

            NormalizeResult res = null; Exception err = null;
            Progress.Run(_owner, "Đang chuẩn hóa " + Path.GetFileName(input) + (ai != null ? " (có AI " + model.Provider + ")" : "") + "…", () =>
            {
                try { res = new Normalizer(rules, ai).Run(input, output); }
                catch (Exception e) { err = e; }
            });
            if (err != null) { Env.Error("Không chuẩn hóa được " + Path.GetFileName(input), err); return null; }

            var sb = new StringBuilder();
            if (res.NotDoiSach) { MessageBox.Show(_owner, res.Summary(), Env.Title, MessageBoxButtons.OK, MessageBoxIcon.Information); return null; }
            sb.AppendLine("Đã tạo file mới: " + Path.GetFileName(output));
            sb.AppendLine("(File gốc giữ nguyên: " + Path.GetFileName(input) + ")");
            sb.AppendLine();
            if (ruleWarn != null) sb.AppendLine("Lưu ý: " + ruleWarn).AppendLine();
            if (ai == null && settings.Enabled && aiNote != null) sb.AppendLine("AI: " + aiNote).AppendLine();
            sb.Append(res.Summary());

            try { _app.Presentations.Open(output); }
            catch (Exception e) { Env.Log("open output: " + e.Message); sb.AppendLine().AppendLine("Không tự mở được file mới, anh mở tay: " + output); }
            SummaryForm.Show(_owner, sb.ToString());
            return output;
        }

        // ------------------------------------------------------------------ Góp ý sửa
        public void Feedback()
        {
            var settings = Env.Settings.Load();
            var model = AiFactory.Create(settings, Env.Keys, out var note);
            if (model == null)
            {
                MessageBox.Show(_owner, "Chưa dùng được AI (" + note + ")\nEm mở form Quy tắc để anh sửa tay. Muốn dùng AI: tab Đối sách → Cài đặt AI.", Env.Title);
                using (var rf = new RulesForm()) rf.ShowDialog(_owner);
                return;
            }
            var ctx = CaptureContext();
            bool rerun;
            var vision = AiFactory.CreateVision(settings, Env.Keys, 180);
            using (var f = new FeedbackForm(model, ctx, null, vision)) { f.ShowDialog(_owner); rerun = f.RerunRequested; }
            if (rerun) RerunOnActive();
        }

        void RerunOnActive()
        {
            try { Normalize(null); } catch (Exception e) { Env.Error("Lỗi khi chạy lại", e); }
        }

        FeedbackContext CaptureContext()
        {
            var ctx = new FeedbackContext();
            try
            {
                var pres = ActivePresentation();
                if (pres == null) return ctx;
                ctx.FileName = (string)pres.Name;
                dynamic win = _app.ActiveWindow;
                dynamic slide = win.View.Slide;
                ctx.SlideIndex = (int)slide.SlideIndex;
                var sb = new StringBuilder();
                foreach (dynamic sh in slide.Shapes)
                {
                    var t = ShapeText(sh);
                    if (t.Length > 0) sb.AppendLine("[" + (string)sh.Name + "] " + t);
                }
                ctx.SlideText = sb.ToString();
                dynamic sel = win.Selection;
                int type = (int)sel.Type; // ppSelectionShapes = 2, ppSelectionText = 3
                if (type == 2 || type == 3)
                    foreach (dynamic sh in sel.ShapeRange) ctx.SelectedShapes.Add(Describe(sh));
            }
            catch (Exception e) { Env.Log("context: " + e.Message); }
            return ctx;
        }

        static string ShapeText(dynamic sh)
        {
            try
            {
                if ((int)sh.HasTextFrame != 0 && (int)sh.TextFrame.HasText != 0)
                    return ((string)sh.TextFrame.TextRange.Text).Replace("\r", " / ").Trim();
            }
            catch { }
            return "";
        }

        static string Describe(dynamic sh)
        {
            const double PtPerCm = 72 / 2.54;
            var sb = new StringBuilder();
            sb.Append((string)sh.Name);
            try
            {
                sb.AppendFormat(" — x {0:0.0} cm, y {1:0.0} cm, rộng {2:0.0} cm, cao {3:0.0} cm",
                    (double)sh.Left / PtPerCm, (double)sh.Top / PtPerCm, (double)sh.Width / PtPerCm, (double)sh.Height / PtPerCm);
            }
            catch { }
            var t = ShapeText(sh);
            if (t.Length > 0)
            {
                sb.Append(" — \"" + (t.Length > 300 ? t.Substring(0, 300) + "…" : t) + "\"");
                try
                {
                    dynamic font = sh.TextFrame.TextRange.Font;
                    sb.AppendFormat(" ({0} {1:0.#} pt{2}, màu {3:X6})", (string)font.Name, (double)font.Size, (int)font.Bold != 0 ? " đậm" : "", Rgb((int)font.Color.RGB));
                }
                catch { }
            }
            return sb.ToString();
        }

        static int Rgb(int bgr) => ((bgr & 0xFF) << 16) | (bgr & 0xFF00) | ((bgr >> 16) & 0xFF);
    }

    /// <summary>Modal "working…" box while background work runs (PowerPoint objects are never touched off the UI thread).</summary>
    static class Progress
    {
        public static void Run(IWin32Window owner, string text, Action work)
        {
            using (var f = new Form { Text = Env.Title, Width = 460, Height = 130, FormBorderStyle = FormBorderStyle.FixedDialog, StartPosition = FormStartPosition.CenterParent, ControlBox = false, ShowInTaskbar = false })
            {
                var lbl = new Label { Text = text, Dock = DockStyle.Top, Height = 40, Padding = new Padding(10, 10, 10, 0), AutoEllipsis = true };
                var bar = new ProgressBar { Style = ProgressBarStyle.Marquee, Dock = DockStyle.Top, Height = 22 };
                f.Controls.Add(bar); f.Controls.Add(lbl);
                f.Shown += (s, e) => Task.Run(work).ContinueWith(_ => f.BeginInvoke(new Action(f.Close)));
                f.ShowDialog(owner);
            }
        }

        public static async Task<T> RunAsync<T>(Func<Task<T>> work) => await work().ConfigureAwait(true);
    }

    static class SummaryForm
    {
        public static void Show(IWin32Window owner, string text)
        {
            using (var f = new Form { Text = Env.Title + " — kết quả", Width = 720, Height = 520, StartPosition = FormStartPosition.CenterParent, ShowInTaskbar = false, MinimizeBox = false })
            {
                var tb = new TextBox { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Both, Dock = DockStyle.Fill, Text = text.Replace("\r\n", "\n").Replace("\n", "\r\n"), Font = new System.Drawing.Font("Segoe UI", 10), WordWrap = true };
                var ok = new Button { Text = "Đóng", Dock = DockStyle.Bottom, Height = 32, DialogResult = DialogResult.OK };
                f.Controls.Add(tb); f.Controls.Add(ok); f.AcceptButton = ok;
                f.Shown += (s, e) => tb.Select(0, 0);
                f.ShowDialog(owner);
            }
        }
    }
}
