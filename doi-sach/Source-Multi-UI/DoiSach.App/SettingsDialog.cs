using System;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using DoiSach.Engine;

namespace DoiSach.App
{
    public sealed class SettingsDialog : Form
    {
        readonly CheckBox _on = new CheckBox { Text = "Dùng AI (tắt = chỉ chạy quy tắc)", AutoSize = true };
        readonly TextBox _url = new TextBox { Width = 300 };
        readonly ComboBox _text = new ComboBox { Width = 300 };
        readonly ComboBox _vision = new ComboBox { Width = 300 };
        readonly NumericUpDown _timeout = new NumericUpDown { Minimum = 15, Maximum = 300, Width = 80 };
        readonly Label _status = new Label { AutoSize = true, MaximumSize = new Size(520, 0), ForeColor = Theme.Muted };
        public AiSettings Result { get; private set; }
        readonly ComboBox _provider = new ComboBox { Width = 300, DropDownStyle = ComboBoxStyle.DropDownList };
        readonly TextBox _key = new TextBox { Width = 300, UseSystemPasswordChar = true };
        static readonly string[] Providers = { "ollama", "muse2api", "xingchi", "100milion", "codexposta" };
        string Selected => Providers[_provider.SelectedIndex];

        public SettingsDialog(AiSettings s)
        {
            _provider.Items.AddRange(new object[] { "Ollama", "Muse2API", "Xingchi", "100milionseek", "Codex Fosta" });
            Text = "Cài đặt AI";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = MinimizeBox = false;
            StartPosition = FormStartPosition.CenterParent;
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
            Padding = new Padding(20);
            Font = new Font("Segoe UI", 9.5f);
            _on.Checked = s.Enabled;
            _timeout.Value = Math.Max(15, Math.Min(300, s.TimeoutSeconds));
            var t = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, Dock = DockStyle.Fill };
            void Row(string label, Control c)
            {
                t.Controls.Add(new Label { Text = label, AutoSize = true, Padding = new Padding(0, 6, 6, 0) });
                t.Controls.Add(c);
            }
            void Wide(Control c) { t.Controls.Add(c); t.SetColumnSpan(c, 2); }
            BackColor = Color.White;
            ForeColor = Theme.Ink;
            var heading = Theme.Caption("Kết nối dịch vụ AI", 44);
            heading.Font = new Font("Segoe UI Semibold", 14);
            heading.ForeColor = Theme.Accent;
            Wide(heading);
            Wide(_on);
            Row("Dịch vụ AI", _provider);
            Row("API key", _key);
            Row("Địa chỉ API", _url);
            Row("Model chữ", _text);
            Row("Model đọc ảnh", _vision);
            Row("Chờ tối đa (giây/lần)", _timeout);
            var note = new Label { AutoSize = true, MaximumSize = new Size(445, 0), ForeColor = Theme.Muted };
            Wide(note);
            var test = new Button { Text = "Kiểm tra kết nối", AutoSize = true };
            var ok = new Button { Text = "Lưu", AutoSize = true };
            var cancel = new Button { Text = "Hủy", AutoSize = true, DialogResult = DialogResult.Cancel };
            var buttons = new FlowLayoutPanel { AutoSize = true };
            buttons.Controls.AddRange(new Control[] { test, ok, cancel });
            Theme.Action(test);
            Theme.Action(ok, true);
            Theme.Action(cancel);
            Wide(buttons);
            Wide(_status);
            Controls.Add(t);
            AcceptButton = ok; CancelButton = cancel;

            AiSettings Read()
            {
                var cfg = AiSettings.FromJson(MiniJson.Serialize(s.ToDict()));
                cfg.Enabled = _on.Checked;
                cfg.Provider = Selected;
                cfg.TimeoutSeconds = (int)_timeout.Value;
                var url = _url.Text.Trim();
                var model = _text.Text.Trim();
                if (Selected == "ollama")
                {
                    if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || (uri.Scheme != "http" && uri.Scheme != "https"))
                        throw new AiError("Kiểm tra địa chỉ Ollama.");
                    if (model.Length == 0) throw new AiError("Nhập model chữ.");
                    cfg.OllamaUrl = url; cfg.OllamaModel = model; cfg.OllamaVisionModel = _vision.Text.Trim();
                }
                if (Selected == "muse2api") cfg.MuseUrl = MuseChat.NormalizeUrl(url);
                if (Selected == "xingchi") cfg.XingchiModel = model.Length > 0 ? model : XingchiChat.DefaultModel;
                if (Selected == "100milion") { cfg.MillionUrl = AiSettings.MillionEndpoint; cfg.MillionModel = AiSettings.MillionDefault; }
                if (Selected == "codexposta")
                {
                    cfg.PostaUrl = AiSettings.FostaUrl;
                    cfg.PostaModel = model.Length == 0 ? AiSettings.FostaModel : model;
                }
                return cfg;
            }

            void Hint()
            {
                if (Selected == "ollama") { note.Text = "Ollama dùng model chữ và model đọc ảnh QPN riêng."; return; }
                bool saved = false;
                try { saved = Program.Keys.For(Read()).HasKey; } catch (AiError) { }
                note.Text = (saved ? "Để trống để giữ khóa đã lưu. " : "Khóa được mã hóa theo tài khoản Windows. ") +
                    (Selected == "100milion"
                        ? "App chỉ gửi chữ để phân loại slide. Kiểm tra Model, tên lỗi và ngày nếu phiếu QPN là ảnh."
                        : "Khi bật AI, app gửi phần chữ và ảnh QPN đến dịch vụ đã chọn.");
            }
            _provider.SelectedIndexChanged += (sender, args) =>
            {
                _key.Clear();
                _status.Text = "";
                bool local = Selected == "ollama";
                _key.Enabled = !local;
                _url.ReadOnly = !(local || Selected == "muse2api");
                _text.Items.Clear(); _vision.Items.Clear();
                _text.Enabled = Selected != "muse2api" && Selected != "100milion";
                _vision.Enabled = local;
                _url.Text = local ? s.OllamaUrl : Selected == "muse2api" ? (string.IsNullOrWhiteSpace(s.MuseUrl) ? MuseChat.Endpoint : s.MuseUrl) :
                    Selected == "xingchi" ? XingchiChat.BaseUrl : Selected == "100milion" ? AiSettings.MillionEndpoint : AiSettings.FostaUrl;
                _text.Text = local ? s.OllamaModel : Selected == "muse2api" ? MuseChat.Spark :
                    Selected == "xingchi" ? s.XingchiModel : Selected == "100milion" ? AiSettings.MillionDefault :
                    s.UsesFostaPreset ? s.PostaModel : AiSettings.FostaModel;
                if (Selected == "codexposta")
                    _text.Items.AddRange(new object[] { AiSettings.FostaModel, "gpt-6.2-astra", "gpt-6-luna" });
                _vision.Text = local ? s.OllamaVisionModel : Selected == "100milion" ? "Chỉ xử lý chữ" : "Dùng chung model chữ";
                Hint();
            };
            _url.TextChanged += (sender, args) => { _status.Text = ""; Hint(); };
            _key.TextChanged += (sender, args) => {
                if (_key.TextLength > 0 && !_on.Checked) _on.Checked = true;
                _status.Text = "";
            };
            _provider.SelectedIndex = Math.Max(0, Array.IndexOf(Providers, s.Provider));

            IChatModel Chat(AiSettings cfg)
            {
                if (cfg.Provider == "ollama") return new OllamaChat(cfg.OllamaUrl, cfg.OllamaModel, 15);
                var key = string.IsNullOrWhiteSpace(_key.Text) ? Program.Keys.For(cfg).Load() : _key.Text.Trim();
                if (key.Any(char.IsWhiteSpace)) throw new AiError("API key không được chứa khoảng trắng.");
                if (cfg.Provider == "muse2api") return new MuseChat(key, 15, cfg.MuseUrl);
                if (cfg.IsGateway) return new GatewayChat(cfg, key, 15);
                return new XingchiChat(key, cfg.XingchiModel, 15);
            }
            void Lock(bool value)
            {
                test.Enabled = ok.Enabled = _provider.Enabled = _url.Enabled = _on.Enabled = _timeout.Enabled = !value;
                _vision.Enabled = !value && Selected == "ollama";
                _key.Enabled = !value && Selected != "ollama";
                _text.Enabled = !value && Selected != "muse2api" && Selected != "100milion";
            }
            test.Click += async (o, e) =>
            {
                Lock(true);
                _status.Text = "Đang kiểm tra danh sách model…";
                try
                {
                    var list = await Chat(Read()).ListModelsAsync(CancellationToken.None);
                    if (IsDisposed) return;
                    foreach (var cb in Selected == "ollama" ? new[] { _text, _vision } : new[] { _text })
                    {
                        var old = cb.Text;
                        cb.Items.Clear(); cb.Items.AddRange(list.Cast<object>().ToArray()); cb.Text = old;
                    }
                    _status.Text = "Đã kết nối. Có " + list.Count + " model." +
                        (_text.Text.Length > 0 && !list.Contains(_text.Text.Trim()) ? " Không thấy model đã chọn." : "");
                }
                catch (Exception ex) { if (!IsDisposed) _status.Text = ex is AiError ? ex.Message : "Không đọc được danh sách model."; }
                finally { if (!IsDisposed) Lock(false); }
            };
            ok.Click += async (o, e) =>
            {
                Lock(true);
                try
                {
                    if (!_on.Checked && _key.TextLength == 0)
                    {
                        Result = AiSettings.FromJson(MiniJson.Serialize(s.ToDict()));
                        if (Selected == "muse2api" && _url.Text.Trim().Length > 0)
                            Result.MuseUrl = MuseChat.NormalizeUrl(_url.Text.Trim());
                        Result.Enabled = false;
                    }
                    else
                    {
                        var cfg = Read();
                        var chat = Chat(cfg);
                        if (chat is GatewayChat gateway && string.IsNullOrEmpty(cfg.ActiveModel))
                        {
                            _status.Text = "Đang tìm model…";
                            var model = await gateway.PickModel(CancellationToken.None);
                            if (IsDisposed || DialogResult == DialogResult.Cancel) return;
                            if (cfg.Provider == "100milion") cfg.MillionModel = model;
                            else cfg.PostaModel = model;
                        }
                        if (cfg.Provider != "ollama" && !string.IsNullOrWhiteSpace(_key.Text))
                            Program.Keys.For(cfg).Save(_key.Text);
                        Result = cfg;
                    }
                    DialogResult = DialogResult.OK;
                }
                catch (Exception ex) { if (!IsDisposed) _status.Text = ex is AiError ? ex.Message : "Không lưu được cấu hình AI."; }
                finally { if (!IsDisposed) Lock(false); }
            };
        }
    }
}
