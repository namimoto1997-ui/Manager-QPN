using System;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using DoiSach.Engine;

namespace DoiSach.AddIn
{
    /// <summary>Cài đặt AI: Xingchi (mặc định) hoặc Ollama. Key được mã hóa DPAPI, không hiện lại.</summary>
    sealed class SettingsForm : Form
    {
        readonly CheckBox _enabled = new CheckBox { Text = "Dùng AI (tắt thì chạy hoàn toàn bằng quy tắc)", AutoSize = true };
        readonly ComboBox _provider = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 260 };
        readonly ComboBox _xModel = new ComboBox { Width = 260 };
        readonly TextBox _key = new TextBox { Width = 260, UseSystemPasswordChar = true };
        readonly Label _keyState = new Label { AutoSize = true, ForeColor = SystemColors.GrayText };
        readonly TextBox _oUrl = new TextBox { Width = 260 };
        readonly ComboBox _oModel = new ComboBox { Width = 260 };
        readonly ComboBox _oVision = new ComboBox { Width = 260 };
        readonly TextBox _sharedRules = new TextBox { Width = 330 };
        readonly NumericUpDown _timeout = new NumericUpDown { Minimum = 5, Maximum = 120, Width = 70 };
        readonly TextBox _status = new TextBox { Multiline = true, ReadOnly = true, Height = 70, Width = 440, ScrollBars = ScrollBars.Vertical };
        readonly Panel _xPanel = new Panel { AutoSize = true }, _oPanel = new Panel { AutoSize = true };
        readonly KeyStore _keys = Env.Keys;

        public SettingsForm()
        {
            Text = "Cài đặt AI — Đối sách";
            AutoScaleDimensions = new SizeF(96F, 96F); AutoScaleMode = AutoScaleMode.Dpi;
            FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = MinimizeBox = false; StartPosition = FormStartPosition.CenterParent;
            AutoSize = true; AutoSizeMode = AutoSizeMode.GrowAndShrink; Padding = new Padding(12); ShowInTaskbar = false;
            Font = new Font("Segoe UI", 9.5f);
            _provider.Items.AddRange(new object[] { "Xingchi (mặc định)", "Ollama" });

            var s = Env.Settings.Load();
            _enabled.Checked = s.Enabled;
            _provider.SelectedIndex = s.Provider == "ollama" ? 1 : 0;
            _xModel.Text = s.XingchiModel; _xModel.Items.Add(XingchiChat.DefaultModel);
            _oUrl.Text = s.OllamaUrl; _oModel.Text = s.OllamaModel; _oVision.Text = s.OllamaVisionModel;
            _timeout.Value = s.TimeoutSeconds;
            _sharedRules.Text = s.SharedRulesPath ?? "";
            RefreshKeyState();

            var root = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false };
            root.Controls.Add(_enabled);
            root.Controls.Add(Row("Nhà cung cấp:", _provider));

            var xf = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false };
            var btnXList = new Button { Text = "Lấy danh sách model", AutoSize = true };
            btnXList.Click += async (a, b) => await ListModels();
            xf.Controls.Add(Row("Model ID:", _xModel, btnXList));
            var btnDelKey = new Button { Text = "Xóa key", AutoSize = true };
            btnDelKey.Click += (a, b) => { _keys.Delete(); RefreshKeyState(); };
            xf.Controls.Add(Row("API key:", _key, btnDelKey));
            xf.Controls.Add(Row("", _keyState));
            _xPanel.Controls.Add(xf);

            var of = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false };
            of.Controls.Add(Row("URL Ollama:", _oUrl));
            var btnOList = new Button { Text = "Lấy danh sách model", AutoSize = true };
            btnOList.Click += async (a, b) => await ListModels();
            of.Controls.Add(Row("Model chữ:", _oModel, btnOList));
            of.Controls.Add(Row("Model đọc ảnh:", _oVision));
            of.Controls.Add(Row("", new Label { Text = "Model chữ: Góp ý sửa, dòng đầu slide cải tiến (mặc định " + AiSettings.DefaultTextModel + ").\r\nModel đọc ảnh: phiếu QPN, ảnh chụp Góp ý sửa (mặc định " + AiSettings.DefaultVisionModel + ").", AutoSize = true, ForeColor = SystemColors.GrayText }));
            _oPanel.Controls.Add(of);

            root.Controls.Add(_xPanel); root.Controls.Add(_oPanel);
            root.Controls.Add(Row("Thời gian chờ (giây):", _timeout));
            var btnSuggest = new Button { Text = "Điền gợi ý", AutoSize = true };
            btnSuggest.Click += (a, b) => _sharedRules.Text = RuleStore.SuggestedSharedPath;
            var btnCheckShared = new Button { Text = "Kiểm tra", AutoSize = true };
            btnCheckShared.Click += (a, b) =>
            {
                var st = RuleStore.Resolve(_sharedRules.Text, Env.Dir, out var w);
                _status.Text = string.IsNullOrWhiteSpace(_sharedRules.Text) ? "Đang dùng quy tắc trên máy này: " + st.FilePath
                    : w ?? ("Mở được file quy tắc dùng chung: " + st.FilePath + (System.IO.File.Exists(st.FilePath) ? "" : " (chưa có file, sẽ tạo khi lưu quy tắc)"));
            };
            root.Controls.Add(Row("File quy tắc dùng chung:", _sharedRules));
            root.Controls.Add(Row("", btnSuggest, btnCheckShared, new Label { Text = "Để trống = dùng quy tắc trên máy", AutoSize = true, ForeColor = SystemColors.GrayText, Margin = new Padding(6, 8, 0, 0) }));
            var btnTest = new Button { Text = "Kiểm tra kết nối", AutoSize = true };
            btnTest.Click += async (a, b) => await TestConnection();
            root.Controls.Add(btnTest);
            root.Controls.Add(_status);
            var save = new Button { Text = "Lưu", AutoSize = true, DialogResult = DialogResult.None };
            save.Click += (a, b) => { if (SaveAll()) { DialogResult = DialogResult.OK; Close(); } };
            var cancel = new Button { Text = "Đóng", AutoSize = true, DialogResult = DialogResult.Cancel };
            root.Controls.Add(Row("", save, cancel));
            Controls.Add(root);
            AcceptButton = save; CancelButton = cancel;
            _provider.SelectedIndexChanged += (a, b) => TogglePanels();
            TogglePanels();
        }

        static FlowLayoutPanel Row(string label, params Control[] cs)
        {
            var p = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 2, 0, 2) };
            p.Controls.Add(new Label { Text = label, Width = 150, TextAlign = ContentAlignment.MiddleLeft, Height = 26 });
            foreach (var c in cs) p.Controls.Add(c);
            return p;
        }

        bool IsOllama => _provider.SelectedIndex == 1;
        void TogglePanels() { _xPanel.Visible = !IsOllama; _oPanel.Visible = IsOllama; }

        void RefreshKeyState()
        {
            _keyState.Text = _keys.HasKey ? "Đã lưu key (mã hóa theo tài khoản Windows). Để trống = giữ key cũ." : "Chưa có key. Dán key vào ô trên rồi bấm Lưu.";
        }

        AiSettings Current() => new AiSettings
        {
            Enabled = _enabled.Checked,
            Provider = IsOllama ? "ollama" : "xingchi",
            XingchiModel = string.IsNullOrWhiteSpace(_xModel.Text) ? XingchiChat.DefaultModel : _xModel.Text.Trim(),
            OllamaUrl = string.IsNullOrWhiteSpace(_oUrl.Text) ? "http://localhost:11434" : _oUrl.Text.Trim(),
            OllamaModel = _oModel.Text.Trim(),
            OllamaVisionModel = _oVision.Text.Trim(),
            TimeoutSeconds = (int)_timeout.Value,
            SharedRulesPath = _sharedRules.Text.Trim(),
        };

        IChatModel Build(out string err)
        {
            err = null;
            var s = Current();
            try
            {
                if (s.Provider == "ollama") return new OllamaChat(s.OllamaUrl, string.IsNullOrEmpty(s.OllamaModel) ? "x" : s.OllamaModel, s.TimeoutSeconds);
                var key = _key.Text.Trim().Length > 0 ? _key.Text.Trim() : _keys.Load();
                if (key.Length == 0) { err = "Chưa có API key Xingchi."; return null; }
                return new XingchiChat(key, s.XingchiModel, s.TimeoutSeconds);
            }
            catch (Exception e) { err = e.Message; return null; }
        }

        async Task ListModels()
        {
            var m = Build(out var err);
            if (m == null) { _status.Text = err; return; }
            _status.Text = "Đang lấy danh sách model…";
            try
            {
                var list = await m.ListModelsAsync(CancellationToken.None);
                var box = IsOllama ? _oModel : _xModel;
                var keep = box.Text;
                box.Items.Clear(); box.Items.AddRange(list.Cast<object>().ToArray());
                box.Text = list.Contains(keep) ? keep : (list.FirstOrDefault() ?? keep);
                if (IsOllama)
                {
                    var kv = _oVision.Text;
                    _oVision.Items.Clear(); _oVision.Items.AddRange(list.Cast<object>().ToArray());
                    _oVision.Text = kv;
                }
                _status.Text = "Có " + list.Count + " model: " + string.Join(", ", list.Take(15));
            }
            catch (Exception e) { _status.Text = "Lỗi: " + e.Message; }
        }

        async Task TestConnection()
        {
            var m = Build(out var err);
            if (m == null) { _status.Text = err; return; }
            if (IsOllama && _oModel.Text.Trim().Length == 0) { _status.Text = "Chọn Model ID Ollama trước (bấm Lấy danh sách model)."; return; }
            _status.Text = "Đang kiểm tra " + m.Provider + " / " + m.Model + "…";
            try
            {
                var reply = await m.CompleteAsync("Trả lời đúng 1 JSON.", "Trả về {\"ok\":true}", null, null, CancellationToken.None);
                _status.Text = "Kết nối OK. Model trả lời: " + (reply.Length > 120 ? reply.Substring(0, 120) + "…" : reply);
                if (IsOllama && _oVision.Text.Trim().Length > 0)
                {
                    var vc = new OllamaChat(_oUrl.Text, _oVision.Text.Trim(), _oVision.Text.Trim().Length > 0 ? 30 : 8);
                    _status.Text += "\r\nModel đọc ảnh " + vc.Model + ": " + (await vc.SupportsVisionAsync(CancellationToken.None) ? "có vision (nhận ảnh)." : "KHÔNG có vision — sẽ không đọc được phiếu QPN.");
                }
            }
            catch (Exception e) { _status.Text = "Lỗi: " + e.Message; }
        }

        bool SaveAll()
        {
            try
            {
                if (_key.Text.Trim().Length > 0) { _keys.Save(_key.Text.Trim()); _key.Clear(); }
                Env.Settings.Save(Current());
                RefreshKeyState();
                return true;
            }
            catch (Exception e) { _status.Text = "Không lưu được: " + e.Message; return false; }
        }
    }
}
