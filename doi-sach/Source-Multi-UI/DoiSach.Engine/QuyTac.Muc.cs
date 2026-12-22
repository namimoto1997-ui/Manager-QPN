using System;
using System.Collections.Generic;
using System.Linq;

namespace DoiSach.Engine
{
    public sealed partial class QuyTac
    {
        public bool PreferRules;
        public bool NormalizeCover = true;
        public bool SplitStatusCause = true;
        public bool KeepLastControlOnly = true;
        readonly string[][] keywords = {
            null, null, new[] { "HIỆN TRẠNG" }, new[] { "NGUYÊN NHÂN" },
            new[] { "TẠM THỜI" }, new[] { "CẢI TIẾN", "SẢN XUẤT" },
            new[] { "KIỂM SOÁT", "KIỂM TRA" }, new[] { "HIỆU QUẢ" }
        };
        string[] secondary = { "QUẢN LÍ", "QUẢN LÝ", "LÂU DÀI" };
        readonly double[] titlePoints = new double[8];
        readonly double[] bodyPoints = new double[8];
        readonly bool[] placeholders = { false, false, true, true, true, true, true, true };

        public double TitlePoints(int m) => titlePoints[m] == 0 ? TitleSize : titlePoints[m];
        public double BodyPoints(int m) => bodyPoints[m] == 0 ? BodySize : bodyPoints[m];
        public bool NeedsPlaceholder(int m) => placeholders[m];
        internal bool Matches(int m, string upper) => keywords[m].Any(upper.Contains);

        public int MatchSection(string text)
        {
            var t = Txt.Up(text);
            if (Matches(7, t)) return 7;
            bool status = Matches(2, t), cause = Matches(3, t);
            if (status && cause) return 2;
            if (Matches(4, t)) return 4;
            if (status) return 2;
            if (cause) return 3;
            if (Matches(6, t)) return 6;
            if (Matches(5, t)) return 5;
            return secondary.Any(t.Contains) ? 7 : 0;
        }

        Dictionary<string, object> SectionData(int m)
        {
            var row = new Dictionary<string, object> {
                ["muc"] = m, ["tab"] = TabNames[m], ["tieuDe"] = Titles[m], ["nhanOval"] = Labels[m]
            };
            if (m == 1) row["chuanHoaBia"] = NormalizeCover;
            else
            {
                row["tuKhoa"] = keywords[m].Cast<object>().ToList();
                row["coChuTieuDe"] = titlePoints[m];
                row["coChuThanBai"] = bodyPoints[m];
                row["taoSlideCho"] = placeholders[m];
                if (m == 2) row["tachHienTrangNguyenNhan"] = SplitStatusCause;
                if (m == 6) row["chiGiuKiemSoatCuoi"] = KeepLastControlOnly;
                if (m == 7) row["tuKhoaPhu"] = secondary.Cast<object>().ToList();
            }
            return row;
        }

        static bool Flag(Dictionary<string, object> row, string key, bool fallback)
        {
            if (!row.TryGetValue(key, out var value)) return fallback;
            if (value is bool b) return b;
            throw new FormatException(key + " phải là true hoặc false.");
        }

        static string[] Terms(Dictionary<string, object> row, string key, string[] fallback)
        {
            if (!row.TryGetValue(key, out var value)) return fallback;
            if (!(value is List<object> list) || list.Any(x => string.IsNullOrWhiteSpace(x as string)))
                throw new FormatException(key + " phải là danh sách cụm từ khác rỗng.");
            return list.Cast<string>().Select(Txt.Up).Distinct().ToArray();
        }

        static double Points(Dictionary<string, object> row, string key, int m)
        {
            if (!row.TryGetValue(key, out var size)) return 0;
            if (!(size is double n) || (n != 0 && (n < 1 || n > 400)))
                throw new FormatException(key + " mục " + m + " phải là 0 hoặc 1–400 pt.");
            return n;
        }

        void ReadSections(Dictionary<string, object> root)
        {
            PreferRules = Flag(root, "uuTienTuKhoa", false);
            if (!root.TryGetValue("muc", out var value)) return;
            if (!(value is List<object> rows)) throw new FormatException("muc phải là danh sách.");
            var seen = new HashSet<int>();
            foreach (var item in rows)
            {
                var row = item as Dictionary<string, object>;
                double id = row == null ? 0 : Num(row, "muc", 0);
                if (id < 1 || id > 7 || id != Math.Truncate(id) || !seen.Add((int)id))
                    throw new FormatException("Số mục không hợp lệ hoặc bị trùng: " + id);
                int m = (int)id;
                TabNames[m] = Str(row, "tab", TabNames[m]);
                Titles[m] = Str(row, "tieuDe", Titles[m]);
                Labels[m] = Str(row, "nhanOval", Labels[m]);
                if (m == 1)
                {
                    NormalizeCover = Flag(row, "chuanHoaBia", true);
                    continue;
                }
                keywords[m] = Terms(row, "tuKhoa", keywords[m]);
                placeholders[m] = Flag(row, "taoSlideCho", true);
                titlePoints[m] = Points(row, "coChuTieuDe", m);
                bodyPoints[m] = Points(row, "coChuThanBai", m);
                if (m == 2) SplitStatusCause = Flag(row, "tachHienTrangNguyenNhan", true);
                if (m == 6) KeepLastControlOnly = Flag(row, "chiGiuKiemSoatCuoi", true);
                if (m == 7) secondary = Terms(row, "tuKhoaPhu", secondary);
            }
        }
    }
}
