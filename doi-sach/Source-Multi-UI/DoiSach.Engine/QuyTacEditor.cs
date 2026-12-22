using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace DoiSach.Engine
{
    /// <summary>Lỗi khi AI đọc hoặc áp dụng thay đổi vào quy-tac.json.</summary>
    public sealed class QuyTacEditError : Exception
    {
        public QuyTacEditError(string message) : base(message) { }
    }

    public sealed class QuyTacEditResult
    {
        public string Summary { get; set; } = "";
        public QuyTac Rules { get; set; }
        public List<string> Changes { get; set; } = new List<string>();
        public string Note { get; set; }
        public string RawReply { get; set; }
        public bool CoverLinesAlreadyMatch { get; set; }
        public bool Changed => Changes.Count > 0 && Rules != null;
    }

    /// <summary>Đọc yêu cầu bổ sung / sửa đổi quy tắc bằng lời tự nhiên, nhờ AI trả về bản vá JSON thưa cho quy-tac.json rồi kiểm tra và gộp an toàn.</summary>
    public static class QuyTacEditor
    {
        static readonly Regex Hex6 = new Regex("^[0-9A-Fa-f]{6}$");

        static readonly Dictionary<string, string> ScalarTypes = new Dictionary<string, string>
        {
            ["uuTienTuKhoa"] = "bool",
            ["font"] = "string",
            ["gianDong"] = "number",
            ["tenFile"] = "string",
            ["maMqisMacDinh"] = "string",
            ["biaDong1"] = "string",
            ["biaDong2"] = "string",
            ["dongCaiTien"] = "string",
            ["boTienToSM"] = "bool",
        };

        static readonly Dictionary<string, Dictionary<string, string>> ObjectSchemas = new Dictionary<string, Dictionary<string, string>>
        {
            ["coChu"] = new Dictionary<string, string>
            {
                ["bia"] = "number", ["biaDam"] = "bool",
                ["tieuDeSlide"] = "number", ["tieuDeSlideDam"] = "bool",
                ["thanBai"] = "number",
                ["nhanOval"] = "number", ["nhanOvalDam"] = "bool",
                ["chuThichAnh"] = "number", ["nhanTruocSau"] = "number",
            },
            ["mau"] = new Dictionary<string, string>
            {
                ["truoc"] = "hex", ["sau"] = "hex", ["muiTen"] = "hex",
                ["muiTenPhongTo"] = "number", ["muiTenRongToiDaCm"] = "number", ["muiTenCaoToiDaCm"] = "number",
            },
            ["fileDuLieu"] = new Dictionary<string, string>
            {
                ["bangModelItem"] = "string", ["chinhTa"] = "string",
            },
            ["dauMucNguyenNhan"] = new Dictionary<string, string>
            {
                ["dauMucSanXuat"] = "string", ["dauMucLotLoi"] = "string",
                ["tuKhoaSanXuat"] = "stringList", ["tuKhoaLotLoi"] = "stringList",
            },
            ["lamSachTenLoi"] = new Dictionary<string, string>
            {
                ["boChuLoiLap"] = "bool", ["boDauHaiCham"] = "bool",
                ["boNhomLoi"] = "bool", ["nhomLoi"] = "stringList",
            },
            ["thuNhoKhiBiDe"] = new Dictionary<string, string>
            {
                ["bat"] = "bool", ["tiLeToiThieu"] = "number",
                ["mucKiemDeAnh"] = "intList", ["mucChiTranDay"] = "intList",
            },
            ["promptQpn"] = new Dictionary<string, string>
            {
                ["heThong"] = "string", ["doc4O"] = "string", ["docSymptom"] = "string",
            },
        };

        public static string SystemPrompt() =>
            "Bạn là trợ lý cập nhật file quy tắc chuẩn hóa báo cáo đối sách PowerPoint (quy-tac.json).\n" +
            "Nhiệm vụ: đọc yêu cầu của người dùng và tạo bản vá JSON THƯA (chỉ chứa những khóa cần thêm/sửa/xóa) áp dụng lên quy-tac.json hiện tại.\n" +
            "CHỈ trả về ĐÚNG 1 đối tượng JSON theo mẫu, không giải thích thêm:\n" +
            "{\"summary\":\"tóm tắt ngắn các thay đổi bằng tiếng Việt\",\"patch\":{...}}\n" +
            "CẤM chép lại các khóa không thay đổi; KHÔNG xuất \"_huong_dan\" hoặc \"phienBan\".\n" +
            "Các khóa hợp lệ trong \"patch\":\n" +
            "- Vô hướng: uuTienTuKhoa (bool), font (string), gianDong (number), tenFile (string), maMqisMacDinh (string), biaDong1 (string), biaDong2 (string), dongCaiTien (string), boTienToSM (bool).\n" +
            "- muc: mảng các đối tượng {\"muc\": 1..7, ...} chỉ gồm các mục cần sửa và các trường thay đổi.\n" +
            "  Ý nghĩa số mục: 1=Bìa, 2=1. Hiện trạng, 3=2. Nguyên nhân, 4=3. Xử lí tạm thời, 5=4. Đối sách cải tiến, 6=5. Đối sách kiểm soát, 7=6. Hiệu quả cải tiến.\n" +
            "  Mục 1 chỉ nhận: tab, tieuDe, nhanOval, chuanHoaBia.\n" +
            "  Mục 2..7 nhận: tab, tieuDe, nhanOval, tuKhoa (string[]), coChuTieuDe (0 hoặc 1..400), coChuThanBai (0 hoặc 1..400), taoSlideCho (bool); riêng mục 2 có tachHienTrangNguyenNhan (bool), mục 6 có chiGiuKiemSoatCuoi (bool), mục 7 có tuKhoaPhu (string[]).\n" +
            "- coChu: {bia, biaDam, tieuDeSlide, tieuDeSlideDam, thanBai, nhanOval, nhanOvalDam, chuThichAnh, nhanTruocSau}.\n" +
            "- mau: {truoc, sau, muiTen (hex 6 ký tự RRGGBB), muiTenPhongTo, muiTenRongToiDaCm, muiTenCaoToiDaCm}.\n" +
            "- fileDuLieu: {bangModelItem, chinhTa}.\n" +
            "- dauMucNguyenNhan: {dauMucSanXuat, dauMucLotLoi, tuKhoaSanXuat, tuKhoaLotLoi}.\n" +
            "- lamSachTenLoi: {boChuLoiLap, boDauHaiCham, boNhomLoi, nhomLoi}.\n" +
            "- thuNhoKhiBiDe: {bat, tiLeToiThieu, mucKiemDeAnh, mucChiTranDay}.\n" +
            "- kyTuKyHieu: {\"U+F0E0\": \"→\"} (đặt null để xóa khóa).\n" +
            "- promptQpn: {heThong, doc4O, docSymptom}.\n" +
            "- quyTacBoSung: string[] — dùng khi người dùng viết quy tắc/yêu cầu hợp lệ mà không biểu diễn hết được bằng các trường cấu trúc ở trên; luôn giữ nguyên các mục cũ trừ khi người dùng bảo sửa/xóa.\n" +
            "Ưu tiên ánh xạ đúng vào các trường cấu trúc ở trên trước. Nếu là quy tắc bổ sung không có trường tương ứng, BẮT BUỘC ghi vào \"quyTacBoSung\" thay vì trả về \"patch\": {}.\n" +
            "Khi thêm phần tử vào danh sách (tuKhoa, nhomLoi, tuKhoaSanXuat, quyTacBoSung...), phải giữ lại các phần tử cũ + phần tử mới trừ khi người dùng yêu cầu thay thế hoặc xóa.\n" +
            "Chỉ trả về {\"summary\":\"Không có thay đổi phù hợp\",\"patch\":{}} nếu nội dung trống, vô nghĩa hoặc yêu cầu không đổi gì.";

        public static string UserPrompt(string instruction, QuyTac current)
        {
            var cur = (current ?? QuyTac.Default).ToDict();
            cur.Remove("_huong_dan");
            return "Yêu cầu bổ sung / sửa đổi quy tắc:\n" + (instruction ?? "").Trim() +
                "\n\nQuy tắc hiện tại (quy-tac.json):\n" + MiniJson.Serialize(cur, false);
        }

        public static async Task<QuyTacEditResult> ApplyWithAiAsync(IChatModel model, string instruction, QuyTac current, CancellationToken ct)
        {
            if (model == null) throw new QuyTacEditError("Chưa cấu hình AI.");
            if (string.IsNullOrWhiteSpace(instruction)) throw new QuyTacEditError("Chưa nhập nội dung bổ sung / sửa đổi quy tắc.");
            if (current == null) current = QuyTac.Default;
            var reply = await model.CompleteAsync(SystemPrompt(), UserPrompt(instruction, current), null, null, ct).ConfigureAwait(false);
            return ApplyReply(reply, current);
        }

        public static QuyTacEditResult ApplyReply(string reply, QuyTac current)
        {
            if (current == null) current = QuyTac.Default;
            var json = MiniJson.ExtractObject(reply);
            if (json == null) throw new QuyTacEditError("AI không trả về JSON hợp lệ.");
            Dictionary<string, object> root;
            try { root = MiniJson.Parse(json) as Dictionary<string, object>; }
            catch (MiniJson.JsonException e) { throw new QuyTacEditError("JSON của AI bị lỗi: " + e.Message); }
            if (root == null) throw new QuyTacEditError("JSON của AI phải là đối tượng {summary, patch}.");

            string summary = "";
            string note = null;
            Dictionary<string, object> patch = null;

            if (root.TryGetValue("patch", out var po))
            {
                foreach (var k in root.Keys)
                    if (k != "summary" && k != "patch" && k != "note" && k != "changes")
                        throw new QuyTacEditError("JSON của AI có trường lạ '" + k + "'.");
                if (root.TryGetValue("summary", out var sm) && sm != null)
                    summary = sm as string ?? throw new QuyTacEditError("'summary' phải là chuỗi.");
                if (root.TryGetValue("note", out var nt) && nt != null)
                    note = nt as string ?? throw new QuyTacEditError("'note' phải là chuỗi.");
                patch = po as Dictionary<string, object> ?? throw new QuyTacEditError("Thiếu đối tượng 'patch' trong JSON của AI.");
            }
            else if (root.Keys.Any(k => ScalarTypes.ContainsKey(k) || ObjectSchemas.ContainsKey(k) || k == "muc" || k == "kyTuKyHieu" || k == "quyTacBoSung"))
            {
                patch = root;
            }
            else
            {
                throw new QuyTacEditError("Thiếu đối tượng 'patch' trong JSON của AI.");
            }

            var before = current.ToDict();
            before.Remove("_huong_dan");
            before.Remove("phienBan");

            var merged = current.ToDict();
            merged.Remove("_huong_dan");

            MergePatch(merged, patch);

            QuyTac updated;
            try
            {
                updated = QuyTac.FromJson(MiniJson.Serialize(merged, false));
                updated.Validate();
            }
            catch (Exception e)
            {
                throw new QuyTacEditError("Quy tắc sau khi sửa không hợp lệ: " + e.Message);
            }

            var after = updated.ToDict();
            after.Remove("_huong_dan");
            after.Remove("phienBan");

            var diffs = Diff(before, after);
            var coverLinesAlreadyMatch = diffs.Count == 0
                && patch.TryGetValue("biaDong1", out var cover1) && cover1 is string line1
                && patch.TryGetValue("biaDong2", out var cover2) && cover2 is string line2
                && line1 == current.CoverLine1 && line2 == current.CoverLine2;
            return new QuyTacEditResult
            {
                Summary = summary.Trim(),
                Note = note,
                RawReply = reply,
                Changes = diffs,
                CoverLinesAlreadyMatch = coverLinesAlreadyMatch,
                Rules = diffs.Count > 0 ? updated : null,
            };
        }

        static void MergePatch(Dictionary<string, object> merged, Dictionary<string, object> patch)
        {
            foreach (var kv in patch)
            {
                var key = kv.Key;
                var val = kv.Value;
                if (key == "_huong_dan")
                    throw new QuyTacEditError("Không được sửa trường '" + key + "'.");
                if (key == "phienBan")
                {
                    if (val is string pv && merged.TryGetValue("phienBan", out var cv) && string.Equals(pv.Trim(), cv as string, StringComparison.Ordinal))
                        continue;
                    throw new QuyTacEditError("Không được sửa trường 'phienBan'.");
                }

                if (ScalarTypes.TryGetValue(key, out var kind))
                {
                    merged[key] = ValidateValue(key, val, kind);
                    continue;
                }

                if (ObjectSchemas.TryGetValue(key, out var schema))
                {
                    var sub = val as Dictionary<string, object> ?? throw new QuyTacEditError("'" + key + "' phải là đối tượng JSON.");
                    var target = merged[key] as Dictionary<string, object> ?? new Dictionary<string, object>();
                    foreach (var sk in sub)
                    {
                        if (!schema.TryGetValue(sk.Key, out var subKind))
                            throw new QuyTacEditError("Trường '" + key + "." + sk.Key + "' không hợp lệ.");
                        target[sk.Key] = ValidateValue(key + "." + sk.Key, sk.Value, subKind);
                    }
                    merged[key] = target;
                    continue;
                }

                if (key == "muc")
                {
                    MergeSections(merged, val);
                    continue;
                }

                if (key == "kyTuKyHieu")
                {
                    var sub = val as Dictionary<string, object> ?? throw new QuyTacEditError("'kyTuKyHieu' phải là đối tượng JSON.");
                    var target = merged["kyTuKyHieu"] as Dictionary<string, object> ?? new Dictionary<string, object>();
                    foreach (var sk in sub)
                    {
                        if (string.IsNullOrWhiteSpace(sk.Key))
                            throw new QuyTacEditError("Khóa trong 'kyTuKyHieu' không được trống.");
                        var normKey = sk.Key.Trim().ToUpperInvariant();
                        if (sk.Value == null || (sk.Value is string ss && ss.Length == 0))
                        {
                            target.Remove(normKey);
                        }
                        else if (sk.Value is string rep)
                        {
                            target[normKey] = rep;
                        }
                        else
                        {
                            throw new QuyTacEditError("Giá trị của 'kyTuKyHieu." + sk.Key + "' phải là chuỗi hoặc null.");
                        }
                    }
                    merged["kyTuKyHieu"] = target;
                    continue;
                }

                if (key == "quyTacBoSung")
                {
                    merged["quyTacBoSung"] = ValidateStringList("quyTacBoSung", val, allowEmpty: true, distinct: true);
                    continue;
                }

                throw new QuyTacEditError("Trường không hợp lệ trong quy tắc: '" + key + "'.");
            }
        }

        static void MergeSections(Dictionary<string, object> merged, object val)
        {
            var patchRows = val as List<object> ?? throw new QuyTacEditError("'muc' phải là danh sách.");
            var targetRows = (merged["muc"] as List<object>).OfType<Dictionary<string, object>>().ToList();
            var seen = new HashSet<int>();

            foreach (var item in patchRows)
            {
                var row = item as Dictionary<string, object> ?? throw new QuyTacEditError("Mỗi phần tử trong 'muc' phải là đối tượng.");
                int m;
                if (row.TryGetValue("muc", out var idObj) && idObj is double idNum && idNum == Math.Truncate(idNum) && idNum >= 1 && idNum <= 7)
                    m = (int)idNum;
                else if (idObj is string idStr && int.TryParse(idStr.Trim(), out var parsedId) && parsedId >= 1 && parsedId <= 7)
                    m = parsedId;
                else
                    throw new QuyTacEditError("Số 'muc' phải là số nguyên từ 1 đến 7.");
                if (!seen.Add(m))
                    throw new QuyTacEditError("Bị trùng mục " + m + " trong patch.");

                var dest = targetRows.First(r => (int)r["muc"] == m);
                foreach (var kv in row)
                {
                    var k = kv.Key;
                    if (k == "muc") continue;
                    if (m == 1)
                    {
                        if (k == "tab" || k == "tieuDe" || k == "nhanOval")
                            dest[k] = ValidateValue("muc[1]." + k, kv.Value, "string");
                        else if (k == "chuanHoaBia")
                            dest[k] = ValidateValue("muc[1]." + k, kv.Value, "bool");
                        else
                            throw new QuyTacEditError("Mục 1 không hỗ trợ trường '" + k + "'.");
                        continue;
                    }

                    if (k == "tab" || k == "tieuDe" || k == "nhanOval")
                        dest[k] = ValidateValue("muc[" + m + "]." + k, kv.Value, "string");
                    else if (k == "tuKhoa")
                        dest[k] = ValidateStringList("muc[" + m + "].tuKhoa", kv.Value, allowEmpty: true, distinct: true);
                    else if (k == "coChuTieuDe" || k == "coChuThanBai")
                    {
                        var num = (double)ValidateValue("muc[" + m + "]." + k, kv.Value, "number");
                        if (num != 0 && (num < 1 || num > 400))
                            throw new QuyTacEditError("muc[" + m + "]." + k + " phải là 0 hoặc 1–400.");
                        dest[k] = num;
                    }
                    else if (k == "taoSlideCho")
                        dest[k] = ValidateValue("muc[" + m + "]." + k, kv.Value, "bool");
                    else if (k == "tachHienTrangNguyenNhan" && m == 2)
                        dest[k] = ValidateValue("muc[2].tachHienTrangNguyenNhan", kv.Value, "bool");
                    else if (k == "chiGiuKiemSoatCuoi" && m == 6)
                        dest[k] = ValidateValue("muc[6].chiGiuKiemSoatCuoi", kv.Value, "bool");
                    else if (k == "tuKhoaPhu" && m == 7)
                        dest[k] = ValidateStringList("muc[7].tuKhoaPhu", kv.Value, allowEmpty: true, distinct: true);
                    else
                        throw new QuyTacEditError("Mục " + m + " không hỗ trợ trường '" + k + "'.");
                }
            }
        }

        static object ValidateValue(string path, object val, string kind)
        {
            switch (kind)
            {
                case "bool":
                    if (val is bool b) return b;
                    if (val is string bs)
                    {
                        var bl = bs.Trim().ToLowerInvariant();
                        if (bl == "true" || bl == "1") return true;
                        if (bl == "false" || bl == "0") return false;
                    }
                    throw new QuyTacEditError("'" + path + "' phải là true/false.");
                case "number":
                    if (val is double d && !double.IsNaN(d) && !double.IsInfinity(d)) return d;
                    if (val is string ns && double.TryParse(ns.Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var pd) && !double.IsNaN(pd) && !double.IsInfinity(pd))
                        return pd;
                    throw new QuyTacEditError("'" + path + "' phải là số.");
                case "string":
                    if (val is string s) return s;
                    throw new QuyTacEditError("'" + path + "' phải là chuỗi.");
                case "hex":
                    if (!(val is string hs)) throw new QuyTacEditError("'" + path + "' phải là chuỗi màu RRGGBB.");
                    var hex = hs.Trim().TrimStart('#').ToUpperInvariant();
                    if (!Hex6.IsMatch(hex)) throw new QuyTacEditError("Màu '" + path + "' phải là hex 6 ký tự RRGGBB (vd FF0000).");
                    return hex;
                case "stringList":
                    return ValidateStringList(path, val, allowEmpty: true, distinct: false);
                case "intList":
                    if (!(val is List<object> il)) throw new QuyTacEditError("'" + path + "' phải là danh sách số.");
                    var ints = new List<object>();
                    foreach (var item in il)
                    {
                        if (!(item is double id) || id != Math.Truncate(id))
                            throw new QuyTacEditError("Phần tử trong '" + path + "' phải là số nguyên.");
                        ints.Add((double)(int)id);
                    }
                    return ints;
                default:
                    throw new QuyTacEditError("Kiểu không hỗ trợ: " + kind);
            }
        }

        static List<object> ValidateStringList(string path, object val, bool allowEmpty, bool distinct)
        {
            if (!(val is List<object> list))
                throw new QuyTacEditError("'" + path + "' phải là danh sách chuỗi.");
            var result = new List<object>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var item in list)
            {
                if (!(item is string s) || string.IsNullOrWhiteSpace(s))
                    throw new QuyTacEditError("Phần tử trong '" + path + "' phải là chuỗi khác rỗng.");
                var trimmed = s.Trim();
                if (!distinct || seen.Add(trimmed))
                    result.Add(trimmed);
            }
            if (!allowEmpty && result.Count == 0)
                throw new QuyTacEditError("'" + path + "' không được rỗng.");
            return result;
        }

        static List<string> Diff(Dictionary<string, object> before, Dictionary<string, object> after)
        {
            var changes = new List<string>();
            foreach (var kv in after)
            {
                var key = kv.Key;
                before.TryGetValue(key, out var oldVal);
                var newVal = kv.Value;

                if (key == "muc")
                {
                    var oldRows = (oldVal as List<object>)?.OfType<Dictionary<string, object>>().ToDictionary(r => Convert.ToInt32(r["muc"]), r => r) ?? new Dictionary<int, Dictionary<string, object>>();
                    var newRows = (newVal as List<object>)?.OfType<Dictionary<string, object>>().ToList() ?? new List<Dictionary<string, object>>();
                    foreach (var nr in newRows)
                    {
                        int m = Convert.ToInt32(nr["muc"]);
                        oldRows.TryGetValue(m, out var or);
                        foreach (var f in nr)
                        {
                            if (f.Key == "muc") continue;
                            object ov = null;
                            or?.TryGetValue(f.Key, out ov);
                            if (!ValuesEqual(ov, f.Value))
                                changes.Add("muc[" + m + "]." + f.Key + ": " + FormatVal(ov) + " → " + FormatVal(f.Value));
                        }
                    }
                    continue;
                }

                if (newVal is Dictionary<string, object> newObj)
                {
                    var oldObj = oldVal as Dictionary<string, object> ?? new Dictionary<string, object>();
                    foreach (var sk in newObj)
                    {
                        oldObj.TryGetValue(sk.Key, out var ov);
                        if (!ValuesEqual(ov, sk.Value))
                            changes.Add(key + "." + sk.Key + ": " + FormatVal(ov) + " → " + FormatVal(sk.Value));
                    }
                    foreach (var sk in oldObj)
                    {
                        if (!newObj.ContainsKey(sk.Key))
                            changes.Add(key + "." + sk.Key + ": " + FormatVal(sk.Value) + " → (đã xóa)");
                    }
                    continue;
                }

                if (!ValuesEqual(oldVal, newVal))
                    changes.Add(key + ": " + FormatVal(oldVal) + " → " + FormatVal(newVal));
            }
            return changes;
        }

        static bool ValuesEqual(object a, object b)
        {
            if (ReferenceEquals(a, b)) return true;
            if (a == null || b == null) return false;
            if (a is double da && b is double db) return Math.Abs(da - db) < 1e-9;
            if (a is int ia && b is double db2) return ia == db2;
            if (a is double da2 && b is int ib) return da2 == ib;
            if (a is List<object> la && b is List<object> lb)
                return la.Count == lb.Count && !la.Where((t, i) => !ValuesEqual(t, lb[i])).Any();
            if (a is Dictionary<string, object> daObj && b is Dictionary<string, object> dbObj)
                return daObj.Count == dbObj.Count && daObj.All(kv => dbObj.TryGetValue(kv.Key, out var vb) && ValuesEqual(kv.Value, vb));
            return Equals(a, b);
        }

        static string FormatVal(object v)
        {
            if (v == null) return "(trống)";
            if (v is bool b) return b ? "true" : "false";
            if (v is double d) return d.ToString("0.##", CultureInfo.InvariantCulture);
            if (v is int i) return i.ToString(CultureInfo.InvariantCulture);
            if (v is string s) return "\"" + s + "\"";
            return MiniJson.Serialize(v, false);
        }
    }
}
