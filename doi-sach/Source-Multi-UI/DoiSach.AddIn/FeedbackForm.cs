using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Threading;
using System.Windows.Forms;
using DoiSach.Engine;

namespace DoiSach.AddIn
{
    /// <summary>"Góp ý sửa": ảnh chụp + mô tả → AI đề xuất sửa quy tắc → xem trước → Áp dụng / Hoàn tác.</summary>
    sealed class FeedbackForm : Form
    {
        const int MaxSide = 1568;
        readonly IChatModel _model;
        readonly IChatModel _vision;
        readonly FeedbackContext _ctx;
        readonly Action _rerun;
        readonly RuleStore _store = Env.Rules;
        readonly PictureBox _pic = new PictureBox { SizeMode = PictureBoxSizeMode.Zoom, BorderStyle = BorderStyle.FixedSingle, Dock = DockStyle.Fill, BackColor = SystemColors.ControlLight };
        readonly TextBox _text = new TextBox { Multiline = true, ScrollBars = ScrollBars.Vertical, Dock = DockStyle.Fill };
        readonly TextBox _preview = new TextBox { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, Dock = DockStyle.Fill };
        readonly CheckBox _rerunBox = new CheckBox { Text = "Áp dụng xong thì chạy lại chuẩn hóa cho file đang mở", AutoSize = true, Checked = true };
        readonly Button _send = new Button { Text = "Gửi AI đề xuất", AutoSize = true };
        readonly Button _apply = new Button { Text = "Áp dụng", AutoSize = true, Enabled = false };
        readonly Button _undo = new Button { Text = "Hoàn tác", AutoSize = true };
        readonly Label _status = new Label { Dock = DockStyle.Bottom, AutoSize = false, Height = 40, Padding = new Padding(4, 2, 4, 2) };
        public bool RerunRequested { get; private set; }
        byte[] _png;
        Proposal _proposal;
        CancellationTokenSource _cts;

        public FeedbackForm(IChatModel model, FeedbackContext ctx, Action rerun, IChatModel vision = null)
        {
            _model = model; _ctx = ctx; _rerun = rerun; _vision = vision;
            Text = "Góp ý sửa quy tắc — " + model.Provider + " / " + model.Model + (vision != null && vision.Model != model.Model ? " (ảnh: " + vision.Model + ")" : "");
            StartPosition = FormStartPosition.CenterParent; FormFit.Apply(this, 0.8, 0.85, 1000, 700); ShowInTaskbar = false; KeyPreview = true;
            Font = new Font("Segoe UI", 9.5f);

            var left = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 5 };
            left.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            left.RowStyles.Add(new RowStyle(SizeType.Percent, 55));
            left.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            left.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            left.RowStyles.Add(new RowStyle(SizeType.Percent, 45));
            left.Controls.Add(new Label { Text = "1. Ảnh chụp chỗ sai (Ctrl+V để dán, hoặc chọn file):", AutoSize = true, Dock = DockStyle.Fill, Padding = new Padding(0, 4, 0, 2) }, 0, 0);
            left.Controls.Add(_pic, 0, 1);
            var imgBar = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink };
            AddBtn(imgBar, "Dán ảnh (Ctrl+V)", PasteImage);
            AddBtn(imgBar, "Chọn file ảnh…", ChooseImage);
            AddBtn(imgBar, "Bỏ ảnh", () => { _png = null; _pic.Image = null; });
            left.Controls.Add(imgBar, 0, 2);
            left.Controls.Add(new Label { Text = "2. Chỗ nào sai, muốn sửa thế nào:", AutoSize = true, Dock = DockStyle.Fill, Padding = new Padding(0, 4, 0, 2) }, 0, 3);
            left.Controls.Add(_text, 0, 4);

            var right = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4 };
            right.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            right.RowStyles.Add(new RowStyle(SizeType.Percent, 30));
            right.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            right.RowStyles.Add(new RowStyle(SizeType.Percent, 70));
            right.Controls.Add(new Label { Text = "Ngữ cảnh gửi kèm (slide + shape đang chọn + rules.json):", AutoSize = true, Dock = DockStyle.Fill, Padding = new Padding(0, 4, 0, 2) }, 0, 0);
            right.Controls.Add(new TextBox { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, Dock = DockStyle.Fill, Text = (ctx?.ToPromptText() ?? "").Replace("\r\n", "\n").Replace("\n", "\r\n") }, 0, 1);
            right.Controls.Add(new Label { Text = "3. Đề xuất của AI (trước → sau). Chỉ lưu khi bấm Áp dụng:", AutoSize = true, Dock = DockStyle.Fill, Padding = new Padding(0, 4, 0, 2) }, 0, 2);
            right.Controls.Add(_preview, 0, 3);

            // Không đặt MinSize lúc tạo: SplitContainer còn rộng mặc định 150px → ném lỗi SplitterDistance.
            var split = new SplitContainer { Dock = DockStyle.Fill };
            Shown += (s0, e0) => FitSplit(split);
            Resize += (s0, e0) => { if (IsHandleCreated && Visible) FitSplit(split); };
            split.Panel1.Controls.Add(left); split.Panel2.Controls.Add(right);

            var bar = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = true, Padding = new Padding(4) };
            bar.Controls.Add(_send); bar.Controls.Add(_apply); bar.Controls.Add(_undo);
            AddBtn(bar, "Mở Quy tắc (sửa tay)", () => { using (var f = new RulesForm()) f.ShowDialog(this); });
            AddBtn(bar, "Đóng", Close);
            bar.Controls.Add(_rerunBox);
            _send.Click += async (s, e) => await Send();
            _apply.Click += (s, e) => Apply();
            _undo.Click += (s, e) => Undo();
            _undo.Enabled = _store.CanUndo;

            Controls.Add(split); Controls.Add(_status); Controls.Add(bar);
            KeyDown += (s, e) => { if (e.Control && e.KeyCode == Keys.V && !_text.Focused) { PasteImage(); e.Handled = true; } };
            FormClosing += (s, e) => _cts?.Cancel();
            _status.Text = "Ảnh chỉ được gửi nếu model nhận ảnh (vision); không thì chỉ gửi chữ + ngữ cảnh.";
        }

        /// <summary>Đặt MinSize + SplitterDistance luôn trong khoảng hợp lệ theo bề rộng hiện tại.</summary>
        static void FitSplit(SplitContainer split)
        {
            try
            {
                var (min1, min2, dist) = SplitLayout.Compute(split.Width, split.SplitterWidth, 300);
                split.Panel1MinSize = 0; split.Panel2MinSize = 0;
                split.SplitterDistance = dist;
                split.Panel1MinSize = min1; split.Panel2MinSize = min2;
            }
            catch { /* bố cục không quan trọng bằng việc mở được form */ }
        }

        static void AddBtn(FlowLayoutPanel p, string t, Action a)
        {
            var b = new Button { Text = t, AutoSize = true };
            b.Click += (s, e) => { try { a(); } catch (Exception ex) { MessageBox.Show(p.FindForm(), ex.Message, Env.Title); } };
            p.Controls.Add(b);
        }

        void PasteImage()
        {
            if (!Clipboard.ContainsImage()) { _status.Text = "Clipboard không có ảnh. Chụp màn hình (Win+Shift+S) rồi dán lại."; return; }
            SetImage(Clipboard.GetImage());
        }

        void ChooseImage()
        {
            using (var d = new OpenFileDialog { Filter = "Ảnh|*.png;*.jpg;*.jpeg;*.bmp" })
                if (d.ShowDialog(this) == DialogResult.OK)
                    using (var img = Image.FromFile(d.FileName)) SetImage(new Bitmap(img));
        }

        void SetImage(Image img)
        {
            using (var small = Shrink(img))
            using (var ms = new MemoryStream())
            {
                small.Save(ms, ImageFormat.Png);
                _png = ms.ToArray();
                _pic.Image = new Bitmap(small);
                _status.Text = "Ảnh " + small.Width + "×" + small.Height + " px (" + (_png.Length / 1024) + " KB).";
            }
        }

        /// <summary>Longest side ≤ 1568 px.</summary>
        static Bitmap Shrink(Image img)
        {
            double k = Math.Min(1.0, (double)MaxSide / Math.Max(img.Width, img.Height));
            int w = Math.Max(1, (int)Math.Round(img.Width * k)), h = Math.Max(1, (int)Math.Round(img.Height * k));
            var b = new Bitmap(w, h);
            using (var g = Graphics.FromImage(b))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.DrawImage(img, 0, 0, w, h);
            }
            return b;
        }

        async System.Threading.Tasks.Task Send()
        {
            if (_text.Text.Trim().Length == 0) { _status.Text = "Anh gõ cần sửa gì vào ô 2 trước (ảnh chỉ để tham khảo, em chỉ sửa đúng điều anh gõ)."; return; }
            _send.Enabled = _apply.Enabled = false; _proposal = null;
            try
            {
                var rp = Feedback.RuleBasedProposal(_text.Text, _store.Load());
                if (rp != null)
                {
                    _proposal = rp;
                    _preview.Text = rp.PreviewText().Replace("\r\n", "\n").Replace("\n", "\r\n");
                    _apply.Enabled = true;
                    _status.Text = "Góp ý về tên lỗi / QPN: xử lý bằng quy tắc. Bấm Áp dụng để lưu và chạy lại chuẩn hóa.";
                    _send.Enabled = true;
                    return;
                }
            }
            catch (Exception e) { Env.Log("feedback rule: " + e); }
            _preview.Text = "Đang hỏi " + _model.Provider + "…";
            _cts = new CancellationTokenSource();
            try
            {
                var current = _store.Load();
                var p = await Feedback.AskAsync(_model, _text.Text, _ctx, current, _png, "image/png", _cts.Token, _vision);
                p = Feedback.FilterRelevant(p, _text.Text, current);
                _proposal = p;
                _preview.Text = p.PreviewText().Replace("\r\n", "\n").Replace("\n", "\r\n");
                _apply.Enabled = p.Changes.Count > 0 && p.Result != null;
                _status.Text = _apply.Enabled ? "Xem lại rồi bấm Áp dụng để lưu." : Feedback.NoFitMessage;
            }
            catch (ProposalError e) { _preview.Text = "AI trả về đề xuất không hợp lệ — KHÔNG lưu gì.\r\n" + e.Message; }
            catch (AiError e) { _preview.Text = "Lỗi AI — KHÔNG lưu gì.\r\n" + e.Message + "\r\n\r\nAnh có thể bấm \"Mở Quy tắc (sửa tay)\"."; }
            catch (OperationCanceledException) { _preview.Text = "Đã hủy."; }
            catch (Exception e) { Env.Log("feedback: " + e); _preview.Text = "Lỗi: " + e.Message; }
            finally { _send.Enabled = true; }
        }

        void Apply()
        {
            if (_proposal?.Result == null) return;
            try
            {
                _store.Save(_proposal.Result); // validates + backs up the previous rules.json
                _apply.Enabled = false; _undo.Enabled = true;
                _status.Text = "Đã lưu quy tắc mới (bản cũ đã sao lưu, bấm Hoàn tác để quay lại).";
                if (_rerunBox.Checked) { RerunRequested = true; Close(); }
            }
            catch (Exception e) { _status.Text = "Không lưu được: " + e.Message; }
        }

        void Undo()
        {
            if (_store.Undo()) { _status.Text = "Đã hoàn tác về bộ quy tắc trước."; _undo.Enabled = _store.CanUndo; }
            else _status.Text = "Chưa có bản cũ để hoàn tác.";
        }
    }
}
