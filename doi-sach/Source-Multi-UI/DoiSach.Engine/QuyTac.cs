using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace DoiSach.Engine
{
    /// <summary>
    /// TOÀN BỘ quy tắc chuẩn hóa nằm ở MỘT file: data\quy-tac.json (Gia yêu cầu 14/12/2026).
    /// App đọc file này mỗi lần mở; sửa file rồi mở lại app là đổi cách chạy, không cần build lại.
    /// File chưa có → app tự tạo với giá trị mặc định đúng quy tắc đã chốt.
    /// Bảng Model–Item và từ điển chính tả vẫn là 2 file riêng (data\Bang-Model-Item.csv, data\chinh-ta.txt),
    /// quy-tac.json chỉ ghi tên 2 file đó.
    /// </summary>
    public sealed partial class QuyTac
    {
        // ---- mục (muc 1 = Bìa, 2..7 = 1..6)
        public string[] TabNames = { "", "Bìa", "1. Hiện trạng", "2. Nguyên nhân", "3. Xử lí tạm thời", "4. Đối sách cải tiến", "5. Đối sách kiểm soát", "6. Hiệu quả cải tiến" };
        public string[] Titles = { "", "", "1. HIỆN TRẠNG", "2. NGUYÊN NHÂN", "3. XỬ LÍ TẠM THỜI", "4. ĐỐI SÁCH CẢI TIẾN", "5. ĐỐI SÁCH KIỂM SOÁT", "6. HIỆU QUẢ CẢI TIẾN" };
        public string[] Labels = { "", "", "Hiện trạng", "Nguyên nhân", "Xử lí tạm thời", "Đối sách cải tiến", "Đối sách kiểm soát", "Hiệu quả cải tiến" };

        // ---- font + cỡ chữ (pt)
        public string Font = "Times New Roman";
        public double CoverSize = 24; public bool CoverBold = true;
        public double TitleSize = 16; public bool TitleBold = true;
        public double BodySize = 12;
        public double OvalSize = 12; public bool OvalBold = true;
        public double CaptionSize = 8;   // chú thích ảnh
        public double TagSize = 8;       // nhãn Trước/Sau cải tiến trên ảnh
        public double LineSpacing = 1.5; // giãn dòng thân bài

        // ---- màu (hex RRGGBB)
        public string TruocColor = "FF0000";
        public string SauColor = "0000FF";
        public string ArrowColor = "0000FF";
        public double ArrowEnlarge = 3.0;      // mũi tên Trước→Sau phóng to gấp mấy lần (chặn bởi khoảng giữa 2 ảnh)
        public double ArrowMaxWidthCm = 2.6;   // bề rộng tối đa của mũi tên sau khi phóng
        public double ArrowMaxHeightCm = 3.4;  // chiều cao tối đa của mũi tên sau khi phóng

        // ---- tên file + bìa + dòng cải tiến ({model} {loi} {date} {mqis} {ngay} {congDoan})
        public string FileNameTemplate = "(CTMS)_{mqis}_ĐỐI SÁCH CẢI TIẾN MODEL {model} LỖI {loi} {date}.pptx";
        public string MqisDefault = "mqis";
        public string CoverLine1 = "ĐỐI SÁCH CẢI TIẾN MODEL {model}";
        public string CoverLine2 = "LỖI {loi}";
        public string ImproveHeader = "Lỗi {loi} (Áp dụng cải tiến {ngay} - Công đoạn {congDoan})";

        // ---- file dữ liệu đi kèm (trong data\)
        public string ModelItemFile = "Bang-Model-Item.csv";
        public string SpellingFile = "chinh-ta.txt";

        // ---- đầu mục Nguyên nhân: chữ chứa từ khóa → đổi thành đầu mục chuẩn
        public string CauseHeading = "Nguyên nhân:";
        public string LeakHeading = "Nguyên nhân lọt lỗi:";
        public List<string> CauseKeywords = new List<string> { "sản xuất", "nguyên nhân", "vấn đề" };
        public List<string> LeakKeywords = new List<string> { "kiểm tra", "lọt", "xuất hàng", "phát hiện", "chảy", "outflow" };

        // ---- làm sạch tên lỗi (mục 4)
        public bool DefectDropLoiPrefix = true;   // không ra "LỖI LỖI"
        public bool DefectRemoveColon = true;     // bỏ dấu ":" trong tên lỗi
        public bool DefectDropGroup = true;       // "Lỗi ngoại quan: Mẻ Rear, …" → chỉ lấy list tên lỗi
        public List<string> DefectGroups = new List<string> { "ngoại quan", "lỗi ngoại quan" };

        // ---- Model: bỏ tiền tố SM- trước khi tra bảng (SM-A185F → A185). Gia chưa chốt riêng, để tắt/bật ở đây.
        public bool StripSmPrefix = true;

        // ---- chữ bị ảnh đè: thu nhỏ cả ảnh lẫn chữ
        public bool ShrinkWhenCovered = true;
        public double ShrinkMinRatio = 0.6;                 // không thu nhỏ hơn 60%
        public List<int> ShrinkFullCheckMuc = new List<int> { 3, 4, 6 };   // Nguyên nhân / Xử lí tạm thời / Kiểm soát: kiểm cả đè ảnh
        public List<int> ShrinkOverflowOnlyMuc = new List<int> { 5, 7 };    // Cải tiến / Hiệu quả: chỉ thu khi chữ tràn đáy slide

        // ---- ký tự mũi tên font ký hiệu → ký tự thường (tránh ô vuông □)
        public Dictionary<string, string> SymbolChars = new Dictionary<string, string>
        {
            { "U+F0E0", "→" }, { "U+F0E1", "↑" }, { "U+F0E2", "←" }, { "U+F0E3", "↓" },
            { "U+F0E8", "→" }, { "U+F0D8", "➢" }, { "U+F0A7", "•" }, { "U+F0B7", "•" },
        };

        // ---- prompt AI đọc phiếu QPN (chép nguyên văn cả khối Symptom)
        public string QpnSystemPrompt = "Bạn đọc chữ trong ảnh phiếu lỗi QC (Quality Problem Notice) tiếng Việt. Chỉ chép nguyên văn, không giải thích, không thêm chữ.";
        public string QpnFieldsPrompt =
            "Ảnh là phiếu lỗi Quality Problem Notice. Chép nguyên văn đúng 5 mục sau, không giải thích:\n" +
            "Model: <mã ở ô Model, vd A185F>\n" +
            "Part name: <chữ ở ô Part name>\n" +
            "Occur Date: <ngày ở ô Occur Date - Ngày phát sinh>\n" +
            "SymptomText: <chép nguyên văn TOÀN BỘ khối chữ dưới [Symptom - Hiện tượng lỗi], gồm cả dòng nhóm lỗi và mọi dòng tên lỗi kèm số lượng, mỗi dòng trên ảnh là 1 dòng chữ>\n" +
            "Symptom: <chỉ các TÊN lỗi trong khối trên, bỏ nhóm lỗi, bỏ số lượng/đơn vị, cách nhau bằng dấu phẩy>\n" +
            "Mục nào không đọc được thì ghi KHÔNG CÓ.";
        public string QpnSymptomPrompt =
            "Trong ô [Symptom - Hiện tượng lỗi], chép nguyên văn TOÀN BỘ khối chữ nằm ngay bên dưới (trước [Cause - Nguyên nhân]), gồm cả dòng nhóm lỗi (vd \"Lỗi ngoại quan :\") và mọi dòng tên lỗi kèm số lượng (vd \"* Mẻ Rear: 9ea\"), mỗi dòng trên ảnh là 1 dòng chữ. Chỉ trả về các dòng đó, không giải thích. Nếu ảnh không phải phiếu QPN hoặc không đọc được thì trả: KHÔNG CÓ";

        // ---- quy tắc bổ sung bằng lời tự nhiên cho AI tham khảo khi phân loại / đọc QPN
        public List<string> CustomRules = new List<string>();

        public static QuyTac Default => new QuyTac();
        public int LineSpacingPct => (int)Math.Round(LineSpacing * 100000);
        public int Sz(double pt) => (int)Math.Round(pt * 100);

        // ================================================================== đọc / ghi file
        /// <summary>Đọc quy-tac.json; file chưa có thì tạo mặc định. File hỏng → dùng mặc định (không chết app).</summary>
        public static QuyTac LoadOrCreate(string path, out string note)
        {
            note = null;
            try
            {
                if (!File.Exists(path))
                {
                    var d = Default;
                    Directory.CreateDirectory(Path.GetDirectoryName(path));
                    File.WriteAllText(path, d.ToJson(), new UTF8Encoding(true));
                    note = "Đã tạo file quy tắc mặc định: " + path;
                    return d;
                }
                return FromJson(File.ReadAllText(path, Encoding.UTF8));
            }
            catch (Exception e)
            {
                note = "Không đọc được quy-tac.json (" + e.Message + ") — dùng quy tắc mặc định.";
                return Default;
            }
        }

        public string ToJson() => MiniJson.Serialize(ToDict()) + "\n";

        public Dictionary<string, object> ToDict()
        {
            var muc = new List<object>();
            for (int m = 1; m <= 7; m++)
                muc.Add(SectionData(m));
            return new Dictionary<string, object>
            {
                { "_huong_dan", new Dictionary<string, object>
                {
                    { "cach_dung", "Sửa file này rồi MỞ LẠI app là áp dụng, không cần build lại. Xóa file → app tạo lại mặc định. Sai cú pháp JSON → app dùng mặc định và báo ở Xem kết quả." },
                    { "muc", "7 mục: tab = tên tab trong app, tieuDe = tiêu đề slide, nhanOval = chữ trong nhãn oval. Không đổi số muc." },
                    { "tuKhoa", "Cụm từ trong tiêu đề hoặc nhãn, có dấu, không phân biệt hoa thường. [] tắt nhóm từ khóa. Ưu tiên mục 7 (hiệu quả), cặp 2+3, rồi 4, 2, 3, 6, 5 và tuKhoaPhu của 7." },
                    { "coChuTieuDe", "0 dùng coChu.tieuDeSlide chung, 1 đến 400 pt áp dụng riêng cho mục này." },
                    { "coChuThanBai", "0 dùng coChu.thanBai chung, 1 đến 400 pt cho khung nội dung chính. Có thể thu nhỏ theo thuNhoKhiBiDe." },
                    { "chuanHoaBia", "Mục 1. false giữ nguyên bìa, vẫn đọc dữ liệu bìa để gợi ý tên file." },
                    { "tachHienTrangNguyenNhan", "Mục 2. Tách slide gộp khi nhận ra hai phần và đủ dữ liệu bố cục. Không tách slide đã chọn mục bằng tay." },
                    { "chiGiuKiemSoatCuoi", "Mục 6. true chuyển các slide kiểm soát trước slide kiểm soát cuối sang mục 5, trừ slide chọn tay." },
                    { "taoSlideCho", "true tạo slide nếu thiếu mục. Với mục 5, bổ sung đủ theo số lỗi." },
                    { "uuTienTuKhoa", "true ưu tiên mục nhận diện được trước AI. Chọn tay luôn ưu tiên cao nhất." },
                    { "coChu", "Cỡ chữ tính bằng pt. dam = in đậm (true/false)." },
                    { "mau", "Màu hex 6 ký tự RRGGBB. muiTenPhongTo = mũi tên giữa ảnh Trước/Sau phóng gấp mấy lần; muiTenRongToiDaCm = bề rộng tối đa." },
                    { "tenFile", "Mẫu tên file xuất. {mqis} = mã anh ghi ở ô Mã MQIS (trống thì lấy maMqisMacDinh), {model} {loi} {date} lấy từ phiếu QPN." },
                    { "fileDuLieu", "Tên 2 file trong data\\: bảng Model–Item và từ điển chính tả." },
                    { "dauMucNguyenNhan", "Đầu mục chứa từ khóa phía sản xuất → dauMucSanXuat; chứa từ khóa phía kiểm tra → dauMucLotLoi." },
                    { "lamSachTenLoi", "boChuLoiLap = không ra LỖI LỖI; boDauHaiCham = bỏ dấu : trong tên lỗi; boNhomLoi = bỏ nhóm lỗi (vd Lỗi ngoại quan:) chỉ lấy list tên lỗi; nhomLoi = các nhóm lỗi đã biết." },
                    { "boTienToSM", "true = bỏ tiền tố SM- ở mã Model trước khi tra bảng (SM-A185F → A185)." },
                    { "thuNhoKhiBiDe", "Chữ bị ảnh đè thì thu nhỏ cả ảnh lẫn chữ. mucKiemDeAnh = mục kiểm cả đè ảnh; mucChiTranDay = mục chỉ thu khi chữ tràn đáy slide; tiLeToiThieu = không thu nhỏ hơn tỉ lệ này." },
                    { "kyTuKyHieu", "Ký tự font ký hiệu (Wingdings) đổi sang ký tự thường, tránh ô vuông. Khóa dạng U+F0E0." },
                    { "promptQpn", "Câu lệnh cho AI đọc ảnh phiếu QPN." },
                    { "quyTacBoSung", "Các quy tắc bổ sung bằng lời tự nhiên cho AI tham khảo khi phân loại slide hoặc đọc phiếu QPN." },
                } },
                { "phienBan", "1.1.1" },
                { "uuTienTuKhoa", PreferRules }, { "muc", muc },
                { "font", Font },
                { "coChu", new Dictionary<string, object>
                {
                    { "bia", CoverSize }, { "biaDam", CoverBold },
                    { "tieuDeSlide", TitleSize }, { "tieuDeSlideDam", TitleBold },
                    { "thanBai", BodySize },
                    { "nhanOval", OvalSize }, { "nhanOvalDam", OvalBold },
                    { "chuThichAnh", CaptionSize }, { "nhanTruocSau", TagSize },
                } },
                { "gianDong", LineSpacing },
                { "mau", new Dictionary<string, object>
                {
                    { "truoc", TruocColor }, { "sau", SauColor }, { "muiTen", ArrowColor },
                    { "muiTenPhongTo", ArrowEnlarge }, { "muiTenRongToiDaCm", ArrowMaxWidthCm }, { "muiTenCaoToiDaCm", ArrowMaxHeightCm },
                } },
                { "tenFile", FileNameTemplate },
                { "maMqisMacDinh", MqisDefault },
                { "biaDong1", CoverLine1 },
                { "biaDong2", CoverLine2 },
                { "dongCaiTien", ImproveHeader },
                { "fileDuLieu", new Dictionary<string, object> { { "bangModelItem", ModelItemFile }, { "chinhTa", SpellingFile } } },
                { "dauMucNguyenNhan", new Dictionary<string, object>
                {
                    { "dauMucSanXuat", CauseHeading }, { "dauMucLotLoi", LeakHeading },
                    { "tuKhoaSanXuat", CauseKeywords.Cast<object>().ToList() },
                    { "tuKhoaLotLoi", LeakKeywords.Cast<object>().ToList() },
                } },
                { "lamSachTenLoi", new Dictionary<string, object>
                {
                    { "boChuLoiLap", DefectDropLoiPrefix }, { "boDauHaiCham", DefectRemoveColon },
                    { "boNhomLoi", DefectDropGroup }, { "nhomLoi", DefectGroups.Cast<object>().ToList() },
                } },
                { "boTienToSM", StripSmPrefix },
                { "thuNhoKhiBiDe", new Dictionary<string, object>
                {
                    { "bat", ShrinkWhenCovered }, { "tiLeToiThieu", ShrinkMinRatio },
                    { "mucKiemDeAnh", ShrinkFullCheckMuc.Cast<object>().ToList() },
                    { "mucChiTranDay", ShrinkOverflowOnlyMuc.Cast<object>().ToList() },
                } },
                { "kyTuKyHieu", SymbolChars.ToDictionary(kv => kv.Key, kv => (object)kv.Value) },
                { "promptQpn", new Dictionary<string, object>
                {
                    { "heThong", QpnSystemPrompt }, { "doc4O", QpnFieldsPrompt }, { "docSymptom", QpnSymptomPrompt },
                } },
                { "quyTacBoSung", CustomRules.Cast<object>().ToList() },
            };
        }

        public static QuyTac FromJson(string json)
        {
            var r = Default;
            var root = MiniJson.Parse(json) as Dictionary<string, object>;
            if (root == null) throw new FormatException("Cần một đối tượng JSON.");
            r.ReadSections(root);
            r.Font = Str(root, "font", r.Font);
            var co = Obj(root, "coChu");
            if (co != null)
            {
                r.CoverSize = Num(co, "bia", r.CoverSize); r.CoverBold = Bool(co, "biaDam", r.CoverBold);
                r.TitleSize = Num(co, "tieuDeSlide", r.TitleSize); r.TitleBold = Bool(co, "tieuDeSlideDam", r.TitleBold);
                r.BodySize = Num(co, "thanBai", r.BodySize);
                r.OvalSize = Num(co, "nhanOval", r.OvalSize); r.OvalBold = Bool(co, "nhanOvalDam", r.OvalBold);
                r.CaptionSize = Num(co, "chuThichAnh", r.CaptionSize); r.TagSize = Num(co, "nhanTruocSau", r.TagSize);
            }
            r.LineSpacing = Num(root, "gianDong", r.LineSpacing);
            var mau = Obj(root, "mau");
            if (mau != null)
            {
                r.TruocColor = Hex(Str(mau, "truoc", r.TruocColor), r.TruocColor);
                r.SauColor = Hex(Str(mau, "sau", r.SauColor), r.SauColor);
                r.ArrowColor = Hex(Str(mau, "muiTen", r.ArrowColor), r.ArrowColor);
                r.ArrowEnlarge = Num(mau, "muiTenPhongTo", r.ArrowEnlarge);
                r.ArrowMaxWidthCm = Num(mau, "muiTenRongToiDaCm", r.ArrowMaxWidthCm);
                r.ArrowMaxHeightCm = Num(mau, "muiTenCaoToiDaCm", r.ArrowMaxHeightCm);
            }
            r.FileNameTemplate = Str(root, "tenFile", r.FileNameTemplate);
            r.MqisDefault = Str(root, "maMqisMacDinh", r.MqisDefault);
            r.CoverLine1 = Str(root, "biaDong1", r.CoverLine1);
            r.CoverLine2 = Str(root, "biaDong2", r.CoverLine2);
            r.ImproveHeader = Str(root, "dongCaiTien", r.ImproveHeader);
            var fd = Obj(root, "fileDuLieu");
            if (fd != null) { r.ModelItemFile = Str(fd, "bangModelItem", r.ModelItemFile); r.SpellingFile = Str(fd, "chinhTa", r.SpellingFile); }
            var dm = Obj(root, "dauMucNguyenNhan");
            if (dm != null)
            {
                r.CauseHeading = Str(dm, "dauMucSanXuat", r.CauseHeading);
                r.LeakHeading = Str(dm, "dauMucLotLoi", r.LeakHeading);
                r.CauseKeywords = StrList(dm, "tuKhoaSanXuat", r.CauseKeywords);
                r.LeakKeywords = StrList(dm, "tuKhoaLotLoi", r.LeakKeywords);
            }
            var ls = Obj(root, "lamSachTenLoi");
            if (ls != null)
            {
                r.DefectDropLoiPrefix = Bool(ls, "boChuLoiLap", r.DefectDropLoiPrefix);
                r.DefectRemoveColon = Bool(ls, "boDauHaiCham", r.DefectRemoveColon);
                r.DefectDropGroup = Bool(ls, "boNhomLoi", r.DefectDropGroup);
                r.DefectGroups = StrList(ls, "nhomLoi", r.DefectGroups);
            }
            r.StripSmPrefix = Bool(root, "boTienToSM", r.StripSmPrefix);
            var tn = Obj(root, "thuNhoKhiBiDe");
            if (tn != null)
            {
                r.ShrinkWhenCovered = Bool(tn, "bat", r.ShrinkWhenCovered);
                r.ShrinkMinRatio = Num(tn, "tiLeToiThieu", r.ShrinkMinRatio);
                r.ShrinkFullCheckMuc = IntList(tn, "mucKiemDeAnh", r.ShrinkFullCheckMuc);
                r.ShrinkOverflowOnlyMuc = IntList(tn, "mucChiTranDay", r.ShrinkOverflowOnlyMuc);
            }
            var kt = Obj(root, "kyTuKyHieu");
            if (kt != null && kt.Count > 0)
                r.SymbolChars = kt.Where(kv => kv.Value is string).ToDictionary(kv => kv.Key.ToUpperInvariant(), kv => (string)kv.Value);
            var pr = Obj(root, "promptQpn");
            if (pr != null)
            {
                r.QpnSystemPrompt = Str(pr, "heThong", r.QpnSystemPrompt);
                r.QpnFieldsPrompt = Str(pr, "doc4O", r.QpnFieldsPrompt);
                r.QpnSymptomPrompt = Str(pr, "docSymptom", r.QpnSymptomPrompt);
            }
            if (root.TryGetValue("quyTacBoSung", out var cr))
            {
                if (!(cr is List<object> crList) || crList.Any(x => !(x is string)))
                    throw new FormatException("quyTacBoSung phải là danh sách chuỗi.");
                r.CustomRules = crList.Cast<string>().Select(x => x.Trim()).Where(x => x.Length > 0).Distinct().ToList();
            }
            return r;
        }

        public void Validate()
        {
            if (string.IsNullOrWhiteSpace(Font) || Font.Length > 64)
                throw new FormatException("Tên font không hợp lệ.");
            void CheckSize(double v, string name)
            {
                if (double.IsNaN(v) || double.IsInfinity(v) || v < 1 || v > 400)
                    throw new FormatException(name + " phải từ 1 đến 400 pt.");
            }
            CheckSize(CoverSize, "Cỡ chữ bìa");
            CheckSize(TitleSize, "Cỡ chữ tiêu đề slide");
            CheckSize(BodySize, "Cỡ chữ thân bài");
            CheckSize(OvalSize, "Cỡ chữ nhãn oval");
            CheckSize(CaptionSize, "Cỡ chữ chú thích ảnh");
            CheckSize(TagSize, "Cỡ chữ nhãn Trước/Sau");
            if (double.IsNaN(LineSpacing) || double.IsInfinity(LineSpacing) || LineSpacing < 0.5 || LineSpacing > 5.0)
                throw new FormatException("Giãn dòng phải từ 0.5 đến 5.0.");
            foreach (var c in new[] { (TruocColor, "màu Trước"), (SauColor, "màu Sau"), (ArrowColor, "màu mũi tên") })
                if (string.IsNullOrEmpty(c.Item1) || !Regex.IsMatch(c.Item1, "^[0-9A-F]{6}$"))
                    throw new FormatException("Màu '" + c.Item2 + "' phải đúng dạng hex 6 ký tự RRGGBB.");
            if (double.IsNaN(ArrowEnlarge) || double.IsInfinity(ArrowEnlarge) || ArrowEnlarge < 0.5 || ArrowEnlarge > 10.0)
                throw new FormatException("Tỉ lệ phóng mũi tên phải từ 0.5 đến 10.");
            if (double.IsNaN(ArrowMaxWidthCm) || double.IsInfinity(ArrowMaxWidthCm) || ArrowMaxWidthCm < 0.2 || ArrowMaxWidthCm > 30.0)
                throw new FormatException("Bề rộng tối đa mũi tên phải từ 0.2 đến 30 cm.");
            if (double.IsNaN(ArrowMaxHeightCm) || double.IsInfinity(ArrowMaxHeightCm) || ArrowMaxHeightCm < 0.2 || ArrowMaxHeightCm > 30.0)
                throw new FormatException("Chiều cao tối đa mũi tên phải từ 0.2 đến 30 cm.");
            if (double.IsNaN(ShrinkMinRatio) || double.IsInfinity(ShrinkMinRatio) || ShrinkMinRatio < 0.1 || ShrinkMinRatio > 1.0)
                throw new FormatException("Tỉ lệ thu nhỏ tối thiểu phải từ 0.1 đến 1.0.");
            foreach (var m in ShrinkFullCheckMuc.Concat(ShrinkOverflowOnlyMuc))
                if (m < 2 || m > 7)
                    throw new FormatException("Số mục trong thuNhoKhiBiDe phải từ 2 đến 7.");
            for (int m = 1; m <= 7; m++)
            {
                if (string.IsNullOrWhiteSpace(TabNames[m])) throw new FormatException("Tên tab mục " + m + " bị trống.");
                if (m >= 2)
                {
                    if (string.IsNullOrWhiteSpace(Titles[m])) throw new FormatException("Tiêu đề mục " + m + " bị trống.");
                    if (string.IsNullOrWhiteSpace(Labels[m])) throw new FormatException("Nhãn oval mục " + m + " bị trống.");
                }
            }
            var requiredStrings = new[]
            {
                (FileNameTemplate, "tenFile"), (CoverLine1, "biaDong1"), (CoverLine2, "biaDong2"),
                (ImproveHeader, "dongCaiTien"), (ModelItemFile, "bangModelItem"), (SpellingFile, "chinhTa"),
                (CauseHeading, "dauMucSanXuat"), (LeakHeading, "dauMucLotLoi"),
                (QpnSystemPrompt, "promptQpn.heThong"), (QpnFieldsPrompt, "promptQpn.doc4O"), (QpnSymptomPrompt, "promptQpn.docSymptom"),
            };
            foreach (var req in requiredStrings)
                if (string.IsNullOrWhiteSpace(req.Item1))
                    throw new FormatException("Trường '" + req.Item2 + "' không được để trống.");
        }

        /// <summary>Kiểm tra hợp lệ, sao lưu bản cũ vào quy-tac-backup và ghi nguyên tử ra file.</summary>
        public static void Save(string path, QuyTac rules, bool backup = true)
        {
            if (rules == null) throw new ArgumentNullException(nameof(rules));
            rules.Validate();
            var full = Path.GetFullPath(path);
            var dir = Path.GetDirectoryName(full);
            Directory.CreateDirectory(dir);
            if (backup && File.Exists(full))
            {
                var backupDir = Path.Combine(dir, "quy-tac-backup");
                Directory.CreateDirectory(backupDir);
                var name = "quy-tac-" + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff", CultureInfo.InvariantCulture) + ".json";
                File.Copy(full, Path.Combine(backupDir, name), true);
                foreach (var old in Directory.GetFiles(backupDir, "quy-tac-*.json").OrderByDescending(x => x, StringComparer.Ordinal).Skip(30))
                    try { File.Delete(old); } catch { }
            }
            var tmp = full + ".tmp";
            File.WriteAllText(tmp, rules.ToJson(), new UTF8Encoding(true));
            if (File.Exists(full)) File.Delete(full);
            File.Move(tmp, full);
        }

        static Dictionary<string, object> Obj(Dictionary<string, object> d, string k) =>
            d.TryGetValue(k, out var v) ? v as Dictionary<string, object> : null;
        static string Str(Dictionary<string, object> d, string k, string def) =>
            d.TryGetValue(k, out var v) && v is string s && s.Length > 0 ? s : def;
        static double Num(Dictionary<string, object> d, string k, double def) =>
            d.TryGetValue(k, out var v) && v is double n ? n : def;
        static bool Bool(Dictionary<string, object> d, string k, bool def) =>
            d.TryGetValue(k, out var v) && v is bool b ? b : def;
        static List<string> StrList(Dictionary<string, object> d, string k, List<string> def) =>
            d.TryGetValue(k, out var v) && v is List<object> l ? l.OfType<string>().Select(x => x.Trim()).Where(x => x.Length > 0).ToList() : def;
        static List<int> IntList(Dictionary<string, object> d, string k, List<int> def) =>
            d.TryGetValue(k, out var v) && v is List<object> l ? l.OfType<double>().Select(x => (int)x).ToList() : def;
        static string Hex(string s, string def)
        {
            s = (s ?? "").Trim().TrimStart('#').ToUpperInvariant();
            return Regex.IsMatch(s, "^[0-9A-F]{6}$") ? s : def;
        }

        // ================================================================== làm sạch tên lỗi
        static readonly Regex QtyOnly = new Regex(@"^\s*\d+(?:[.,/]\d+)*\s*(e\.?a|pcs?|cái|chiếc|%|ppm)?\s*$", RegexOptions.IgnoreCase);

        /// <summary>
        /// Tên lỗi chuẩn: bỏ nhóm lỗi, bỏ "Lỗi" lặp, bỏ ":", bỏ số lượng.
        /// "Lỗi ngoại quan: Mẻ Rear, Xước Rear" → "Mẻ Rear, Xước Rear"; "Thừa Nhựa: 1ea" → "Thừa Nhựa".
        /// </summary>
        public string CleanDefect(string loi)
        {
            if (string.IsNullOrWhiteSpace(loi)) return loi;
            var parts = new List<string>();
            foreach (var raw in Regex.Split(Txt.Norm(loi), @"(?<!\d),\s*|;\s*"))
            {
                var p = CleanDefectPiece(raw);
                if (p.Length > 0 && !parts.Any(x => Txt.Up(x) == Txt.Up(p))) parts.Add(p);
            }
            return parts.Count > 0 ? string.Join(", ", parts) : loi.Trim();
        }

        public string CleanDefectPiece(string piece)
        {
            var p = (piece ?? "").Trim().TrimStart('-', '*', '+', '•', ' ', '\t');
            // nhóm lỗi đứng trước dấu ":" mà phía sau là tên lỗi (không phải số lượng) → bỏ nhóm
            int ci = p.IndexOf(':');
            if (ci < 0) ci = p.IndexOf('：');
            if (ci > 0)
            {
                var left = p.Substring(0, ci).Trim();
                var right = p.Substring(ci + 1).Trim();
                if (right.Length > 0 && QtyOnly.IsMatch(right)) p = left;                       // "Thừa Nhựa: 1ea"
                else if (DefectDropGroup && right.Length > 0 && IsDefectGroup(left)) p = right; // "Lỗi ngoại quan: Mẻ Rear"
            }
            if (DefectDropLoiPrefix) p = Regex.Replace(p, @"^(?i)lỗi\s+", "").Trim();
            if (DefectRemoveColon) p = Regex.Replace(p, @"\s*[:：]\s*", " ").Trim();
            p = Normalizer.StripQty(p);
            if (DefectDropLoiPrefix) p = Regex.Replace(p, @"^(?i)lỗi\s+", "").Trim();
            return Regex.Replace(p, @"\s{2,}", " ").Trim().TrimEnd(',', '.');
        }

        public bool IsDefectGroup(string left)
        {
            var l = Txt.Low(left).Trim();
            l = Regex.Replace(l, @"^lỗi\s+", "");
            return DefectGroups.Any(g => Txt.Low(g) == l || Txt.Low(Regex.Replace(g, @"^(?i)lỗi\s+", "")) == l);
        }

        /// <summary>Điền mẫu {model} {loi} {date} {mqis} {ngay} {congDoan}.</summary>
        public static string Fill(string template, string model, string loi, string date, string mqis, string ngay = null, string congDoan = null)
        {
            var s = template ?? "";
            s = s.Replace("{model}", model ?? "").Replace("{loi}", loi ?? "")
                 .Replace("{date}", (date ?? "").Replace('/', '.')).Replace("{mqis}", mqis ?? "")
                 .Replace("{ngay}", ngay ?? "").Replace("{congDoan}", congDoan ?? "");
            return Regex.Replace(s, @"\s{2,}", " ").Trim();
        }
    }
}
