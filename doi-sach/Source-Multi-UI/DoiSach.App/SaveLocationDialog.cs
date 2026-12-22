using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using DoiSach.Engine;

namespace DoiSach.App
{
    public sealed class SaveLocationDialog : Form
    {
        static readonly string[] StructureKeys =
        {
            SaveLocationConfig.StructModelMonth,
            SaveLocationConfig.StructMonthModel,
            SaveLocationConfig.StructModelOnly,
            SaveLocationConfig.StructMonthOnly,
            SaveLocationConfig.StructCustom,
        };

        static readonly string[] StructureLabels =
        {
            "Model \\ Tháng",
            "Tháng \\ Model",
            "Chỉ theo Model",
            "Chỉ theo Tháng",
            "Mẫu tùy chỉnh…",
        };

        static readonly string[] ModelModeKeys =
        {
            SaveLocationConfig.ModelModeFull,
            SaveLocationConfig.ModelModeBase,
        };

        static readonly string[] MonthSourceKeys =
        {
            SaveLocationConfig.MonthSourceOccurOrToday,
            SaveLocationConfig.MonthSourceToday,
        };

        readonly CheckBox _enabled = new CheckBox { Text = "Tự động phân thư mục lưu theo tên Model và Tháng", AutoSize = true };
        readonly TextBox _rootDir = new TextBox { Width = 280 };
        readonly Button _browse = new Button { Text = "Chọn…", AutoSize = true };
        readonly Button _clearRoot = new Button { Text = "Xóa", AutoSize = true };
        readonly ComboBox _structure = new ComboBox { Width = 320, DropDownStyle = ComboBoxStyle.DropDownList };
        readonly TextBox _customPattern = new TextBox { Width = 320 };
        readonly ComboBox _modelMode = new ComboBox { Width = 320, DropDownStyle = ComboBoxStyle.DropDownList };
        readonly ComboBox _monthFormat = new ComboBox { Width = 320, DropDownStyle = ComboBoxStyle.DropDown };
        readonly ComboBox _monthSource = new ComboBox { Width = 320, DropDownStyle = ComboBoxStyle.DropDownList };
        readonly TextBox _fallbackModel = new TextBox { Width = 320 };
        readonly CheckBox _directSave = new CheckBox { Text = "Lưu thẳng khi bấm \"Lưu bản mới\" (tự tạo thư mục, không mở hộp thoại chọn)", AutoSize = true };
        readonly Label _preview = new Label { AutoSize = true, MaximumSize = new Size(490, 0), ForeColor = Theme.Ink };
        readonly Label _status = new Label { AutoSize = true, MaximumSize = new Size(510, 0), ForeColor = Color.Firebrick };

        public SaveLocationConfig Result { get; private set; }

        public SaveLocationDialog(
            SaveLocationConfig current,
            string sampleSourcePath = null,
            string sampleSuggestedName = null,
            QpnData sampleQpn = null,
            string sampleModelOverride = null,
            bool stripSmPrefix = true,
            string sampleDateOverride = null)
        {
            var cfg = (current ?? new SaveLocationConfig()).Clone();

            Text = "Thiết lập vị trí lưu";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = MinimizeBox = false;
            StartPosition = FormStartPosition.CenterParent;
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
            Padding = new Padding(20);
            Font = new Font("Segoe UI", 9.5f);
            BackColor = Color.White;
            ForeColor = Theme.Ink;

            _structure.Items.AddRange(StructureLabels);
            _modelMode.Items.AddRange(new object[]
            {
                "Model đầy đủ (vd: A185 Front)",
                "Chỉ mã Model gốc (vd: A185)",
            });
            _monthFormat.Items.AddRange(SaveLocationConfig.MonthFormatPresets);
            _monthSource.Items.AddRange(new object[]
            {
                "Ngày phát sinh QPN (thiếu → tháng hiện tại)",
                "Tháng hiện tại (ngày lưu file)",
            });

            _enabled.Checked = cfg.Enabled;
            _rootDir.Text = cfg.RootDir ?? "";
            _structure.SelectedIndex = Math.Max(0, Array.IndexOf(StructureKeys, SaveLocationConfig.NormalizeStructure(cfg.FolderStructure)));
            _customPattern.Text = string.IsNullOrWhiteSpace(cfg.CustomPattern) ? "{model}\\{month}" : cfg.CustomPattern;
            _modelMode.SelectedIndex = SaveLocationConfig.NormalizeModelMode(cfg.ModelMode) == SaveLocationConfig.ModelModeBase ? 1 : 0;
            _monthFormat.Text = string.IsNullOrWhiteSpace(cfg.MonthFormat) ? "yyyy-MM" : cfg.MonthFormat;
            _monthSource.SelectedIndex = SaveLocationConfig.NormalizeMonthSource(cfg.MonthSource) == SaveLocationConfig.MonthSourceToday ? 1 : 0;
            _fallbackModel.Text = string.IsNullOrWhiteSpace(cfg.FallbackModelFolder) ? "Chua-ro-model" : cfg.FallbackModelFolder;
            _directSave.Checked = cfg.DirectSave;

            var t = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, Dock = DockStyle.Fill };
            void Row(string label, Control c)
            {
                t.Controls.Add(new Label { Text = label, AutoSize = true, Padding = new Padding(0, 6, 10, 0) });
                t.Controls.Add(c);
            }
            void Wide(Control c) { t.Controls.Add(c); t.SetColumnSpan(c, 2); }

            var heading = Theme.Caption("Thiết lập vị trí lưu", 40);
            heading.Font = new Font("Segoe UI Semibold", 14);
            heading.ForeColor = Theme.Accent;
            Wide(heading);
            Wide(_enabled);

            Theme.Action(_browse);
            Theme.Action(_clearRoot);
            var rootRow = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0) };
            _rootDir.Margin = new Padding(0, 4, 6, 0);
            rootRow.Controls.AddRange(new Control[] { _rootDir, _browse, _clearRoot });
            Row("Thư mục gốc", rootRow);

            var rootNote = new Label
            {
                Text = "Để trống = lưu trong thư mục chứa file gốc (hoặc Thư mục xuất khi xử lý hàng loạt).",
                AutoSize = true,
                MaximumSize = new Size(370, 0),
                ForeColor = Theme.Muted,
                Margin = new Padding(3, 0, 0, 6),
            };
            Row("", rootNote);

            Row("Cấu trúc thư mục", _structure);
            Row("Mẫu tùy chỉnh", _customPattern);

            var customNote = new Label
            {
                Text = "Placeholder: {model}, {baseModel}, {item}, {month}, {yyyy}, {mm}, {m}",
                AutoSize = true,
                MaximumSize = new Size(370, 0),
                ForeColor = Theme.Muted,
                Margin = new Padding(3, 0, 0, 6),
            };
            Row("", customNote);

            Row("Tên thư mục Model", _modelMode);
            Row("Định dạng Tháng", _monthFormat);
            Row("Lấy tháng theo", _monthSource);
            Row("Khi thiếu Model", _fallbackModel);
            Wide(_directSave);

            var previewPanel = new Panel
            {
                BackColor = Theme.Surface,
                Padding = new Padding(12, 10, 12, 10),
                Margin = new Padding(0, 10, 0, 6),
                AutoSize = true,
                MinimumSize = new Size(510, 56),
            };
            previewPanel.Controls.Add(_preview);
            Wide(previewPanel);

            var ok = new Button { Text = "Lưu", AutoSize = true };
            var cancel = new Button { Text = "Hủy", AutoSize = true, DialogResult = DialogResult.Cancel };
            Theme.Action(ok, true);
            Theme.Action(cancel);
            var buttons = new FlowLayoutPanel { AutoSize = true, Margin = new Padding(0, 8, 0, 0) };
            buttons.Controls.AddRange(new Control[] { ok, cancel });
            Wide(buttons);
            Wide(_status);

            Controls.Add(t);
            AcceptButton = ok;
            CancelButton = cancel;

            SaveLocationConfig Read() => new SaveLocationConfig
            {
                Enabled = _enabled.Checked,
                RootDir = _rootDir.Text.Trim(),
                FolderStructure = StructureKeys[Math.Max(0, _structure.SelectedIndex)],
                CustomPattern = string.IsNullOrWhiteSpace(_customPattern.Text) ? "{model}\\{month}" : _customPattern.Text.Trim(),
                ModelMode = ModelModeKeys[Math.Max(0, _modelMode.SelectedIndex)],
                MonthFormat = string.IsNullOrWhiteSpace(_monthFormat.Text) ? "yyyy-MM" : _monthFormat.Text.Trim(),
                MonthSource = MonthSourceKeys[Math.Max(0, _monthSource.SelectedIndex)],
                FallbackModelFolder = string.IsNullOrWhiteSpace(_fallbackModel.Text) ? "Chua-ro-model" : _fallbackModel.Text.Trim(),
                DirectSave = _directSave.Checked,
            };

            void SyncStates()
            {
                bool on = _enabled.Checked;
                bool custom = on && StructureKeys[Math.Max(0, _structure.SelectedIndex)] == SaveLocationConfig.StructCustom;
                _rootDir.Enabled = _browse.Enabled = _clearRoot.Enabled = on;
                _structure.Enabled = _modelMode.Enabled = _monthFormat.Enabled = _monthSource.Enabled = _fallbackModel.Enabled = _directSave.Enabled = on;
                _customPattern.Enabled = custom;
            }

            void RefreshPreview()
            {
                SyncStates();
                _status.Text = "";
                var previewCfg = Read();
                var src = string.IsNullOrWhiteSpace(sampleSourcePath)
                    ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "BaoCaoDoiSach.pptx")
                    : sampleSourcePath;
                var fallbackRoot = Path.GetDirectoryName(src) ?? "";
                var qpn = sampleQpn ?? new QpnData
                {
                    BaseModel = "A185",
                    Item = "Front",
                    OccurDate = "17/12/2026",
                    Loi = "Thừa nhựa",
                };
                var suggested = string.IsNullOrWhiteSpace(sampleSuggestedName)
                    ? "(CTMS)_mqis_ĐỐI SÁCH CẢI TIẾN MODEL A185 FRONT LỖI THỪA NHỰA 17.12.2026.pptx"
                    : sampleSuggestedName;
                try
                {
                    var res = SaveLocationResolver.Resolve(previewCfg, fallbackRoot, src, suggested, qpn, sampleModelOverride, null, stripSmPrefix, sampleDateOverride);
                    _preview.Text = "Xem trước đường dẫn lưu:\r\n" + res.FullPath;
                }
                catch (Exception ex)
                {
                    _preview.Text = "Đường dẫn chưa hợp lệ: " + ex.Message;
                }
            }

            _browse.Click += (s, e) =>
            {
                using (var d = new FolderBrowserDialog
                {
                    Description = "Chọn thư mục gốc lưu file đối sách",
                    SelectedPath = Directory.Exists(_rootDir.Text.Trim()) ? _rootDir.Text.Trim() : "",
                })
                {
                    if (d.ShowDialog(this) == DialogResult.OK)
                        _rootDir.Text = d.SelectedPath;
                }
            };
            _clearRoot.Click += (s, e) => _rootDir.Text = "";

            _enabled.CheckedChanged += (s, e) => RefreshPreview();
            _rootDir.TextChanged += (s, e) => RefreshPreview();
            _structure.SelectedIndexChanged += (s, e) => RefreshPreview();
            _customPattern.TextChanged += (s, e) => RefreshPreview();
            _modelMode.SelectedIndexChanged += (s, e) => RefreshPreview();
            _monthFormat.TextChanged += (s, e) => RefreshPreview();
            _monthFormat.SelectedIndexChanged += (s, e) => RefreshPreview();
            _monthSource.SelectedIndexChanged += (s, e) => RefreshPreview();
            _fallbackModel.TextChanged += (s, e) => RefreshPreview();
            _directSave.CheckedChanged += (s, e) => RefreshPreview();

            ok.Click += (s, e) =>
            {
                var candidate = Read();
                if (!string.IsNullOrEmpty(candidate.RootDir))
                {
                    try
                    {
                        candidate.RootDir = Path.GetFullPath(candidate.RootDir);
                    }
                    catch (Exception ex)
                    {
                        _status.Text = "Thư mục gốc không hợp lệ: " + ex.Message;
                        return;
                    }
                }
                Result = candidate;
                DialogResult = DialogResult.OK;
            };

            RefreshPreview();
        }
    }
}
