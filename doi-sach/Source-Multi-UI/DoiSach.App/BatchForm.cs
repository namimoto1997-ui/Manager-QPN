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
    internal sealed class BatchForm : Form
    {
        readonly AiSettings settings;
        SaveLocationConfig saveLoc;
        bool syncingOrganize;
        readonly DataGridView grid = new DataGridView {
            Dock = DockStyle.Fill, AllowUserToAddRows = false, AllowUserToDeleteRows = false,
            AllowUserToResizeRows = false, RowHeadersVisible = false, BackgroundColor = Color.White,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect, BorderStyle = BorderStyle.FixedSingle
        };
        readonly Button add = ActionButton("Thêm PPTX…"), remove = ActionButton("Bỏ dòng chọn"),
            folder = ActionButton("Thư mục xuất…"), open = ActionButton("Mở thư mục"),
            setupSave = ActionButton("Thiết lập lưu…"),
            run = ActionButton("Chuẩn hóa tất cả"), stop = ActionButton("Dừng sau file này");
        readonly CheckBox organize = new CheckBox { Text = "Phân thư mục theo Model / Tháng", AutoSize = true, Padding = new Padding(0, 6, 8, 0) };
        readonly Label organizeHint = new Label { AutoSize = true, ForeColor = Theme.Muted, Padding = new Padding(6, 8, 0, 0) };
        readonly TextBox destination = new TextBox { Width = 460, ReadOnly = true };
        readonly TextBox details = new TextBox { Dock = DockStyle.Fill, ReadOnly = true, Multiline = true,
            ScrollBars = ScrollBars.Vertical, BackColor = Color.White };
        readonly Label status = new Label { AutoSize = true, Padding = new Padding(5, 8, 0, 0) };
        readonly ProgressBar progress = new ProgressBar { Dock = DockStyle.Fill, Height = 9 };
        bool running, stopping;
        readonly object saveLock = new object();
        const string Pending = "Chờ";
        static Button ActionButton(string text) => new Button { Text = text, AutoSize = true, Padding = new Padding(4, 2, 4, 2) };
        internal static OpenFileDialog Picker() => new OpenFileDialog {
            Filter = "PowerPoint (*.pptx)|*.pptx", Multiselect = true, Title = "Chọn một hoặc nhiều file đối sách"
        };

        public BatchForm(AiSettings config, string[] paths, SaveLocationConfig saveLocation = null)
        {
            settings = config;
            saveLoc = (saveLocation ?? Program.LoadSaveLocation()).Clone();
            Text = "Chuẩn hóa nhiều file PPTX";
            Font = new Font("Segoe UI", 9.5f);
            Size = new Size(1080, 680);
            MinimumSize = new Size(820, 520);
            StartPosition = FormStartPosition.CenterParent;
            AllowDrop = true;
            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, Padding = new Padding(12) };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            void Row(Control control, float weight = 0)
            {
                layout.RowStyles.Add(weight == 0 ? new RowStyle(SizeType.AutoSize) : new RowStyle(SizeType.Percent, weight));
                layout.Controls.Add(control, 0, layout.RowStyles.Count - 1);
            }
            FlowLayoutPanel Bar(params Control[] controls)
            {
                var panel = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill };
                panel.Controls.AddRange(controls);
                return panel;
            }
            string mode = !settings.Enabled ? "Chỉ dùng quy tắc" : settings.DisplayProvider +
                (settings.UsesMillionPreset ? " · Chỉ phân loại chữ, không gửi ảnh QPN" : " · Gửi chữ và ảnh QPN để xử lý");
            var heading = Theme.Caption("Xử lý hàng loạt", 42);
            heading.Font = new Font("Segoe UI Semibold", 15);
            heading.ForeColor = Theme.Accent;
            Row(heading);
            Row(Bar(add, remove, new Label { Text = mode, AutoSize = true, Padding = new Padding(12, 8, 0, 0) }));
            Row(new Label { AutoSize = true, Text = "Kéo thả tệp PPTX vào bảng. Nhập mã MQIS nếu có và chọn từng dòng để xem chi tiết." });
            void Column(string name, string title, int weight)
            {
                grid.Columns.Add(new DataGridViewTextBoxColumn { Name = name, HeaderText = title, FillWeight = weight,
                    ReadOnly = name != "mqis", SortMode = DataGridViewColumnSortMode.NotSortable });
            }
            Column("input", "File gốc", 30);
            Column("mqis", "Mã MQIS", 13);
            Column("state", "Trạng thái", 17);
            Column("output", "File đã xuất", 40);
            grid.Columns["mqis"].DefaultCellStyle.BackColor = Theme.Tint;
            grid.RowTemplate.Height = 36;
            Row(grid, 65);
            Row(details, 35);
            Row(Bar(folder, destination, open));
            Row(Bar(organize, setupSave, organizeHint));
            Row(progress);
            Row(Bar(run, stop, status));
            BackColor = Theme.Paper;
            ForeColor = Theme.Ink;
            foreach (var button in new[] { add, remove, folder, open, setupSave, run, stop }) Theme.Action(button, button == run);
            grid.EnableHeadersVisualStyles = false;
            grid.ColumnHeadersDefaultCellStyle.Font = new Font("Segoe UI Semibold", 10);
            grid.ColumnHeadersDefaultCellStyle.Padding = new Padding(6,0,0,0);
            grid.DefaultCellStyle.Padding = new Padding(6,0,0,0);
            grid.ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None;
            grid.CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal;
            grid.ColumnHeadersDefaultCellStyle.BackColor = Theme.Ink;
            grid.ColumnHeadersDefaultCellStyle.ForeColor = Color.White;
            grid.ColumnHeadersHeight = 38;
            grid.DefaultCellStyle.SelectionBackColor = Theme.Tint;
            grid.DefaultCellStyle.SelectionForeColor = Theme.Ink;
            grid.GridColor = Theme.Paper;
            grid.BorderStyle = BorderStyle.None;
            Controls.Add(layout);
            grid.CurrentCellChanged += (s, e) => ShowDetails();
            add.Click += (s, e) => {
                using (var d = Picker()) if (d.ShowDialog(this) == DialogResult.OK) AddFiles(d.FileNames);
            };
            remove.Click += (s, e) => {
                foreach (var item in grid.SelectedRows.Cast<DataGridViewRow>().ToArray()) grid.Rows.Remove(item);
                UpdateCount();
            };
            folder.Click += (s, e) => {
                using (var d = new FolderBrowserDialog { Description = "Chọn nơi lưu các file mới", SelectedPath = destination.Text })
                    if (d.ShowDialog(this) == DialogResult.OK) { destination.Text = d.SelectedPath; UpdateCount(); }
            };
            open.Click += (s, e) => {
                if (Directory.Exists(destination.Text))
                    Process.Start(new ProcessStartInfo(destination.Text) { UseShellExecute = true });
            };
            syncingOrganize = true;
            organize.Checked = saveLoc.Enabled;
            syncingOrganize = false;
            UpdateOrganizeHint();
            organize.CheckedChanged += (s, e) => {
                if (syncingOrganize) return;
                saveLoc.Enabled = organize.Checked;
                Program.SaveSaveLocation(saveLoc);
                UpdateOrganizeHint();
            };
            setupSave.Click += (s, e) => {
                using (var d = new SaveLocationDialog(saveLoc))
                {
                    if (d.ShowDialog(this) != DialogResult.OK) return;
                    saveLoc = d.Result;
                    Program.SaveSaveLocation(saveLoc);
                    syncingOrganize = true;
                    organize.Checked = saveLoc.Enabled;
                    syncingOrganize = false;
                    if (saveLoc.Enabled && !string.IsNullOrWhiteSpace(saveLoc.RootDir))
                        destination.Text = saveLoc.RootDir;
                    UpdateOrganizeHint();
                    UpdateCount();
                }
            };
            DragEnter += (s, e) => { if (!running && e.Data.GetDataPresent(DataFormats.FileDrop)) e.Effect = DragDropEffects.Copy; };
            DragDrop += (s, e) => AddFiles(e.Data.GetData(DataFormats.FileDrop) as string[]);
            run.Click += async (s, e) => await RunBatch();
            stop.Click += (s, e) => { stopping = true; stop.Enabled = false; status.Text = "Đang dừng — chờ các file đang chạy hoàn tất."; };
            FormClosing += (s, e) => {
                if (!running) return;
                e.Cancel = true;
                stop.PerformClick();
            };
            stop.Enabled = false;
            AddFiles(paths);
        }

        void UpdateOrganizeHint()
        {
            if (!saveLoc.Enabled)
            {
                organizeHint.Text = "Lưu phẳng vào thư mục xuất";
                return;
            }
            string structName;
            switch (SaveLocationConfig.NormalizeStructure(saveLoc.FolderStructure))
            {
                case SaveLocationConfig.StructMonthModel: structName = "Tháng \\ Model"; break;
                case SaveLocationConfig.StructModelOnly: structName = "Chỉ theo Model"; break;
                case SaveLocationConfig.StructMonthOnly: structName = "Chỉ theo Tháng"; break;
                case SaveLocationConfig.StructCustom: structName = string.IsNullOrWhiteSpace(saveLoc.CustomPattern) ? "{model}\\{month}" : saveLoc.CustomPattern; break;
                default: structName = "Model \\ Tháng"; break;
            }
            organizeHint.Text = "Cấu trúc: " + structName + " (" + saveLoc.MonthFormat + ")";
        }

        void ShowDetails()
        {
            var row = grid.CurrentRow;
            details.Text = row == null ? "" : row.Tag + Environment.NewLine + row.Cells["state"].ToolTipText;
        }

        void UpdateCount()
        {
            var count = grid.Rows.Count;
            remove.Enabled = count > 0;
            run.Enabled = grid.Rows.Cast<DataGridViewRow>().Any(r => string.IsNullOrEmpty(r.Cells["output"].Value as string));
            open.Enabled = Directory.Exists(destination.Text);
            status.Text = count + " file trong danh sách";
            progress.Value = 0;
        }

        void AddFiles(string[] files)
        {
            if (running || files == null) return;
            var known = new HashSet<string>(grid.Rows.Cast<DataGridViewRow>().Select(r => (string)r.Tag), StringComparer.OrdinalIgnoreCase);
            int ignored = 0;
            foreach (var file in files)
            {
                if (!File.Exists(file) || !file.EndsWith(".pptx", StringComparison.OrdinalIgnoreCase) ||
                    Path.GetFileName(file).StartsWith("~$") || !known.Add(Path.GetFullPath(file))) { ignored++; continue; }
                var path = Path.GetFullPath(file);
                if (destination.Text.Length == 0)
                    destination.Text = saveLoc.Enabled && !string.IsNullOrWhiteSpace(saveLoc.RootDir)
                        ? saveLoc.RootDir
                        : Path.Combine(Path.GetDirectoryName(path), "Da-chuan-hoa");
                var row = grid.Rows[grid.Rows.Add(Path.GetFileName(path), Program.MqisFor(path), Pending, "")];
                row.Tag = path;
                row.Cells["input"].ToolTipText = path;
            }
            UpdateCount();
            if (ignored > 0) status.Text += " · Bỏ qua " + ignored + " file trùng hoặc không hợp lệ";
            ShowDetails();
        }

        static (string path, string rel) ProcessFile(string source, string dir, string code, AiSettings config, SaveLocationConfig saveConfig, object ioLock, Action<string> progress, out NormalizeResult result)
        {
            var ai = Program.CreateAi(config, out var note);
            var engine = new ChuanHoa(ai == null ? null : new CachingAi(ai)) {
                Rules = Program.Rules111(), ModelItems = Program.ModelItems(), Spelling = Program.Spelling(),
                MqisCode = code, AiClassifyAll = ai != null, Progress = progress
            };
            var temp = Path.Combine(dir, "." + Guid.NewGuid().ToString("N") + ".tmp");
            try
            {
                result = engine.Run(source, temp);
                if (result.NotDoiSach) return (null, null);
                if (Program.RulesNote != null && Program.RulesNote.Contains("Không đọc"))
                    result.Warnings.Add(Program.RulesNote);
                if (config.Enabled && ai == null && note != null) result.AiErrors.Add(note);
                var effective = (saveConfig ?? new SaveLocationConfig()).Clone();
                effective.RootDir = dir;
                lock (ioLock)
                {
                    var resolved = SaveLocationResolver.Resolve(effective, dir, source, result.SuggestedFileName, result.Qpn, null, engine.Today, engine.Rules.StripSmPrefix);
                    if (!string.IsNullOrEmpty(resolved.TargetDirectory))
                        Directory.CreateDirectory(resolved.TargetDirectory);
                    File.Move(temp, resolved.FullPath);
                    return (resolved.FullPath, resolved.RelativeSubfolder);
                }
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }

        async Task RunBatch()
        {
            if (running || !grid.EndEdit()) return;
            var dir = destination.Text;
            try { Directory.CreateDirectory(dir); }
            catch (Exception ex) { details.Text = "Không tạo được thư mục xuất. " + ex.Message; return; }
            var rows = grid.Rows.Cast<DataGridViewRow>().Where(r => string.IsNullOrEmpty(r.Cells["output"].Value as string)).ToArray();
            if (rows.Length == 0) { status.Text = "Đã xuất hết. Thêm file khác để tiếp tục."; return; }
            running = true;
            stopping = false;
            grid.Columns["mqis"].ReadOnly = true;
            add.Enabled = remove.Enabled = folder.Enabled = organize.Enabled = setupSave.Enabled = run.Enabled = false;
            open.Enabled = stop.Enabled = true;
            progress.Value = 0;
            progress.Maximum = rows.Length;
            int maxConcurrency = settings.Enabled && settings.Provider == "ollama" ? 1 : (settings.Enabled ? 3 : 4);
            int workers = Math.Min(maxConcurrency, rows.Length);
            int saved = 0, errors = 0, skipped = 0, warnings = 0;
            status.Text = "Đang quét đồng loạt (" + workers + " luồng): 0/" + rows.Length;
            foreach (var row in rows)
            {
                var source = (string)row.Tag;
                string code = Convert.ToString(row.Cells["mqis"].Value).Trim();
                if (Program.MqisFor(source) != code) Program.SaveMqis(source, code);
            }
            var saveCfgSnapshot = saveLoc.Clone();
            var gate = new SemaphoreSlim(maxConcurrency);
            try
            {
                var tasks = rows.Select(async row =>
                {
                    await gate.WaitAsync();
                    try
                    {
                        if (stopping) return;
                        var source = (string)row.Tag;
                        string code = Convert.ToString(row.Cells["mqis"].Value).Trim();
                        var state = row.Cells["state"];
                        state.Value = "Đang xử lý";
                        state.ToolTipText = "";
                        if (grid.CurrentRow == row) ShowDetails();
                        Action<string> rowProgress = msg =>
                        {
                            if (string.IsNullOrEmpty(msg) || IsDisposed || !IsHandleCreated) return;
                            try { BeginInvoke(new Action(() => { if (!IsDisposed && running && string.IsNullOrEmpty(row.Cells["output"].Value as string)) state.Value = msg; })); }
                            catch { }
                        };
                        try
                        {
                            var item = await Task.Run(() =>
                            {
                                var (path, rel) = ProcessFile(source, dir, code, settings, saveCfgSnapshot, saveLock, rowProgress, out var result);
                                return (path, rel, result);
                            });
                            state.ToolTipText = item.result.Summary();
                            if (item.path == null) { skipped++; state.Value = "Bỏ qua"; }
                            else
                            {
                                saved++;
                                row.Cells["output"].Value = string.IsNullOrEmpty(item.rel)
                                    ? Path.GetFileName(item.path)
                                    : Path.Combine(item.rel, Path.GetFileName(item.path));
                                row.Cells["output"].ToolTipText = item.path;
                                row.Cells["mqis"].ReadOnly = true;
                                state.ToolTipText = item.path + Environment.NewLine + state.ToolTipText;
                                bool aiError = item.result.AiErrors.Count > 0;
                                bool review = aiError || item.result.Warnings.Count > 0;
                                if (review) warnings++;
                                state.Value = aiError ? "Đã lưu · AI lỗi" : review ? "Đã lưu · Xem lại" : "Đã lưu";
                                state.Style.ForeColor = review ? Color.SaddleBrown : Color.DarkGreen;
                            }
                        }
                        catch (Exception ex)
                        {
                            errors++;
                            state.Value = "Lỗi";
                            state.Style.ForeColor = Color.Firebrick;
                            state.ToolTipText = ex.Message;
                        }
                        progress.Value++;
                        status.Text = "Đang quét đồng loạt (" + workers + " luồng): " + progress.Value + "/" + rows.Length;
                        if (grid.CurrentRow == row) ShowDetails();
                    }
                    finally
                    {
                        gate.Release();
                    }
                }).ToArray();
                await Task.WhenAll(tasks);
            }
            finally
            {
                gate.Dispose();
                running = false;
                grid.Columns["mqis"].ReadOnly = false;
                foreach (DataGridViewRow item in grid.Rows)
                    item.Cells["mqis"].ReadOnly = !string.IsNullOrEmpty(item.Cells["output"].Value as string);
                stop.Enabled = false;
                add.Enabled = remove.Enabled = folder.Enabled = organize.Enabled = setupSave.Enabled = true;
                run.Enabled = grid.Rows.Cast<DataGridViewRow>().Any(r => string.IsNullOrEmpty(r.Cells["output"].Value as string));
                run.Text = "Chạy file chưa lưu";
                status.Text = (stopping ? "Đã dừng. " : "") + $"Đã lưu {saved} · Cần xem {warnings} · Bỏ qua {skipped} · Lỗi {errors}";
            }
        }
    }
}
