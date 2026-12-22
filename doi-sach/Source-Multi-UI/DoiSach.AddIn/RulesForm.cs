using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;
using DoiSach.Engine;

namespace DoiSach.AddIn
{
    /// <summary>Form "Quy tắc": sửa tay rules.json (%APPDATA%\DoiSachAddin\rules.json).</summary>
    sealed class RulesForm : Form
    {
        readonly RuleStore _store = Env.Rules;
        readonly DataGridView _kw = Grid(("Từ khóa (trong tiêu đề slide)", 320), ("Mục (1–5)", 80));
        readonly DataGridView _titles = Grid(("Mục", 60), ("Tiêu đề chuẩn", 480));
        readonly DataGridView _labels = Grid(("Mục (1–5)", 80), ("Khi nhãn cũ có chữ (để trống = mọi nhãn)", 260), ("Chữ nhãn tròn chuẩn", 260));
        readonly DataGridView _repl = Grid(("Tìm", 300), ("Thay bằng", 300));
        readonly DataGridView _fonts = Grid(("Font cũ", 300), ("Font mới", 300));
        readonly DataGridView _fmt = Grid(("Mục", 330), ("Giá trị", 260));
        readonly Label _status = new Label { Dock = DockStyle.Bottom, Height = 40, ForeColor = Color.DarkRed, Padding = new Padding(4, 2, 4, 2) };

        public RulesForm()
        {
            Text = "Quy tắc chuẩn hóa — Đối sách";
            StartPosition = FormStartPosition.CenterParent; FormFit.Apply(this, 0.7, 0.8, 900, 620); ShowInTaskbar = false;
            Font = new Font("Segoe UI", 9.5f);
            _titles.AllowUserToAddRows = _titles.AllowUserToDeleteRows = false;
            _titles.Columns[0].ReadOnly = true;
            _fmt.AllowUserToAddRows = _fmt.AllowUserToDeleteRows = false;
            _fmt.Columns[0].ReadOnly = true;
            _fmt.CellDoubleClick += PickColor;

            var tabs = new TabControl { Dock = DockStyle.Fill };
            Tab(tabs, "Từ khóa → mục", _kw, "Xét từ trên xuống, từ khóa đầu tiên có trong tiêu đề quyết định mục. Thêm dòng ở cuối bảng, xóa: chọn dòng rồi bấm Delete.");
            Tab(tabs, "Tiêu đề mục", _titles, "Tiêu đề chuẩn của từng mục (giữ số thứ tự ở đầu).");
            Tab(tabs, "Nhãn tròn", _labels, "Chữ chuẩn của nhãn tròn bên trái mỗi slide.");
            Tab(tabs, "Thay chữ", _repl, "Tìm → thay trên mọi slide (giữ định dạng).");
            Tab(tabs, "Đổi font", _fonts, "Font cũ → font mới.");
            Tab(tabs, "Font / cỡ / màu", _fmt, "Màu dạng RRGGBB (nhấp đúp để chọn màu). Bật/tắt: true/false.");

            var bar = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = true, Padding = new Padding(4) };
            Btn(bar, "Lưu", Save);
            Btn(bar, "Khôi phục mặc định", () =>
            {
                if (MessageBox.Show(this, "Đưa toàn bộ quy tắc về mặc định? (bản hiện tại được sao lưu, Hoàn tác được)", Text, MessageBoxButtons.YesNo) != DialogResult.Yes) return;
                _store.ResetToDefault(); Fill(_store.Load()); Ok("Đã khôi phục mặc định.");
            });
            Btn(bar, "Xuất file…", () =>
            {
                using (var d = new SaveFileDialog { Filter = "Quy tắc (*.json)|*.json", FileName = "rules-doi-sach.json" })
                    if (d.ShowDialog(this) == DialogResult.OK) { var r = Collect(); if (r == null) return; r.Validate(); System.IO.File.WriteAllText(d.FileName, r.ToJson(), new System.Text.UTF8Encoding(false)); Ok("Đã xuất " + d.FileName); }
            });
            Btn(bar, "Nhập file…", () =>
            {
                using (var d = new OpenFileDialog { Filter = "Quy tắc (*.json)|*.json" })
                    if (d.ShowDialog(this) == DialogResult.OK) { Fill(_store.Import(d.FileName)); Ok("Đã nhập và lưu quy tắc từ " + d.FileName); }
            });
            Btn(bar, "Hoàn tác", () =>
            {
                if (!_store.Undo()) { _status.Text = "Chưa có bản cũ để hoàn tác."; return; }
                Fill(_store.Load()); Ok("Đã quay về bản quy tắc trước.");
            });
            Btn(bar, "Đóng", Close);

            Controls.Add(tabs); Controls.Add(_status); Controls.Add(bar);
            var rules = _store.Load(out var warn);
            Fill(rules);
            if (warn != null) _status.Text = warn;
        }

        void Ok(string m) { _status.ForeColor = Color.DarkGreen; _status.Text = m; }

        static DataGridView Grid(params (string h, int w)[] cols)
        {
            var g = new DataGridView { Dock = DockStyle.Fill, AllowUserToAddRows = true, AllowUserToDeleteRows = true, RowHeadersWidth = 28, AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.None, BackgroundColor = SystemColors.Window };
            foreach (var (h, w) in cols) g.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = h, Width = w });
            return g;
        }

        static void Tab(TabControl t, string name, Control c, string hint)
        {
            var p = new TabPage(name);
            p.Controls.Add(c);
            p.Controls.Add(new Label { Text = hint, Dock = DockStyle.Top, AutoSize = true, MaximumSize = new Size(1600, 0), ForeColor = SystemColors.GrayText, Padding = new Padding(2, 4, 0, 0) });
            t.TabPages.Add(p);
        }

        static void Btn(FlowLayoutPanel bar, string text, Action a)
        {
            var b = new Button { Text = text, AutoSize = true };
            b.Click += (s, e) => { try { a(); } catch (Exception ex) { MessageBox.Show(bar.FindForm(), ex.Message, Env.Title, MessageBoxButtons.OK, MessageBoxIcon.Warning); } };
            bar.Controls.Add(b);
        }

        void Fill(RuleSet r)
        {
            _kw.Rows.Clear(); foreach (var k in r.SectionKeywords) _kw.Rows.Add(k.Keyword, k.Section);
            _titles.Rows.Clear(); for (int i = 1; i <= 5; i++) _titles.Rows.Add(i, r.SectionTitles.TryGetValue(i, out var t) ? t : "");
            _labels.Rows.Clear(); foreach (var l in r.Labels) _labels.Rows.Add(l.Section, l.Keyword, l.Text);
            _repl.Rows.Clear(); foreach (var x in r.Replacements) _repl.Rows.Add(x.Find, x.Replace);
            _fonts.Rows.Clear(); foreach (var x in r.FontReplacements) _fonts.Rows.Add(x.Find, x.Replace);
            _fmt.Rows.Clear();
            foreach (var f in RuleSet.Scalars)
            {
                var v = f.Get(r);
                var i = _fmt.Rows.Add(f.Label, v is double d ? d.ToString("0.##", CultureInfo.InvariantCulture) : v is bool b ? (b ? "true" : "false") : v);
                _fmt.Rows[i].Tag = f;
            }
        }

        static IEnumerable<DataGridViewRow> Rows(DataGridView g) => g.Rows.Cast<DataGridViewRow>().Where(r => !r.IsNewRow && r.Cells.Cast<DataGridViewCell>().Any(c => !string.IsNullOrWhiteSpace(Convert.ToString(c.Value))));
        static string S(DataGridViewRow r, int i) => Convert.ToString(r.Cells[i].Value)?.Trim() ?? "";

        static int Section(DataGridViewRow r, int i, string tab)
        {
            if (int.TryParse(S(r, i), out var n) && n >= 1 && n <= 5) return n;
            throw new RuleError("Tab \"" + tab + "\", dòng " + (r.Index + 1) + ": mục phải là số 1–5.");
        }

        /// <summary>Build a RuleSet from the grids (null + message when invalid).</summary>
        RuleSet Collect()
        {
            try
            {
                var r = RuleSet.CreateDefault();
                r.SectionKeywords = Rows(_kw).Select(x => new KeywordRule { Keyword = S(x, 0).ToUpperInvariant(), Section = Section(x, 1, "Từ khóa") }).ToList();
                foreach (var x in Rows(_titles)) r.SectionTitles[int.Parse(S(x, 0))] = S(x, 1);
                r.Labels = Rows(_labels).Select(x => new LabelRule { Section = Section(x, 0, "Nhãn tròn"), Keyword = S(x, 1), Text = S(x, 2) }).ToList();
                r.Replacements = Rows(_repl).Select(x => new ReplaceRule { Find = Convert.ToString(x.Cells[0].Value) ?? "", Replace = Convert.ToString(x.Cells[1].Value) ?? "" }).ToList();
                r.FontReplacements = Rows(_fonts).Select(x => new ReplaceRule { Find = S(x, 0), Replace = S(x, 1) }).ToList();
                foreach (DataGridViewRow row in _fmt.Rows)
                {
                    var f = (RuleSet.Field)row.Tag; var txt = S(row, 1);
                    object v;
                    if (f.Kind == "number")
                    {
                        if (!double.TryParse(txt.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var d)) throw new RuleError("\"" + f.Label + "\" phải là số.");
                        v = d;
                    }
                    else if (f.Kind == "bool")
                    {
                        var t = txt.ToLowerInvariant();
                        if (t == "true" || t == "có" || t == "1") v = true; else if (t == "false" || t == "không" || t == "0") v = false;
                        else throw new RuleError("\"" + f.Label + "\" chỉ nhận true/false.");
                    }
                    else v = txt;
                    f.Set(r, v);
                }
                r.Validate();
                return r;
            }
            catch (RuleError e) { _status.ForeColor = Color.DarkRed; _status.Text = "Chưa lưu: " + e.Message; return null; }
        }

        void Save()
        {
            var r = Collect();
            if (r == null) return;
            _store.Save(r);
            Ok("Đã lưu quy tắc (" + _store.FilePath + "). Bản cũ được sao lưu, bấm Hoàn tác để quay lại.");
        }

        void PickColor(object sender, DataGridViewCellEventArgs e)
        {
            if (e.RowIndex < 0) return;
            var row = _fmt.Rows[e.RowIndex];
            var f = row.Tag as RuleSet.Field;
            if (f == null || !f.Key.EndsWith("Color")) return;
            using (var d = new ColorDialog { FullOpen = true })
            {
                try { d.Color = ColorTranslator.FromHtml("#" + S(row, 1)); } catch { }
                if (d.ShowDialog(this) == DialogResult.OK) row.Cells[1].Value = (d.Color.R.ToString("X2") + d.Color.G.ToString("X2") + d.Color.B.ToString("X2"));
            }
        }
    }
}
