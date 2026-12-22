using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using DoiSach.Engine;

namespace DoiSach.App
{
    public sealed partial class MainForm : Form
    {
        // ---------------- state
        string _orig;                 // file gốc (không bao giờ ghi vào)
        string _base;                 // bản chuẩn hóa (chưa sửa chữ)
        string _work;                 // bản chuẩn hóa + chữ anh sửa = bản đang xem / sẽ lưu
        string _savedPath, _savedWork;
        NormalizeResult _res;
        readonly Dictionary<int, int> _override = new Dictionary<int, int>();                 // slide gốc → mục anh chọn
        readonly Dictionary<(string part, string id), string> _edits = new Dictionary<(string, string), string>();
        readonly Dictionary<int, Image> _img = new Dictionary<int, Image>();                   // slide (file sau) → ảnh preview
        readonly string _tmp = Path.Combine(Path.GetTempPath(), "ChuanHoaDoiSach", Guid.NewGuid().ToString("N").Substring(0, 8));
        int _ver;
        Renderer _render;
        bool _previewOff;              // PowerPoint lỗi → không thử lại liên tục
        string _previewError;
        CachingAi _ai;
        AiSettings _settings;
        SaveLocationConfig _saveLoc;
        QuyTac _rules;
        string _modelOverride, _loiOverride, _customFileName;
        bool _syncingFields;
        bool _busy, _syncing;
        int _cur;                      // slide đang xem (file sau)

        // ---------------- controls
        readonly ToolStrip _bar = new ToolStrip { GripStyle = ToolStripGripStyle.Hidden, Padding = new Padding(6, 4, 6, 4) };
        readonly ToolStripButton _bAdd = new ToolStripButton("Mở PPTX");
        readonly ToolStripButton _bBatch = new ToolStripButton("Xử lý hàng loạt");
        readonly ToolStripButton _bRun = new ToolStripButton("Chuẩn hóa") { Enabled = false };
        readonly ToolStripButton _bSave = new ToolStripButton("Lưu bản mới") { Enabled = false };
        readonly ToolStripButton _bOpenResult = new ToolStripButton("Mở file kết quả") { Enabled = false };
        readonly ToolStripButton _bSaveLoc = new ToolStripButton("Vị trí lưu");
        readonly ToolStripButton _bSet = new ToolStripButton("Cài đặt AI…");
        readonly ToolStripButton _bReport = new ToolStripButton("Xem kết quả") { Enabled = false };
        readonly ToolStripButton _bRetryPreview = new ToolStripButton("Thử lại xem trước") { Visible = false };
        readonly ToolStripLabel _file = new ToolStripLabel("Chưa chọn file");
        readonly ListView _strip = new ListView { View = View.LargeIcon, MultiSelect = true, HideSelection = false, Dock = DockStyle.Fill };
        readonly ImageList _thumbs = new ImageList { ImageSize = new Size(160, 90), ColorDepth = ColorDepth.Depth24Bit };
        readonly PictureBox _big = new PictureBox { Dock = DockStyle.Fill, SizeMode = PictureBoxSizeMode.Zoom, BackColor = Color.FromArgb(60, 60, 60) };
        readonly Label _bigNote = new Label { Dock = DockStyle.Top, Height = 0, ForeColor = Color.White, BackColor = Color.FromArgb(150, 40, 40), Padding = new Padding(6), AutoSize = false };
        readonly Label _bigCap = new Label { Dock = DockStyle.Bottom, Height = 26, TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(6, 0, 0, 0) };
        readonly ListBox _tabs = new ListBox { Dock = DockStyle.Fill, IntegralHeight = false, BorderStyle = BorderStyle.None, DrawMode = DrawMode.OwnerDrawFixed };
        readonly ListBox _slides = new ListBox { Dock = DockStyle.Top, Height = 110, IntegralHeight = false };
        readonly ComboBox _moveTo = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 210 };
        readonly Button _bMove = new Button { Text = "Chuyển", AutoSize = true };
        readonly FlowLayoutPanel _editors = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true };
        readonly Button _bApply = new Button { Text = "Cập nhật bản xem trước", AutoSize = true, Enabled = false };
        readonly Label _editNote = new Label { AutoSize = true, ForeColor = Theme.Muted, Padding = new Padding(4, 7, 0, 0) };
        readonly Panel _tabBody = new Panel { Dock = DockStyle.Fill };
        readonly TextBox _tbModel = new TextBox { Width = 150 };
        readonly TextBox _tbLoi = new TextBox { Width = 330 };
        readonly TextBox _tbMqis = new TextBox { Width = 170 };
        readonly TextBox _tbDate = new TextBox { Width = 100 };
        readonly TextBox _tbFileName = new TextBox { Width = 220 };
        readonly Button _bAutoName = new Button { Text = "Theo quy tắc", AutoSize = true };
        readonly TextBox _tbRuleNote = new TextBox { Multiline = true, ScrollBars = ScrollBars.Vertical, AcceptsReturn = true, WordWrap = true };
        readonly Button _bApplyRule = new Button { Text = "Sửa quy tắc", AutoSize = true };
        readonly Label _filePreview = new Label { AutoSize = true, ForeColor = Theme.Muted, Padding = new Padding(8, 6, 0, 0) };
        readonly ToolTip _filePreviewTip = new ToolTip();
        readonly StatusStrip _sb = new StatusStrip();
        readonly ToolStripStatusLabel _status = new ToolStripStatusLabel("Sẵn sàng") { Spring = true, TextAlign = ContentAlignment.MiddleLeft };
        readonly ToolStripProgressBar _prog = new ToolStripProgressBar { Style = ProgressBarStyle.Marquee, Visible = false, Width = 120 };

        public MainForm(string[] startFiles)
        {
            Text = "Chuẩn hóa Đối sách " + Program.Version;
            StartPosition = FormStartPosition.CenterScreen;
            Font = new Font("Segoe UI", 9.5f);
            AutoScaleMode = AutoScaleMode.None;
            MinimumSize = new Size(960, 600);
            Size = new Size(Math.Min(1460, Screen.PrimaryScreen.WorkingArea.Width), Math.Min(880, Screen.PrimaryScreen.WorkingArea.Height));
            _settings = Program.LoadSettings();
            _saveLoc = Program.LoadSaveLocation();
            _rules = Program.Rules111();
            _ai = new CachingAi(null);

            _bBatch.Click += (s, e) => OpenBatch(Array.Empty<string>());
            _bAdd.Click += (s, e) => PickFile();
            _bRun.Click += async (s, e) => await Normalize(true);
            _bSave.Click += (s, e) => SaveAs();
            _bOpenResult.Click += (s, e) => OpenResult();
            _bSaveLoc.Click += (s, e) => EditSaveLocation();
            _bSet.Click += (s, e) => EditSettings();
            _bReport.Click += (s, e) => { if (_res != null) MessageBox.Show(this, _res.Summary(), "Kết quả chuẩn hóa", MessageBoxButtons.OK, MessageBoxIcon.Information); };
            UpdateAiButton();
            UpdateSaveLocButton();

            _sb.Items.Add(_status); _sb.Items.Add(_prog);

            // left: strip + big slide
            _strip.LargeImageList = _thumbs;
            _strip.SelectedIndexChanged += (s, e) => { if (!_syncing && _strip.FocusedItem != null && _strip.FocusedItem.Selected) ShowSlide((int)_strip.FocusedItem.Tag, true); };
            for (int m = 1; m <= 7; m++) _tabs.Items.Add(_rules.TabNames[m]);
            _tabs.SelectedIndex = 0;
            _tabs.SelectedIndexChanged += (s, e) => { if (!_syncing) TabChanged(); };
            for (int m = 2; m <= 7; m++) _moveTo.Items.Add(_rules.TabNames[m]);
            _bMove.Click += async (s, e) => await MoveSlide();
            _slides.SelectedIndexChanged += (s, e) => { if (!_syncing && _slides.SelectedItem is SlideItem it) ShowSlide(it.S.OutIndex, false); };
            _bApply.Click += async (s, e) => await ApplyEdits();
            _bRetryPreview.Click += async (s, e) => { if (_work == null || _busy) return; _previewOff = false; await RenderAll(); };

            BuildWorkspace();
            _tbMqis.TextChanged += (o, e) => { if (!_syncingFields) { Program.SaveMqis(_orig, _tbMqis.Text); UpdateFilePreview(); } };
            _tbModel.TextChanged += (o, e) => { if (!_syncingFields) UpdateFilePreview(); };
            _tbLoi.TextChanged += (o, e) => { if (!_syncingFields) UpdateFilePreview(); };
            _tbDate.TextChanged += (o, e) => { if (!_syncingFields) UpdateFilePreview(); };
            _tbModel.Leave += async (o, e) => await ApplyModelLoi();
            _tbLoi.Leave += async (o, e) => await ApplyModelLoi();
            _tbModel.KeyDown += (o, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; _tbMqis.Focus(); } };
            _tbMqis.KeyDown += (o, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; _tbDate.Focus(); } };
            _tbDate.KeyDown += (o, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; _tbLoi.Focus(); } };
            _tbLoi.KeyDown += (o, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; _tbFileName.Focus(); } };
            _tbFileName.TextChanged += (o, e) => { if (!_syncingFields) OnFileNameEdited(); };
            _tbFileName.Leave += (o, e) => CommitFileNameEdit();
            _tbFileName.KeyDown += (o, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; CommitFileNameEdit(); } };
            _bAutoName.Click += (s, e) => ApplyRuleFileName();
            _bApplyRule.Click += async (s, e) => await ApplyRuleEditFromButton();
            _tbRuleNote.TextChanged += (o, e) =>
            {
                if (_busy) return;
                bool hasRule = _tbRuleNote.Text.Trim().Length > 0;
                _bApply.Enabled = _res != null && (_editors.Controls.Count > 0 || hasRule);
                if (hasRule) _editNote.Text = "Có yêu cầu quy tắc mới — bấm Enter hoặc \"Sửa quy tắc\" để AI cập nhật.";
            };
            _tbRuleNote.KeyDown += (o, e) =>
            {
                if (e.KeyCode == Keys.Enter && !e.Shift)
                {
                    e.SuppressKeyPress = true;
                    _bApplyRule.PerformClick();
                }
            };
            UpdateFilePreview();
            AllowDrop = true;
            DragEnter += (s, e) => { if (!_busy && e.Data.GetDataPresent(DataFormats.FileDrop)) e.Effect = DragDropEffects.Copy; };
            DragDrop += (s, e) => AddFiles(e.Data.GetData(DataFormats.FileDrop) as string[]);

            Shown += (s, e) =>
            {
                AddFiles(startFiles);
            };
            FormClosing += (s, e) => { if (_busy && MessageBox.Show(this, "Đang chạy, thoát luôn?", Text, MessageBoxButtons.YesNo) == DialogResult.No) e.Cancel = true; };
            FormClosed += (s, e) => { try { _render?.Dispose(); } catch { } try { _filePreviewTip.Dispose(); } catch { } try { Directory.Delete(_tmp, true); } catch { } };
        }

        sealed class SlideItem
        {
            public SlideMuc S;
            public override string ToString() => "Slide " + S.OutIndex + " — " + (S.Title.Length > 0 ? S.Title : "(không có tiêu đề)") +
                (S.ByUser ? "  [thủ công]" : S.ByAi ? "  [AI" + (S.RuleMuc != 0 && S.RuleMuc != S.Muc ? ", quy tắc: mục " + S.RuleMuc : "") + "]" : "  [quy tắc]");
        }

        string AiLabel => _settings.DisplayProvider + " / " + _settings.ActiveModel;
        void UpdateAiButton()
        {
            _bSet.Text = _settings.Enabled ? "Cài đặt AI  ·  Bật" : "Cài đặt AI  ·  Tắt";
            _bSet.ToolTipText = "Cài đặt AI · " + (_settings.Enabled ? AiLabel : "Chỉ dùng quy tắc");
            _aiInfo.Text = _settings.Enabled ? AiLabel : "Chỉ dùng quy tắc";
        }

        void UpdateSaveLocButton()
        {
            _bSaveLoc.Text = _saveLoc.Enabled ? "Vị trí lưu  ·  Bật" : "Vị trí lưu";
            _bSaveLoc.BackColor = _saveLoc.Enabled ? Theme.Tint : Theme.Surface;
            if (!_saveLoc.Enabled)
            {
                _bSaveLoc.ToolTipText = "Thiết lập vị trí lưu tự động theo tên Model và Tháng (đang tắt)";
                return;
            }
            var rootDesc = string.IsNullOrWhiteSpace(_saveLoc.RootDir) ? "Thư mục file gốc" : _saveLoc.RootDir;
            _bSaveLoc.ToolTipText = "Vị trí lưu: " + rootDesc + " (" + SaveLocationStructureLabel(_saveLoc) + ", " + _saveLoc.MonthFormat + ")";
        }

        static string SaveLocationStructureLabel(SaveLocationConfig cfg)
        {
            switch (SaveLocationConfig.NormalizeStructure(cfg?.FolderStructure))
            {
                case SaveLocationConfig.StructMonthModel: return "Tháng \\ Model";
                case SaveLocationConfig.StructModelOnly: return "Chỉ theo Model";
                case SaveLocationConfig.StructMonthOnly: return "Chỉ theo Tháng";
                case SaveLocationConfig.StructCustom: return string.IsNullOrWhiteSpace(cfg?.CustomPattern) ? "{model}\\{month}" : cfg.CustomPattern;
                default: return "Model \\ Tháng";
            }
        }

        void Busy(bool on, string msg)
        {
            _busy = on; _prog.Visible = on; if (msg != null) _status.Text = msg;
            _bAdd.Enabled = _bBatch.Enabled = !on; _bRun.Enabled = !on && _orig != null; _bSave.Enabled = _bOpenResult.Enabled = !on && _work != null; _bSaveLoc.Enabled = !on; _bSet.Enabled = !on;
            _bApply.Enabled = !on && _res != null && (_editors.Controls.Count > 0 || _tbRuleNote.Text.Trim().Length > 0);
            UseWaitCursor = on;
            _start.Enabled = !on;
            _bMove.Enabled = _moveTo.Enabled = !on && _tabs.SelectedIndex > 0 && _slides.SelectedItem != null;
            _tbDate.Enabled = !on;
            _tbFileName.Enabled = _bAutoName.Enabled = !on && _res != null;
            _tbRuleNote.Enabled = _bApplyRule.Enabled = !on;
            _tabs.Enabled = _strip.Enabled = _slides.Enabled = !on;
            RefreshStart();
        }

        // ---------------- file
        void PickFile()
        {
            using (var d = BatchForm.Picker())
                if (d.ShowDialog(this) == DialogResult.OK) AddFiles(d.FileNames);
        }

        void AddFiles(string[] paths)
        {
            if (_busy || paths == null || paths.Length == 0) return;
            if (paths.Length == 1) SetFile(paths[0]);
            else OpenBatch(paths);
        }

        void OpenBatch(string[] paths)
        {
            if (_busy) return;
            using (var dialog = new BatchForm(_settings, paths, _saveLoc))
                dialog.ShowDialog(this);
            _saveLoc = Program.LoadSaveLocation();
            UpdateSaveLocButton();
            UpdateFilePreview();
        }

        void SetFile(string f)
        {
            if (_busy) return;
            if (!f.EndsWith(".pptx", StringComparison.OrdinalIgnoreCase)) { MessageBox.Show(this, "Chỉ nhận file .pptx (file .ppt cũ: mở bằng PowerPoint, Lưu thành .pptx trước).", Text); return; }
            _orig = f; _base = _work = _savedPath = _savedWork = null; _previewOff = false; _previewError = null; _bRetryPreview.Visible = false; _res = null; _override.Clear(); _edits.Clear(); ClearImages();
            _modelOverride = _loiOverride = _customFileName = null;
            _startModel.Text = "";
            _syncingFields = true; _tbModel.Text = ""; _tbLoi.Text = ""; _tbDate.Text = ""; _tbFileName.Text = ""; _tbMqis.Text = Program.MqisFor(f); _syncingFields = false;
            UpdateFilePreview();
            _strip.Items.Clear(); _thumbs.Images.Clear(); _slides.Items.Clear(); _editors.Controls.Clear(); _big.Image = null; _bigCap.Text = ""; SetNote(null);
            _file.Text = Path.GetFileName(f);
            _file.ToolTipText = f;
            _tabs.SelectedIndex = 0;
            _tabs.Invalidate();
            _editNote.Text = "";
            RefreshStart();
            _bRun.Enabled = true; _bSave.Enabled = _bOpenResult.Enabled = false; _bReport.Enabled = false;
            _status.Text = "Đã chọn tệp. Bấm \"Chuẩn hóa\".";
        }

        void ClearImages() { _big.Image = null; foreach (var i in _img.Values) i.Dispose(); _img.Clear(); }

        // ---------------- normalize
        async Task Normalize(bool fresh)
        {
            if (_orig == null || _busy) return;
            if (!File.Exists(_orig)) { MessageBox.Show(this, "Không thấy file: " + _orig, Text); return; }
            if (_res == null)
            {
                _modelOverride = string.IsNullOrWhiteSpace(_startModel.Text) ? null : _startModel.Text.Trim();
                _loiOverride = string.IsNullOrWhiteSpace(_tbLoi.Text) ? null : _tbLoi.Text.Trim();
            }
            if (fresh) { _override.Clear(); _edits.Clear(); }
            var ai = Program.CreateAi(_settings, out var aiNote);
            Busy(true, ai != null ? "Đang chuẩn hóa với " + AiLabel + "…" : "Đang chuẩn hóa bằng quy tắc…");
            try
            {
                (bool updated, string summary, string warning) ruleOutcome = (false, null, null);
                if (_tbRuleNote.Text.Trim().Length > 0)
                {
                    _status.Text = "AI đang đọc bổ sung / sửa đổi quy tắc…";
                    ruleOutcome = await TryApplyPendingRuleEditAsync(interactive: false);
                    if (ruleOutcome.updated)
                        ai = Program.CreateAi(_settings, out aiNote);
                }
                Directory.CreateDirectory(_tmp);
                var ov = new Dictionary<int, int>(_override);
                var edits = _edits.Select(kv => (kv.Key.part, kv.Key.id, kv.Value)).ToList();
                _ai.Inner = ai;
                var v = ++_ver;
                var r = await Task.Run(() =>
                {
                    var b = Path.Combine(_tmp, "chuan-hoa-" + v + ".pptx");
                    var res = new ChuanHoa(ai != null ? _ai : null) { AiClassifyAll = ai != null, MucOverride = ov, Rules = _rules, MqisCode = _tbMqis.Text.Trim(),
                        ModelOverride = _modelOverride, LoiOverride = _loiOverride, ModelItems = Program.ModelItems(), Spelling = Program.Spelling(), Progress = ReportProgress }.Run(_orig, b);
                    string w = b;
                    if (!res.NotDoiSach && edits.Count > 0) { w = Path.Combine(_tmp, "da-sua-" + v + ".pptx"); TextEdit.Apply(b, w, edits); }
                    return (res, b, w);
                });
                if (r.res.NotDoiSach) { Busy(false, "Không chuẩn hóa: " + r.res.NotDoiSachReason); MessageBox.Show(this, r.res.NotDoiSachReason, Text); return; }
                _res = r.res; _base = r.b; _work = r.w;
                if (ruleOutcome.updated && ruleOutcome.summary != null)
                    _res.Changes.Insert(0, "Cập nhật quy-tac.json (AI): " + ruleOutcome.summary);
                else if (ruleOutcome.warning != null)
                    _res.Warnings.Add(ruleOutcome.warning);
                if (_settings.Enabled && ai == null && aiNote != null) _res.AiErrors.Add(aiNote);
                if (Program.RulesNote != null && Program.RulesNote.Contains("Không đọc")) _res.Warnings.Add(Program.RulesNote);
                _syncingFields = true;
                _tbModel.Text = _res.Qpn?.Model ?? _tbModel.Text;
                _tbLoi.Text = _res.Qpn?.Loi ?? _tbLoi.Text;
                if (fresh || string.IsNullOrWhiteSpace(_tbDate.Text)) _tbDate.Text = _res.Qpn?.OccurDate ?? "";
                _syncingFields = false;
                UpdateFilePreview();
                _bReport.Enabled = true;
                Program.Log("Chuẩn hóa " + _orig + " → " + _res.Slides.Count + " slide; AI lỗi: " + string.Join(" | ", _res.AiErrors.Distinct()));
                FillSlides();
                Busy(false, "Đã chuẩn hóa: " + _res.SlidesBefore + " → " + _res.SlidesAfter + " slide" + (_res.AiErrors.Count > 0 ? " — AI lỗi, đã dùng quy tắc (xem \"Xem kết quả\")" : "") + ". Đang xuất ảnh preview…");
                await RenderAll();
                if (_rules.NormalizeCover && !_res.CoverUpdated)
                    _status.Text = (_res.Warnings.FirstOrDefault(w => w.StartsWith("Bìa:") && w.Contains("giữ nguyên tiêu đề bìa")) ?? "Bìa chưa chuẩn hóa.") + " Kiểm tra bìa và nhập dữ liệu còn thiếu trước khi lưu.";
            }
            catch (Exception e) { Program.Log("Normalize: " + e); Busy(false, "Lỗi: " + e.Message); MessageBox.Show(this, "Chuẩn hóa lỗi: " + e.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning); }
        }

        void ReportProgress(string msg)
        {
            if (string.IsNullOrEmpty(msg) || IsDisposed || !IsHandleCreated) return;
            try
            {
                BeginInvoke(new Action(() =>
                {
                    if (IsDisposed) return;
                    _status.Text = msg;
                    if (_welcome.Visible) _hint.Text = msg;
                }));
            }
            catch { }
        }

        void FillSlides()
        {
            _syncing = true;
            try
            {
                _strip.BeginUpdate();
                _strip.Items.Clear(); _thumbs.Images.Clear();
                var blank = new Bitmap(160, 90); using (var g = Graphics.FromImage(blank)) g.Clear(Color.Gainsboro);
                _thumbs.Images.Add("blank", blank);
                foreach (var s in _res.Slides)
                    _strip.Items.Add(new ListViewItem(s.OutIndex + " · Mục " + s.Muc, "blank") { Tag = s.OutIndex, ToolTipText = s.Title });
                _strip.EndUpdate();
                for (int m = 1; m <= 7; m++)
                {
                    int n = _res.Slides.Count(x => x.Muc == m);
                    _counts[m] = n;
                }
            }
            finally { _syncing = false; }
            _tabs.Invalidate();
            RefreshStart();
            TabChanged();
        }

        async Task RenderAll()
        {
            ClearImages();
            if (_previewOff) { SetNote(_previewError); Busy(false, null); return; }
            Busy(true, "Đang xuất ảnh xem trước qua PowerPoint…");
            try
            {
                if (_render == null) _render = new Renderer();
                var files = await _render.ExportAsync(_work, Path.Combine(_tmp, "anh"), null);
                foreach (var kv in files) _img[kv.Key] = LoadImg(kv.Value);
                RefreshThumbs();
                SetNote(null);
                _previewOff = false; _previewError = null; _bRetryPreview.Visible = false;
                Busy(false, "Xong. Chọn mục để sửa nội dung, sau đó lưu bản mới.");
            }
            catch (Exception e) { PreviewFailed(e); }
            ShowSlide(_cur == 0 ? 1 : _cur, false);
        }

        void PreviewFailed(Exception e)
        {
            var m = (e as AggregateException)?.InnerException?.Message ?? e.InnerException?.Message ?? e.Message;
            if (e is RenderError || e.InnerException is RenderError) m = (e as RenderError ?? e.InnerException as RenderError).Message;
            Program.Log("Preview: " + e);
            _previewOff = true; _previewError = "Không xem trước được: " + m + "  — bấm Thử lại xem trước khi PowerPoint hết bận; vẫn sửa chữ và lưu file bình thường.";
            _bRetryPreview.Visible = true;
            SetNote(_previewError);
            Busy(false, "Chuẩn hóa xong nhưng không xuất được ảnh preview (PowerPoint lỗi).");
        }

        void SetNote(string t) { _bigNote.Text = t ?? ""; _bigNote.Height = string.IsNullOrEmpty(t) ? 0 : 48; }

        static Image LoadImg(string f)
        {
            using (var fs = File.OpenRead(f)) using (var i = Image.FromStream(fs)) return new Bitmap(i);
        }

        void RefreshThumbs()
        {
            _strip.BeginUpdate();
            foreach (ListViewItem it in _strip.Items)
            {
                int i = (int)it.Tag;
                if (!_img.TryGetValue(i, out var im)) continue;
                var key = "s" + i + "_" + _ver + "_" + Environment.TickCount;
                var th = new Bitmap(160, 90);
                using (var g = Graphics.FromImage(th)) { g.Clear(Color.White); g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic; var k = Math.Min(160.0 / im.Width, 90.0 / im.Height); int w = (int)(im.Width * k), h = (int)(im.Height * k); g.DrawImage(im, (160 - w) / 2, (90 - h) / 2, w, h); }
                _thumbs.Images.Add(key, th);
                it.ImageKey = key;
            }
            _strip.EndUpdate();
        }

        // ---------------- navigation
        void TabChanged()
        {
            if (_res == null || _tabs.SelectedIndex < 0) return;
            int m = _tabs.SelectedIndex + 1;
            var list = _res.Slides.Where(x => x.Muc == m).ToList();
            _syncing = true;
            try
            {
                _slides.Items.Clear();
                foreach (var s in list) _slides.Items.Add(new SlideItem { S = s });
                _moveTo.Enabled = _bMove.Enabled = !_busy && m != 1 && list.Count > 0;
                foreach (ListViewItem it in _strip.Items) it.Selected = list.Any(x => x.OutIndex == (int)it.Tag);
                var first = _strip.Items.Cast<ListViewItem>().FirstOrDefault(i => i.Selected);
                if (first != null) first.EnsureVisible();
                if (_slides.Items.Count > 0) _slides.SelectedIndex = 0;
            }
            finally { _syncing = false; }
            if (list.Count > 0) ShowSlide(list[0].OutIndex, false);
            else { _cur = 0; _big.Image = null; _bigCap.Text = "Mục " + m + " chưa có slide nào — chọn slide ở mục khác rồi \"Chuyển\" sang mục này nếu AI/quy tắc xếp sai."; _editors.Controls.Clear(); _editNote.Text = ""; _bApply.Enabled = false; }
        }

        void ShowSlide(int outIndex, bool fromStrip)
        {
            if (_res == null) return;
            var s = _res.Slides.FirstOrDefault(x => x.OutIndex == outIndex);
            if (s == null) return;
            _cur = outIndex;
            _big.Image = _img.TryGetValue(outIndex, out var im) ? im : null;
            _bigCap.Text = "Slide " + s.OutIndex + "/" + _res.Slides.Count + " — " + _rules.TabNames[s.Muc] + (s.Title.Length > 0 ? " — " + s.Title : "");
            if (fromStrip)
            {
                _syncing = true;
                try
                {
                    if ((_tabs.SelectedIndex + 1) != s.Muc) { _tabs.SelectedIndex = s.Muc - 1;
                        _slides.Items.Clear(); foreach (var x in _res.Slides.Where(x => x.Muc == s.Muc)) _slides.Items.Add(new SlideItem { S = x }); _moveTo.Enabled = _bMove.Enabled = !_busy && s.Muc != 1; }
                    for (int i = 0; i < _slides.Items.Count; i++) if (((SlideItem)_slides.Items[i]).S.OutIndex == outIndex) _slides.SelectedIndex = i;
                }
                finally { _syncing = false; }
            }
            else
            {
                _syncing = true;
                try { foreach (ListViewItem it in _strip.Items) if ((int)it.Tag == outIndex) { it.Focused = true; it.EnsureVisible(); } }
                finally { _syncing = false; }
            }
            if (s.Muc >= 2) _moveTo.SelectedIndex = s.Muc - 2;
            LoadEditors(s);
        }

        void LoadEditors(SlideMuc s)
        {
            _editors.SuspendLayout();
            _editors.Controls.Clear();
            try
            {
                var pkg = PptxPackage.Open(_work);
                foreach (var b in TextEdit.TextBoxes(pkg.Xml(s.Part)))
                {
                    var lines = b.Text.Split('\n').Length;
                    var box = new System.Windows.Forms.TextBox
                    {
                        Multiline = true, ScrollBars = ScrollBars.Vertical, AcceptsReturn = true, WordWrap = true,
                        Text = b.Text.Replace("\r", "").Replace("\n", "\r\n"), Tag = (s.Part, b.Id, b.Text),
                        Width = Math.Max(200, _editors.ClientSize.Width - 25), Height = Math.Min(220, 12 + 19 * Math.Max(1, lines + (b.Text.Length / 70))),
                    };
                    box.TextChanged += (o, e) => { _editNote.Text = "Có chữ chưa cập nhật."; };
                    _editors.Controls.Add(new Label { Text = (b.Name.Length > 0 ? b.Name : "Ô chữ") + " (id " + b.Id + ")" + (b.InGroup ? " — trong nhóm" : ""), AutoSize = true, ForeColor = Theme.Muted, Margin = new Padding(3, 8, 3, 0) });
                    _editors.Controls.Add(box);
                }
                _editNote.Text = _editors.Controls.Count == 0 ? "Slide này không có ô chữ để sửa." : "";
            }
            catch (Exception e) { _editNote.Text = "Không đọc được chữ slide: " + e.Message; }
            finally { _editors.ResumeLayout(); }
            _bApply.Enabled = !_busy && _editors.Controls.Count > 0;
        }

        // ---------------- edit text
        async Task ApplyEdits()
        {
            if (_res == null || _busy) return;
            int changed = 0;
            foreach (var box in _editors.Controls.OfType<System.Windows.Forms.TextBox>())
            {
                var (part, id, old) = ((string, string, string))box.Tag;
                var nt = box.Text.Replace("\r\n", "\n");
                if (nt == old) continue;
                _edits[(part, id)] = nt; changed++;
            }
            bool hasRuleNote = _tbRuleNote.Text.Trim().Length > 0;
            if (changed == 0 && !hasRuleNote) { _editNote.Text = "Chưa sửa chữ nào."; return; }
            if (hasRuleNote)
            {
                await ApplyRuleEditFromButton();
                return;
            }
            int slide = _cur;
            Busy(true, "Đang ghi chữ đã sửa…");
            try
            {
                var v = ++_ver;
                var edits = _edits.Select(kv => (kv.Key.part, kv.Key.id, kv.Value)).ToList();
                var w = Path.Combine(_tmp, "da-sua-" + v + ".pptx");
                await Task.Run(() => TextEdit.Apply(_base, w, edits));
                _work = w;
                _editNote.Text = "Đã cập nhật " + changed + " ô chữ.";
                if (!_previewOff)
                {
                    _status.Text = "Đang cập nhật preview slide " + slide + "…";
                    try
                    {
                        var files = await _render.ExportAsync(_work, Path.Combine(_tmp, "anh"), new[] { slide });
                        foreach (var kv in files)
                        {
                            var next = LoadImg(kv.Value);
                            _img.TryGetValue(kv.Key, out var o);
                            _img[kv.Key] = next;
                            if (_cur == kv.Key) _big.Image = next;
                            o?.Dispose();
                        }
                        RefreshThumbs();
                    }
                    catch (Exception e) { PreviewFailed(e); }
                }
                Busy(false, "Đã sửa chữ slide " + slide + ". Bấm \"Lưu bản mới\" khi xong.");
                var s = _res.Slides.First(x => x.OutIndex == slide);
                ShowSlide(slide, false);
            }
            catch (Exception e) { Program.Log("Edit: " + e); Busy(false, "Sửa chữ lỗi: " + e.Message); }
        }

        // ---------------- move slide to another mục
        async Task MoveSlide()
        {
            if (_res == null || _busy || _moveTo.SelectedIndex < 0) return;
            var s = _res.Slides.FirstOrDefault(x => x.OutIndex == _cur);
            if (s == null || s.Muc == 1) { MessageBox.Show(this, "Chọn 1 slide (không phải trang tiêu đề) trước.", Text); return; }
            if (s.OrigIndex == 0) { MessageBox.Show(this, "Đây là slide chờ app tự tạo (không có trong file gốc) — không chuyển mục được.", Text); return; }
            int m = _moveTo.SelectedIndex + 2;
            if (m == s.Muc) { _status.Text = "Slide đã ở mục " + m + "."; return; }
            if (_edits.Count > 0 && MessageBox.Show(this, "Chuyển mục sẽ chuẩn hóa lại (tiêu đề slide đổi theo mục mới). Chữ anh đã sửa vẫn giữ. Tiếp tục?", Text, MessageBoxButtons.OKCancel) != DialogResult.OK) return;
            _override[s.OrigIndex] = m;
            int keep = s.OutIndex;
            await Normalize(false);
            var ns = _res?.Slides.FirstOrDefault(x => x.OrigIndex == s.OrigIndex);
            if (ns != null) { _syncing = true; _tabs.SelectedIndex = ns.Muc - 1; _syncing = false; TabChanged(); ShowSlide(ns.OutIndex, false); }
        }

        string RuleSuggestedName(bool forceTemplate = false)
        {
            var model = _tbModel.Text.Trim(); var loi = _tbLoi.Text.Trim();
            var date = _tbDate.Text.Trim(); var mqis = _tbMqis.Text.Trim();
            if ((model.Length > 0 && loi.Length > 0) || forceTemplate)
                return ChuanHoa.FileNameFor(model, loi, date.Length > 0 ? date : null, mqis, _rules);
            return _res?.SuggestedFileName;
        }

        string SuggestedName()
        {
            if (!string.IsNullOrWhiteSpace(_customFileName))
            {
                var clean = ChuanHoa.SanitizeFileName(_customFileName);
                if (clean != null) return clean;
            }
            return RuleSuggestedName(false);
        }

        SavePathResolution ResolveCurrentSavePath(string overrideSuggested = null) =>
            SaveLocationResolver.Resolve(
                _saveLoc,
                _orig == null ? "" : Path.GetDirectoryName(_orig),
                _orig,
                overrideSuggested ?? SuggestedName(),
                _res?.Qpn,
                _tbModel.Text.Trim(),
                null,
                _rules.StripSmPrefix,
                _tbDate.Text.Trim());

        void UpdateFilePreview()
        {
            if (_res == null || _orig == null)
            {
                _filePreview.Text = "Tên tệp xuất sẽ hiện sau khi chuẩn hóa.";
                _filePreviewTip.SetToolTip(_filePreview, "");
                _tbFileName.Enabled = _bAutoName.Enabled = false;
                _syncingFields = true;
                _tbFileName.Text = "";
                _syncingFields = false;
                return;
            }
            _tbFileName.Enabled = _bAutoName.Enabled = !_busy;
            var r = ResolveCurrentSavePath();
            var shown = _saveLoc.Enabled && !string.IsNullOrEmpty(r.RelativeSubfolder)
                ? r.RelativeSubfolder + "\\" + r.FileName
                : r.FileName;
            if (_customFileName == null)
            {
                _syncingFields = true;
                _tbFileName.Text = r.FileName;
                _syncingFields = false;
                _filePreview.Text = _saveLoc.Enabled && !string.IsNullOrEmpty(r.RelativeSubfolder)
                    ? "Tên tệp xuất · Theo quy tắc (" + r.RelativeSubfolder + "\\)"
                    : "Tên tệp xuất · Theo quy tắc";
            }
            else
            {
                _filePreview.Text = "Tên tệp xuất · Đã sửa tay (" + shown + ")";
            }
            _filePreviewTip.SetToolTip(_filePreview, r.FullPath);
        }

        void OnFileNameEdited()
        {
            if (_res == null || _orig == null) return;
            var typed = _tbFileName.Text.Trim();
            var ruleFileName = ResolveCurrentSavePath(RuleSuggestedName(false)).FileName;
            _customFileName = (typed.Length == 0 || string.Equals(typed, ruleFileName, StringComparison.Ordinal)) ? null : typed;
            var r = ResolveCurrentSavePath();
            var shown = _saveLoc.Enabled && !string.IsNullOrEmpty(r.RelativeSubfolder)
                ? r.RelativeSubfolder + "\\" + r.FileName
                : r.FileName;
            if (_customFileName == null)
            {
                _filePreview.Text = _saveLoc.Enabled && !string.IsNullOrEmpty(r.RelativeSubfolder)
                    ? "Tên tệp xuất · Theo quy tắc (" + r.RelativeSubfolder + "\\)"
                    : "Tên tệp xuất · Theo quy tắc";
            }
            else
            {
                _filePreview.Text = "Tên tệp xuất · Đã sửa tay (" + shown + ")";
            }
            _filePreviewTip.SetToolTip(_filePreview, r.FullPath);
        }

        void CommitFileNameEdit()
        {
            if (_res == null || _orig == null || _syncingFields) return;
            if (_customFileName == null) { UpdateFilePreview(); return; }
            var clean = ChuanHoa.SanitizeFileName(_customFileName);
            if (clean == null) { _customFileName = null; UpdateFilePreview(); return; }
            _customFileName = clean;
            _syncingFields = true;
            _tbFileName.Text = clean;
            _syncingFields = false;
            var r = ResolveCurrentSavePath();
            var shown = _saveLoc.Enabled && !string.IsNullOrEmpty(r.RelativeSubfolder)
                ? r.RelativeSubfolder + "\\" + r.FileName
                : r.FileName;
            _filePreview.Text = "Tên tệp xuất · Đã sửa tay (" + shown + ")";
            _filePreviewTip.SetToolTip(_filePreview, r.FullPath);
        }

        void ApplyRuleFileName()
        {
            if (_res == null || _orig == null || _busy) return;
            _customFileName = null;
            bool complete = _tbModel.Text.Trim().Length > 0 && _tbLoi.Text.Trim().Length > 0;
            var r = ResolveCurrentSavePath(RuleSuggestedName(forceTemplate: true));
            _syncingFields = true;
            _tbFileName.Text = r.FileName;
            _syncingFields = false;
            _filePreview.Text = _saveLoc.Enabled && !string.IsNullOrEmpty(r.RelativeSubfolder)
                ? "Tên tệp xuất · Theo quy tắc (" + r.RelativeSubfolder + "\\)"
                : "Tên tệp xuất · Theo quy tắc";
            _filePreviewTip.SetToolTip(_filePreview, r.FullPath);
            _status.Text = complete ? "Đã tạo lại tên tệp theo quy tắc." : "Đã tạo tên tệp theo quy tắc (điền đủ Model và Tên lỗi để tên đầy đủ).";
        }

        /// <summary>Anh sửa Model / Tên lỗi → chuẩn hóa lại (bìa + preview đổi theo), giữ chữ đã sửa và mục đã chuyển.</summary>
        async Task ApplyModelLoi()
        {
            if (_res == null || _busy || _syncingFields) return;
            var model = _tbModel.Text.Trim(); var loi = _tbLoi.Text.Trim();
            bool changed = (model.Length > 0 && model != (_res.Qpn?.Model ?? "")) || (loi.Length > 0 && loi != (_res.Qpn?.Loi ?? ""));
            if (!changed) return;
            _modelOverride = model.Length > 0 ? model : null;
            _loiOverride = loi.Length > 0 ? loi : null;
            await Normalize(false);
        }

        // ---------------- save
        void OpenResult()
        {
            if (_work == null || _busy) return;
            if (_savedWork != _work || string.IsNullOrEmpty(_savedPath) || !File.Exists(_savedPath)) SaveAs();
            if (_savedWork != _work || string.IsNullOrEmpty(_savedPath) || !File.Exists(_savedPath)) return;
            try { Process.Start(new ProcessStartInfo(_savedPath) { UseShellExecute = true }); }
            catch (Exception e)
            {
                Program.Log("Mở file kết quả: " + e);
                MessageBox.Show(this, "Không mở được file đã lưu: " + e.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        void SaveAs()
        {
            if (_work == null || _busy) return;
            if (_rules.NormalizeCover && _res != null && !_res.CoverUpdated &&
                MessageBox.Show(this, (_res.Warnings.FirstOrDefault(w => w.StartsWith("Bìa:") && w.Contains("giữ nguyên tiêu đề bìa")) ?? "Bìa chưa chuẩn hóa.") + " Kiểm tra bìa và nhập dữ liệu còn thiếu rồi chuẩn hóa lại. Vẫn lưu bản hiện tại?", Text, MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
                return;
            CommitFileNameEdit();
            var resolved = ResolveCurrentSavePath();
            if (_saveLoc.Enabled && _saveLoc.DirectSave)
            {
                if (string.Equals(Path.GetFullPath(resolved.FullPath), Path.GetFullPath(_orig), StringComparison.OrdinalIgnoreCase))
                { MessageBox.Show(this, "Không được ghi đè file gốc — kiểm tra lại thiết lập vị trí lưu.", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }
                try
                {
                    if (!string.IsNullOrEmpty(resolved.TargetDirectory))
                        Directory.CreateDirectory(resolved.TargetDirectory);
                    File.Copy(_work, resolved.FullPath, true);
                    _savedPath = resolved.FullPath; _savedWork = _work;
                    _status.Text = "Đã lưu: " + resolved.FullPath;
                    Program.Log("Lưu " + resolved.FullPath);
                }
                catch (IOException e) { MessageBox.Show(this, "Không lưu được (file đang mở trong PowerPoint?): " + e.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning); }
                catch (UnauthorizedAccessException e) { MessageBox.Show(this, "Không có quyền ghi: " + e.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning); }
                catch (ArgumentException e) { MessageBox.Show(this, "Đường dẫn lưu không hợp lệ: " + e.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning); }
                return;
            }

            List<string> createdDirs = null;
            var initialDir = Path.GetDirectoryName(_orig);
            if (_saveLoc.Enabled && !string.IsNullOrWhiteSpace(resolved.TargetDirectory))
            {
                try
                {
                    createdDirs = SaveLocationResolver.CreateMissingDirectories(resolved.TargetDirectory);
                    initialDir = resolved.TargetDirectory;
                }
                catch (Exception e)
                {
                    Program.Log("Tạo thư mục lưu: " + e.Message);
                    MessageBox.Show(this, "Không tạo được thư mục đích (" + resolved.TargetDirectory + "): " + e.Message + "\r\nSẽ mở hộp thoại tại thư mục file gốc.", Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
            }

            using (var d = new SaveFileDialog { Filter = "PowerPoint (*.pptx)|*.pptx", InitialDirectory = initialDir, FileName = resolved.FileName, Title = "Lưu file đã chuẩn hóa (file mới, không ghi đè gốc)" })
            {
                if (d.ShowDialog(this) != DialogResult.OK)
                {
                    SaveLocationResolver.CleanupEmptyDirectories(createdDirs);
                    return;
                }
                if (string.Equals(Path.GetFullPath(d.FileName), Path.GetFullPath(_orig), StringComparison.OrdinalIgnoreCase))
                {
                    SaveLocationResolver.CleanupEmptyDirectories(createdDirs);
                    MessageBox.Show(this, "Không được ghi đè file gốc — chọn tên khác.", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                try
                {
                    File.Copy(_work, d.FileName, true);
                    _savedPath = d.FileName; _savedWork = _work;
                    _status.Text = "Đã lưu: " + d.FileName;
                    Program.Log("Lưu " + d.FileName);
                    if (createdDirs != null && !string.Equals(Path.GetDirectoryName(Path.GetFullPath(d.FileName)), Path.GetFullPath(initialDir), StringComparison.OrdinalIgnoreCase))
                        SaveLocationResolver.CleanupEmptyDirectories(createdDirs);
                }
                catch (IOException e) { MessageBox.Show(this, "Không lưu được (file đang mở trong PowerPoint?): " + e.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning); }
                catch (UnauthorizedAccessException e) { MessageBox.Show(this, "Không có quyền ghi: " + e.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning); }
            }
        }

        void RefreshRuleLabels()
        {
            _syncing = true;
            try
            {
                int tabIdx = _tabs.SelectedIndex;
                for (int m = 1; m <= 7; m++)
                {
                    if (m - 1 < _tabs.Items.Count) _tabs.Items[m - 1] = _rules.TabNames[m];
                    else _tabs.Items.Add(_rules.TabNames[m]);
                }
                if (tabIdx >= 0 && tabIdx < _tabs.Items.Count) _tabs.SelectedIndex = tabIdx;

                int moveIdx = _moveTo.SelectedIndex;
                for (int m = 2; m <= 7; m++)
                {
                    if (m - 2 < _moveTo.Items.Count) _moveTo.Items[m - 2] = _rules.TabNames[m];
                    else _moveTo.Items.Add(_rules.TabNames[m]);
                }
                if (moveIdx >= 0 && moveIdx < _moveTo.Items.Count) _moveTo.SelectedIndex = moveIdx;
            }
            finally { _syncing = false; }
            _tabs.Invalidate();
        }

        async Task<(bool updated, string summary, string warning)> TryApplyPendingRuleEditAsync(bool interactive)
        {
            var note = _tbRuleNote.Text.Trim();
            if (note.Length == 0)
            {
                if (interactive) _status.Text = "Nhập yêu cầu bổ sung / sửa đổi quy tắc vào ô trước.";
                return (false, null, null);
            }
            var chat = Program.CreateChatModel(_settings, out var aiNote);
            if (chat == null)
            {
                var warn = "Chưa sửa file quy tắc vì " + (aiNote ?? "AI đang tắt (vào Cài đặt AI để bật).");
                Program.Log("Sửa quy tắc bỏ qua: " + warn);
                if (interactive)
                {
                    _status.Text = warn;
                    _editNote.Text = warn;
                    MessageBox.Show(this, warn + "\r\n\r\nBạn có thể bật AI trong Cài đặt AI hoặc sửa trực tiếp file:\r\n" + Program.RulesPath, Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
                return (false, null, warn);
            }
            try
            {
                var edit = await QuyTacEditor.ApplyWithAiAsync(chat, note, _rules, CancellationToken.None);
                if (!edit.Changed)
                {
                    Program.Log("Sửa quy tắc AI không đổi (yêu cầu: " + note + "): " + (edit.RawReply ?? ""));
                    var msg = edit.CoverLinesAlreadyMatch
                        ? "Quy tắc hiện tại đã khớp với tiêu đề bìa AI đề xuất; không cần sửa file quy tắc."
                        : string.IsNullOrWhiteSpace(edit.Summary)
                            ? "AI chưa xác định được thay đổi quy tắc phù hợp — chưa sửa file quy tắc."
                            : "AI chưa sửa file quy tắc: " + edit.Summary;
                    if (interactive)
                    {
                        _status.Text = msg;
                        _editNote.Text = msg;
                        MessageBox.Show(this, msg, Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
                    }
                    return (false, null, msg);
                }
                Program.SaveRules(edit.Rules);
                _rules = edit.Rules;
                if (edit.Changes.Any(c => c.StartsWith("promptQpn.") || c.StartsWith("quyTacBoSung:") || c.StartsWith("uuTienTuKhoa:") || c.Contains(".tuKhoa")))
                    _ai = new CachingAi(null);
                RefreshRuleLabels();
                if (edit.Changes.Any(c => c.StartsWith("tenFile:") || c.StartsWith("maMqisMacDinh:") || c.StartsWith("lamSachTenLoi.") || c.StartsWith("boTienToSM:")))
                    _customFileName = null;
                _tbRuleNote.Text = "";
                var detail = (string.IsNullOrWhiteSpace(edit.Summary) ? "Đã cập nhật quy tắc" : edit.Summary) + " (" + string.Join("; ", edit.Changes) + ")";
                Program.Log("Sửa quy tắc bằng AI: " + detail);
                return (true, detail, null);
            }
            catch (Exception ex)
            {
                Program.Log("Sửa quy tắc AI lỗi: " + ex);
                var err = "Không cập nhật được file quy tắc: " + ex.Message;
                if (interactive)
                {
                    _status.Text = err;
                    _editNote.Text = err;
                    MessageBox.Show(this, err, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
                return (false, null, err);
            }
        }

        async Task ApplyRuleEditFromButton()
        {
            if (_busy) return;
            if (_tbRuleNote.Text.Trim().Length == 0)
            {
                _status.Text = "Nhập yêu cầu bổ sung / sửa đổi quy tắc vào ô trước.";
                _tbRuleNote.Focus();
                return;
            }
            _bApplyRule.Text = "Đang gửi AI…";
            _editNote.Text = "AI đang đọc yêu cầu và cập nhật quy-tac.json…";
            Busy(true, "AI đang đọc yêu cầu và cập nhật file quy tắc…");
            (bool updated, string summary, string warning) outcome = (false, null, null);
            try
            {
                outcome = await TryApplyPendingRuleEditAsync(interactive: true);
            }
            finally
            {
                _bApplyRule.Text = "Sửa quy tắc";
                Busy(false, null);
            }
            if (outcome.updated)
            {
                _editNote.Text = "Đã lưu quy-tac.json: " + outcome.summary;
                if (_orig != null)
                {
                    _status.Text = "Đã cập nhật file quy tắc. Đang chuẩn hóa lại…";
                    await Normalize(false);
                    if (_res != null && outcome.summary != null && !_res.Changes.Any(c => c.Contains(outcome.summary)))
                        _res.Changes.Insert(0, "Cập nhật quy-tac.json (AI): " + outcome.summary);
                    _editNote.Text = "Đã lưu quy-tac.json: " + outcome.summary;
                    _status.Text = "Đã cập nhật quy-tac.json và chuẩn hóa lại. Xem chi tiết ở \"Xem kết quả\".";
                }
                else
                {
                    _status.Text = "Đã cập nhật file quy tắc: " + outcome.summary;
                }
            }
            else
            {
                _status.Text = outcome.warning ?? _status.Text;
                _editNote.Text = outcome.warning ?? "Không có thay đổi quy tắc.";
            }
        }

        // ---------------- settings
        void EditSaveLocation()
        {
            using (var f = new SaveLocationDialog(_saveLoc, _orig, SuggestedName(), _res?.Qpn, _tbModel.Text.Trim(), _rules.StripSmPrefix, _tbDate.Text.Trim()))
            {
                if (f.ShowDialog(this) != DialogResult.OK) return;
                _saveLoc = f.Result;
                Program.SaveSaveLocation(_saveLoc);
                UpdateSaveLocButton();
                UpdateFilePreview();
            }
        }

        void EditSettings()
        {
            using (var f = new SettingsDialog(_settings))
            {
                if (f.ShowDialog(this) != DialogResult.OK) return;
                _settings = f.Result;
                Program.SaveSettings(_settings);
                _ai = new CachingAi(null);   // đổi model → hỏi lại
                UpdateAiButton();
            }
        }
    }
}
