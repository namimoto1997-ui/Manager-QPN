using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Windows.Forms;

namespace DoiSach.App
{
    internal static class Theme
    {
        internal static readonly Color
            Ink = Color.FromArgb(52, 59, 88),
            Muted = Color.FromArgb(97, 114, 176),
            Accent = Color.FromArgb(46, 125, 233),
            AccentHover = Color.FromArgb(35, 102, 198),
            Periwinkle = Color.FromArgb(122, 162, 247),
            Violet = Color.FromArgb(120, 71, 189),
            VioletLight = Color.FromArgb(152, 84, 241),
            VioletTint = Color.FromArgb(239, 232, 250),
            Paper = Color.FromArgb(230, 231, 237),
            Surface = Color.FromArgb(247, 248, 252),
            Canvas = Color.FromArgb(220, 223, 232),
            Border = Color.FromArgb(205, 209, 223),
            Tint = Color.FromArgb(227, 234, 248);
        internal static void Action(Button b, bool primary = false)
        {
            b.FlatStyle = FlatStyle.Flat;
            b.FlatAppearance.BorderSize = primary ? 0 : 1;
            b.FlatAppearance.BorderColor = Border;
            b.FlatAppearance.MouseOverBackColor = primary ? AccentHover : Tint;
            b.FlatAppearance.MouseDownBackColor = primary ? Ink : Color.FromArgb(209, 221, 245);
            b.MinimumSize = new Size(0, 36);
            b.BackColor = primary && b.Enabled ? Accent : Surface;
            if (primary) b.EnabledChanged += (s,e) => {
                b.BackColor = b.Enabled ? Accent : Tint;
                b.ForeColor = b.Enabled ? Color.White : Muted;
            };
            b.ForeColor = primary ? Color.White : Accent;
            b.Cursor = Cursors.Hand;
            b.Padding = new Padding(8, 3, 8, 3);
            b.Font = new Font("Segoe UI Semibold", 10);
        }

        internal static Label Caption(string text, int height = 38) => new Label {
            Text = text, ForeColor = Ink, Font = new Font("Segoe UI Semibold", 10),
            Dock = DockStyle.Top, Height = height, TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true
        };

        internal static Bitmap Glyph(string glyph, Color color)
        {
            var bmp = new Bitmap(24, 24);
            using (var g = Graphics.FromImage(bmp))
            using (var font = new Font("Segoe MDL2 Assets", 16, GraphicsUnit.Pixel))
            using (var brush = new SolidBrush(color))
            using (var fmt = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            {
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                g.DrawString(glyph,font,brush,new RectangleF(0,0,24,24),fmt);
            }
            return bmp;
        }

        internal sealed class Toolbar : ToolStripProfessionalRenderer
        {
            protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e) { }
            protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e) {
                e.Graphics.Clear(Surface);
                using (var pen = new Pen(Border))
                    e.Graphics.DrawLine(pen, 0, e.ToolStrip.Height - 1, e.ToolStrip.Width, e.ToolStrip.Height - 1);
            }
            protected override void OnRenderButtonBackground(ToolStripItemRenderEventArgs e)
            {
                var b = e.Item;
                using (var brush = new SolidBrush(!b.Enabled ? Paper : b.Selected ? (b.BackColor == Accent ? Ink : Tint) : b.BackColor))
                    e.Graphics.FillRectangle(brush, new Rectangle(Point.Empty, b.Size));
            }
            protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
            {
                TextRenderer.DrawText(e.Graphics, e.Text, e.TextFont, e.TextRectangle,
                    !e.Item.Enabled ? Muted : e.Item.BackColor == Accent ? Color.White : Ink, e.TextFormat);
            }
        }
    }

    public sealed partial class MainForm
    {
        readonly int[] _counts = new int[8];
        readonly Label _aiInfo = Theme.Caption("", 55);
        readonly Button _start = new Button { Size = new Size(198, 44) };
        readonly Panel _welcome = new Panel { Dock = DockStyle.Fill };
        readonly Label _headline = Theme.Caption("", 46), _hint = Theme.Caption("", 44);
        readonly Label _startModelLabel = Theme.Caption("Model nếu bìa không rõ (tùy chọn)", 22);
        readonly TextBox _startModel = new TextBox();
        readonly SplitContainer _workspace = new SplitContainer { Dock = DockStyle.Fill, FixedPanel = FixedPanel.Panel2, SplitterWidth = 8 };
        readonly Panel _preview = new Panel { Dock = DockStyle.Fill };

        readonly Panel _side = new Panel { Dock = DockStyle.Left, Width = 230, BackColor = Theme.Surface, Padding = new Padding(12,8,12,8) };
        readonly Button _alternate = new Button { Size = new Size(194,46) };
        readonly ToolStripLabel _brand = new ToolStripLabel("Đối sách") { Font = new Font("Segoe UI",14,FontStyle.Bold), Margin = new Padding(4,0,16,0) };

        void BuildWorkspace()
        {
            Icon = Cover.AppIcon();
            BackColor = Theme.Paper;
            ForeColor = Theme.Ink;
            _bar.Renderer = new Theme.Toolbar();
            _bar.Font = new Font("Segoe UI Semibold", 10);
            _bar.Padding = new Padding(16, 12, 16, 12);
            _bar.ImageScalingSize = new Size(24,24);
            _bar.BackColor = Theme.Surface;
            _brand.Image = Cover.Logo();
            _brand.ImageScaling = ToolStripItemImageScaling.None;
            _bar.Items.Add(_brand);
            void Tool(ToolStripButton b, string icon)
            {
                var iconColor = b == _bRun ? Color.White : b == _bSet ? Theme.Violet : Theme.Accent;
                b.Image = Theme.Glyph(icon, iconColor);
                b.BackColor = b == _bRun ? Theme.Accent : Theme.Surface;
                b.Padding = new Padding(5, 7, 5, 7);
                b.Margin = new Padding(2, 0, 2, 0);
                _bar.Items.Add(b);
            }
            Tool(_bAdd, "\uE8E5"); Tool(_bBatch, "\uE8B7"); Tool(_bRun, "\uE768");
            Tool(_bSave, "\uE74E"); Tool(_bOpenResult, "\uE8A7"); Tool(_bReport, "\uE9D9"); Tool(_bRetryPreview, "\uE72C"); Tool(_bSaveLoc, "\uE8F4"); Tool(_bSet, "\uE713");
            _bSet.BackColor = Theme.VioletTint;
            _bSet.Alignment = ToolStripItemAlignment.Right;
            _bSaveLoc.Alignment = ToolStripItemAlignment.Right;
            UpdateSaveLocButton();
            _sb.BackColor = Theme.Surface;
            _sb.SizingGrip = false;
            _sb.Padding = new Padding(14, 6, 14, 6);
            _status.ForeColor = Theme.Muted;
            _sb.Items.Add(_file);
            _file.ForeColor = Theme.Accent;
            _file.AutoSize = false;
            _file.Size = new Size(210,22);
            _file.TextAlign = ContentAlignment.MiddleRight;
            _sb.ShowItemToolTips = true;

            var title = Theme.Caption("MỤC BÁO CÁO", 44);
            title.ForeColor = Theme.Muted;
            title.Padding = new Padding(8,0,0,0);
            _tabs.ItemHeight = 46;
            _tabs.Font = new Font("Segoe UI Semibold", 10);
            _tabs.AccessibleName = "Mục báo cáo";
            _tbModel.AccessibleName = "Model";
            _tbLoi.AccessibleName = "Tên lỗi";
            _tbMqis.AccessibleName = "Mã MQIS";
            _tbDate.AccessibleName = "Ngày phát sinh";
            _tbFileName.AccessibleName = "Tên tệp xuất";
            _bAutoName.AccessibleName = "Đặt tên tệp theo quy tắc";
            _tbRuleNote.AccessibleName = "Bổ sung hoặc sửa đổi quy tắc";
            _bApplyRule.AccessibleName = "Áp dụng sửa đổi quy tắc bằng AI";
            _moveTo.AccessibleName = "Chuyển slide sang mục";
            _slides.AccessibleName = "Slide trong mục";
            _tabs.DrawItem += DrawSection;
            _tabs.Cursor = Cursors.Hand;
            _aiInfo.Dock = DockStyle.Bottom;
            _aiInfo.ForeColor = Theme.Muted;
            _side.Controls.AddRange(new Control[] { _tabs, title, _aiInfo });
            _aiInfo.Cursor = Cursors.Hand;
            _aiInfo.Click += (s,e) => { if (!_busy) _bSet.PerformClick(); };

            var area = new Panel { Dock = DockStyle.Fill, Padding = new Padding(12) };
            area.Controls.Add(_workspace);
            _workspace.Panel1.Controls.Add(_preview);
            _workspace.Panel1.Controls.Add(_welcome);
            _workspace.Panel2.Controls.Add(_tabBody);
            _workspace.Panel2Collapsed = true;
            BuildWelcome();
            BuildEditor();

            _strip.Dock = DockStyle.Bottom;
            _strip.Height = 144;
            _strip.Alignment = ListViewAlignment.Left;
            _strip.BorderStyle = BorderStyle.None;
            _strip.ShowItemToolTips = true;
            _big.BackColor = Theme.Canvas;
            _bigCap.AutoEllipsis = true;
            _bigCap.Height = 42;
            _bigCap.Font = new Font("Segoe UI Semibold", 10);
            _bigCap.Padding = new Padding(10, 0, 10, 0);
            _bigCap.ForeColor = Theme.Ink;
            _bigCap.BackColor = Theme.Surface;
            _preview.Controls.AddRange(new Control[] { _big, _bigNote, _bigCap, _strip });
            var body = new Panel { Dock = DockStyle.Fill };
            body.Controls.AddRange(new Control[] { area, _side });
            Controls.AddRange(new Control[] { body, _bar, _sb });
            Resize += (s,e) => _brand.Visible = _res == null || ClientSize.Width >= 1180;

            _bAdd.ToolTipText = "Mở PPTX (Ctrl+O)";
            _bSave.ToolTipText = "Lưu bản mới (Ctrl+S)";
            RefreshStart();
        }

        void DrawSection(object sender, DrawItemEventArgs e)
        {
            if (e.Index < 0) return;
            int m = e.Index + 1;
            bool active = (e.State & DrawItemState.Selected) != 0;
            var r = e.Bounds;
            using (var bg = new SolidBrush(Theme.Surface))
                e.Graphics.FillRectangle(bg, r);
            r.Inflate(0,-3);
            using (var brush = new SolidBrush(active ? Theme.Tint : Theme.Surface))
                e.Graphics.FillRectangle(brush, r);
            if (active)
                using (var bar = new SolidBrush(Theme.Accent))
                    e.Graphics.FillRectangle(bar, new Rectangle(r.X, r.Y + 4, 3, r.Height - 8));
            var color = active ? Theme.Accent : Theme.Ink;
            var format = TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis;
            TextRenderer.DrawText(e.Graphics, _rules.TabNames[m], _tabs.Font,
                new Rectangle(9,r.Y,r.Width-43,r.Height), color, format);
            var badge = new Rectangle(r.Width-30,r.Y+8,24,24);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (var brush = new SolidBrush(active ? Theme.Accent : Theme.Paper))
                e.Graphics.FillEllipse(brush,badge);
            TextRenderer.DrawText(e.Graphics, _counts[m].ToString(), _tabs.Font, badge,
                active ? Color.White : Theme.Muted, format | TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPadding);
            e.DrawFocusRectangle();
        }

        readonly Bitmap _openIcon = Theme.Glyph("\uE8E5", Color.White), _runIcon = Theme.Glyph("\uE768", Color.White);
        readonly Bitmap _batchIcon = Theme.Glyph("\uE8B7", Theme.Accent), _otherIcon = Theme.Glyph("\uE8E5", Theme.Accent);

        void BuildWelcome()
        {
            var card = new Cover();
            _headline.Font = new Font("Segoe UI", 21, FontStyle.Bold);
            _hint.Font = new Font("Segoe UI", 11);
            _hint.ForeColor = Theme.Muted;
            _headline.UseMnemonic = _hint.UseMnemonic = false;
            _headline.Dock = _hint.Dock = DockStyle.None;
            _headline.TextAlign = _hint.TextAlign = ContentAlignment.MiddleCenter;
            Theme.Action(_start, true);
            Theme.Action(_alternate);
            _start.Size = new Size(194,46);
            Disposed += (s,e) => {
                _openIcon.Dispose(); _runIcon.Dispose(); _batchIcon.Dispose(); _otherIcon.Dispose();
            };
            _alternate.TextImageRelation = _start.TextImageRelation = TextImageRelation.ImageBeforeText;
            _start.Click += async (s,e) => { if (_orig == null) PickFile(); else await Normalize(true); };
            _alternate.Click += (s,e) => { if (_orig == null) OpenBatch(Array.Empty<string>()); else PickFile(); };
            _startModelLabel.Dock = DockStyle.None;
            _startModelLabel.TextAlign = ContentAlignment.MiddleCenter;
            _startModelLabel.Font = new Font("Segoe UI", 9);
            _startModel.Dock = DockStyle.None;
            _startModel.AccessibleName = "Model trước khi chuẩn hóa";
            card.Controls.AddRange(new Control[] { _start, _alternate, _headline, _hint, _startModelLabel, _startModel });
            _welcome.Controls.Add(card);
            var flow = new TableLayoutPanel { ColumnCount = 3, RowCount = 1 };
            flow.RowStyles.Add(new RowStyle(SizeType.Percent,100));
            string[] titles = { "Chọn tệp", "Chuẩn hóa", "Lưu bản mới" };
            string[] notes = { "Một hoặc nhiều tệp PPTX", "Kiểm tra và sửa từng slide", "Giữ nguyên tệp gốc" };
            string[] icons = { "\uE8E5", "\uE73E", "\uE74E" };
            for (int i=0;i<3;i++)
            {
                flow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f/3));
                var step = new Panel { Dock = DockStyle.Fill, Margin = new Padding(0), Padding = new Padding(14,8,0,0) };
                var symbol = new PictureBox { Image = Theme.Glyph(icons[i],Theme.Accent), Width = 46,
                    SizeMode = PictureBoxSizeMode.CenterImage, Dock = DockStyle.Left };
                var note = Theme.Caption(notes[i],25);
                note.Font = Font;
                note.ForeColor = Theme.Muted;
                step.Controls.AddRange(new Control[] { note, Theme.Caption(titles[i],24), symbol });
                flow.Controls.Add(step,i,0);
            }
            _welcome.Controls.Add(flow);
            void Arrange()
            {
                int w = Math.Min(900, Math.Max(1,_welcome.Width-48));
                int h = Math.Min(458, Math.Max(322,_welcome.Height-100));
                int y = Math.Max(0,(_welcome.Height-h-86)/2);
                card.SetBounds((_welcome.Width-w)/2,y,w,h);
                flow.SetBounds(card.Left,card.Bottom+14,w,62);
                int center = h/2;
                _headline.SetBounds(32,center-40,Math.Max(1,w-64),50);
                _hint.SetBounds(24,center+10,Math.Max(1,w-48),34);
                _startModelLabel.SetBounds(w/2-175,center+46,350,22);
                _startModel.SetBounds(w/2-175,center+69,350,26);
                _start.Location = new Point(w/2-200,center+105);
                _alternate.Location = new Point(w/2+6,center+105);
            }
            _welcome.Resize += (s,e) => Arrange();
            Arrange();
            DragEnter += (s,e) => card.Highlight(!_busy && e.Data.GetDataPresent(DataFormats.FileDrop));
            DragLeave += (s,e) => card.Highlight(false);
            DragDrop += (s,e) => card.Highlight(false);
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys key)
        {
            if (key == (Keys.Control | Keys.O)) { if (!_busy) PickFile(); return true; }
            if (key == (Keys.Control | Keys.S)) { _bSave.PerformClick(); return true; }
            if (key == (Keys.Control | Keys.Enter) && _orig != null && _res == null) { _start.PerformClick(); return true; }
            if (key == (Keys.Control | Keys.Oemcomma)) { _bSet.PerformClick(); return true; }
            return base.ProcessCmdKey(ref msg,key);
        }

        void RefreshStart()
        {
            bool ready = _res != null;
            _side.Visible = ready;
            _brand.Visible = !ready || ClientSize.Width >= 1180;
            _bAdd.Visible = _bBatch.Visible = _bRun.Visible = _bSave.Visible = _bReport.Visible = ready;
            _alternate.Enabled = !_busy;
            _alternate.Text = _orig == null ? "Xử lý hàng loạt" : "Chọn tệp khác";
            _file.Visible = _orig != null;
            _preview.Visible = ready;
            _welcome.Visible = !ready;
            _startModel.Visible = _startModelLabel.Visible = _orig != null && !ready;
            _startModel.Enabled = !_busy;
            if (ready && _workspace.Panel2Collapsed)
            {
                _workspace.Panel2Collapsed = false;
                _workspace.SplitterDistance = Math.Max(260, _workspace.Width - 376);
                _workspace.Panel2MinSize = 310;
                _workspace.Panel1MinSize = 250;
            }
            if (!ready) _workspace.Panel2Collapsed = true;
            _start.Image = _orig == null ? _openIcon : _runIcon;
            _alternate.Image = _orig == null ? _batchIcon : _otherIcon;
            _headline.Text = _orig == null ? "Chuẩn hóa đối sách" : Path.GetFileName(_orig);
            _hint.Text = _busy ? (string.IsNullOrWhiteSpace(_status.Text) ? "Đang xử lý bản trình chiếu…" : _status.Text) : _orig == null ?
                "Kéo thả tệp PowerPoint (.pptx) vào đây hoặc chọn tệp từ máy tính." :
                "Bản gốc được giữ nguyên. Bạn có thể kiểm tra từng mục trước khi lưu.";
            _start.Text = _busy ? "Đang xử lý…" : _orig == null ? "Chọn tệp PPTX" : "Chuẩn hóa";
        }

        void BuildEditor()
        {
            _tabBody.BackColor = Theme.Surface;
            _tabBody.Padding = new Padding(13, 3, 13, 8);
            var fields = new TableLayoutPanel { Dock = DockStyle.Top, Height = 96, ColumnCount = 3, RowCount = 4 };
            fields.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 38));
            fields.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 34));
            fields.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 28));
            fields.Controls.Add(Theme.Caption("Model"), 0, 0);
            fields.Controls.Add(Theme.Caption("Mã MQIS"), 1, 0);
            fields.Controls.Add(Theme.Caption("Ngày"), 2, 0);
            fields.Controls.Add(_tbModel, 0, 1);
            fields.Controls.Add(_tbMqis, 1, 1);
            fields.Controls.Add(_tbDate, 2, 1);
            fields.Controls.Add(Theme.Caption("Tên lỗi"), 0, 2);
            fields.Controls.Add(_tbLoi, 0, 3);
            fields.SetColumnSpan(_tbLoi, 3);
            for (int i = 0; i < 4; i++) fields.RowStyles.Add(new RowStyle(SizeType.Absolute, i % 2 == 0 ? 20 : 28));
            foreach (var box in new[] { _tbModel, _tbMqis, _tbDate, _tbLoi }) box.Dock = DockStyle.Fill;
            _filePreview.AutoSize = _editNote.AutoSize = false;
            _filePreview.AutoEllipsis = _editNote.AutoEllipsis = true;
            _filePreview.Padding = _editNote.Padding = new Padding(2, 3, 2, 0);
            _filePreview.Dock = DockStyle.Top;
            _filePreview.Height = 22;
            _editNote.Dock = DockStyle.Bottom;
            _editNote.Height = 22;
            _slides.Height = 60;
            _slides.DrawMode = DrawMode.OwnerDrawFixed;
            _slides.ItemHeight = 28;
            _slides.DrawItem += (sender,e) => {
                if (e.Index < 0 || e.Index >= _slides.Items.Count) return;
                bool selected = (e.State & DrawItemState.Selected) != 0;
                using (var fill = new SolidBrush(selected ? Theme.Tint : Theme.Paper))
                    e.Graphics.FillRectangle(fill,e.Bounds);
                var bounds = e.Bounds;
                bounds.Inflate(-6,0);
                TextRenderer.DrawText(e.Graphics, _slides.Items[e.Index].ToString(), e.Font, bounds,
                    selected ? Theme.Accent : Theme.Ink, TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter |
                    TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                e.DrawFocusRectangle();
            };
            var tip = new ToolTip();
            tip.SetToolTip(_tbDate, "Ngày phát sinh (điền vào {date} trong quy tắc tên tệp, vd 03/12/2026).");
            tip.SetToolTip(_tbFileName, "Tên tệp khi Lưu bản mới. Sửa trực tiếp hoặc bấm \"Theo quy tắc\" để tạo lại từ quy-tac.json.");
            tip.SetToolTip(_bAutoName, "Đặt lại tên tệp xuất theo mẫu tenFile trong data\\quy-tac.json.");
            tip.SetToolTip(_tbRuleNote, "Nhập yêu cầu bổ sung hoặc sửa quy tắc (vd: Đổi cỡ chữ thân bài 13, thêm từ khóa KHẨN vào mục 4…). Bấm Enter hoặc nút \"Sửa quy tắc\" để AI sửa trực tiếp vào data\\quy-tac.json (Shift+Enter để xuống dòng).");
            tip.SetToolTip(_bApplyRule, "Dùng AI đọc yêu cầu ở ô bên trái và cập nhật file data\\quy-tac.json.");
            _slides.MouseMove += (sender,e) => {
                int index = _slides.IndexFromPoint(e.Location);
                string text = index < 0 ? "" : _slides.Items[index].ToString();
                if (tip.GetToolTip(_slides) != text) tip.SetToolTip(_slides,text);
            };
            Disposed += (sender,e) => tip.Dispose();
            var move = new Panel { Dock = DockStyle.Top, Height = 40, Padding = new Padding(0, 2, 0, 2) };
            Theme.Action(_bMove);
            Theme.Action(_bApply,true);
            _bMove.Dock = DockStyle.Right;
            var target = new Panel { Dock = DockStyle.Fill, Padding = new Padding(0,5,8,0) };
            target.Controls.Add(_moveTo);
            _moveTo.Dock = DockStyle.Fill;
            move.Controls.AddRange(new Control[] { target, _bMove });
            _bApply.Dock = DockStyle.Bottom;
            _filePreview.ForeColor = Theme.Muted;
            _slides.BorderStyle = BorderStyle.None;
            _slides.BackColor = Theme.Paper;
            _slides.ForeColor = Theme.Ink;
            _slides.IntegralHeight = false;
            _bApply.Height = 38;
            var fileRow = new Panel { Dock = DockStyle.Top, Height = 34, Padding = new Padding(0, 2, 0, 2) };
            Theme.Action(_bAutoName);
            _bAutoName.MinimumSize = new Size(0, 28);
            _bAutoName.Padding = new Padding(6, 1, 6, 1);
            _bAutoName.Dock = DockStyle.Right;
            var fileInputWrap = new Panel { Dock = DockStyle.Fill, Padding = new Padding(0, 2, 6, 0) };
            _tbFileName.Dock = DockStyle.Fill;
            fileInputWrap.Controls.Add(_tbFileName);
            fileRow.Controls.AddRange(new Control[] { fileInputWrap, _bAutoName });
            var ruleCaption = Theme.Caption("Bổ sung / sửa đổi quy tắc (AI)", 24);
            var ruleRow = new Panel { Dock = DockStyle.Top, Height = 54, Padding = new Padding(0, 2, 0, 2) };
            Theme.Action(_bApplyRule);
            _bApplyRule.Dock = DockStyle.Right;
            var ruleInputWrap = new Panel { Dock = DockStyle.Fill, Padding = new Padding(0, 0, 6, 0) };
            _tbRuleNote.Dock = DockStyle.Fill;
            ruleInputWrap.Controls.Add(_tbRuleNote);
            ruleRow.Controls.AddRange(new Control[] { ruleInputWrap, _bApplyRule });
            var heading = Theme.Caption("Thông tin báo cáo", 40);
            heading.Font = new Font("Segoe UI Semibold",12);
            _workspace.SizeChanged += (s,e) => {
                bool compact = _workspace.Height < 500;
                heading.Visible = _workspace.Height >= 530;
                _slides.Height = compact ? 32 : 60;
                ruleRow.Height = compact ? 38 : 54;
                fileRow.Height = compact ? 30 : 34;
                _filePreview.Height = compact ? 18 : 22;
            };
            _tabBody.Controls.AddRange(new Control[] { _editors, Theme.Caption("Nội dung slide", 24), move, _slides,
                Theme.Caption("Slide trong mục", 24), ruleRow, ruleCaption, fileRow, _filePreview, fields, heading, _editNote, _bApply });
            _editors.SizeChanged += (s, e) => { foreach (Control c in _editors.Controls) c.Width = Math.Max(200, _editors.ClientSize.Width - 25); };
        }
    }
}
