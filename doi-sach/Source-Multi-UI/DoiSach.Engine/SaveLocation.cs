using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace DoiSach.Engine
{
    /// <summary>Cấu hình vị trí lưu tự động theo tên Model và Tháng (data\save-location.json).</summary>
    public sealed class SaveLocationConfig
    {
        public const string StructModelMonth = "model_month";
        public const string StructMonthModel = "month_model";
        public const string StructModelOnly = "model_only";
        public const string StructMonthOnly = "month_only";
        public const string StructCustom = "custom";

        public const string ModelModeFull = "full";
        public const string ModelModeBase = "base";

        public const string MonthSourceOccurOrToday = "occur_or_today";
        public const string MonthSourceToday = "today";

        public static readonly string[] MonthFormatPresets = new[]
        {
            "yyyy-MM",
            "MM-yyyy",
            "Thang MM-yyyy",
            "Tháng MM-yyyy",
            "Thang MM",
            "Tháng MM",
            "TMM-yyyy",
            "yyyy\\Thang MM",
        };

        public bool Enabled = false;
        public string RootDir = "";
        public string FolderStructure = StructModelMonth;
        public string CustomPattern = "{model}\\{month}";
        public string ModelMode = ModelModeFull;
        public string MonthFormat = "yyyy-MM";
        public string MonthSource = MonthSourceOccurOrToday;
        public string FallbackModelFolder = "Chua-ro-model";
        public bool DirectSave = false;

        public SaveLocationConfig Clone() => new SaveLocationConfig
        {
            Enabled = Enabled,
            RootDir = RootDir ?? "",
            FolderStructure = FolderStructure ?? StructModelMonth,
            CustomPattern = CustomPattern ?? "{model}\\{month}",
            ModelMode = ModelMode ?? ModelModeFull,
            MonthFormat = MonthFormat ?? "yyyy-MM",
            MonthSource = MonthSource ?? MonthSourceOccurOrToday,
            FallbackModelFolder = FallbackModelFolder ?? "Chua-ro-model",
            DirectSave = DirectSave,
        };

        public Dictionary<string, object> ToDict() => new Dictionary<string, object>
        {
            ["enabled"] = Enabled,
            ["rootDir"] = RootDir ?? "",
            ["folderStructure"] = NormalizeStructure(FolderStructure),
            ["customPattern"] = string.IsNullOrWhiteSpace(CustomPattern) ? "{model}\\{month}" : CustomPattern.Trim(),
            ["modelMode"] = NormalizeModelMode(ModelMode),
            ["monthFormat"] = string.IsNullOrWhiteSpace(MonthFormat) ? "yyyy-MM" : MonthFormat.Trim(),
            ["monthSource"] = NormalizeMonthSource(MonthSource),
            ["fallbackModelFolder"] = string.IsNullOrWhiteSpace(FallbackModelFolder) ? "Chua-ro-model" : FallbackModelFolder.Trim(),
            ["directSave"] = DirectSave,
        };

        public static SaveLocationConfig FromJson(string json)
        {
            var cfg = new SaveLocationConfig();
            if (string.IsNullOrWhiteSpace(json)) return cfg;
            try
            {
                if (MiniJson.Parse(json) is Dictionary<string, object> d)
                {
                    if (d.TryGetValue("enabled", out var en) && en is bool eb) cfg.Enabled = eb;
                    if (d.TryGetValue("directSave", out var ds) && ds is bool dsb) cfg.DirectSave = dsb;
                    string ReadStr(string key) => d.TryGetValue(key, out var val) && val is string str ? str.Trim() : "";
                    cfg.RootDir = ReadStr("rootDir");
                    var fs = ReadStr("folderStructure");
                    if (fs.Length > 0) cfg.FolderStructure = NormalizeStructure(fs);
                    var cp = ReadStr("customPattern");
                    if (cp.Length > 0) cfg.CustomPattern = cp;
                    var mm = ReadStr("modelMode");
                    if (mm.Length > 0) cfg.ModelMode = NormalizeModelMode(mm);
                    var mf = ReadStr("monthFormat");
                    if (mf.Length > 0) cfg.MonthFormat = mf;
                    var ms = ReadStr("monthSource");
                    if (ms.Length > 0) cfg.MonthSource = NormalizeMonthSource(ms);
                    var fb = ReadStr("fallbackModelFolder");
                    if (fb.Length > 0) cfg.FallbackModelFolder = fb;
                }
            }
            catch (MiniJson.JsonException) { }
            return cfg;
        }

        public static string NormalizeStructure(string value)
        {
            switch ((value ?? "").Trim())
            {
                case StructModelMonth:
                case StructMonthModel:
                case StructModelOnly:
                case StructMonthOnly:
                case StructCustom:
                    return value.Trim();
                default:
                    return StructModelMonth;
            }
        }

        public static string NormalizeModelMode(string value) =>
            string.Equals((value ?? "").Trim(), ModelModeBase, StringComparison.OrdinalIgnoreCase) ? ModelModeBase : ModelModeFull;

        public static string NormalizeMonthSource(string value) =>
            string.Equals((value ?? "").Trim(), MonthSourceToday, StringComparison.OrdinalIgnoreCase) ? MonthSourceToday : MonthSourceOccurOrToday;
    }

    public sealed class SaveLocationStore
    {
        public string FilePath { get; }
        public SaveLocationStore(string dir) { FilePath = Path.Combine(dir, "save-location.json"); }

        public SaveLocationConfig Load()
        {
            try
            {
                return File.Exists(FilePath)
                    ? SaveLocationConfig.FromJson(File.ReadAllText(FilePath, Encoding.UTF8))
                    : new SaveLocationConfig();
            }
            catch
            {
                return new SaveLocationConfig();
            }
        }

        public void Save(SaveLocationConfig cfg)
        {
            var dir = Path.GetDirectoryName(FilePath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            File.WriteAllText(FilePath, MiniJson.Serialize((cfg ?? new SaveLocationConfig()).ToDict()), new UTF8Encoding(false));
        }
    }

    public sealed class SavePathResolution
    {
        public string BaseRoot { get; set; } = "";
        public string TargetDirectory { get; set; } = "";
        public string RelativeSubfolder { get; set; } = "";
        public string FileName { get; set; } = "";
        public string FullPath { get; set; } = "";
        public string ModelFolder { get; set; } = "";
        public string MonthFolder { get; set; } = "";
        public DateTime ResolvedDate { get; set; }
        public bool UsedOccurDate { get; set; }
        public bool Enabled { get; set; }
    }

    public static class SaveLocationResolver
    {
        static readonly HashSet<string> ReservedWindowsNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "CON", "PRN", "AUX", "NUL",
            "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
            "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9",
        };

        static readonly Regex MultiSpaceRx = new Regex(@"\s{2,}");
        static readonly Regex StandaloneMonthRx = new Regex(@"(?<![A-Za-z])M(?![A-Za-z])");

        public static string SanitizeSegment(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return "";
            var sb = new StringBuilder(raw.Length);
            foreach (char ch in raw)
            {
                if (ch < 32 || ch == '\\' || ch == '/' || ch == ':' || ch == '*' || ch == '?' || ch == '"' || ch == '<' || ch == '>' || ch == '|')
                    sb.Append(' ');
                else
                    sb.Append(ch);
            }
            var s = MultiSpaceRx.Replace(sb.ToString(), " ").Trim().Trim('.');
            if (s.Length == 0 || s == "." || s == "..") return "";
            if (ReservedWindowsNames.Contains(s)) s += "_";
            if (s.Length > 80) s = s.Substring(0, 80).Trim().Trim('.');
            if (s.Length == 0 || s == "." || s == "..") return "";
            if (ReservedWindowsNames.Contains(s)) s += "_";
            return s;
        }

        public static DateTime ResolveDate(string occurDate, DateTime today, string monthSource, out bool usedOccurDate)
        {
            if (SaveLocationConfig.NormalizeMonthSource(monthSource) == SaveLocationConfig.MonthSourceToday)
            {
                usedOccurDate = false;
                return today;
            }
            var norm = QpnParse.NormDate(occurDate);
            if (!string.IsNullOrEmpty(norm) &&
                DateTime.TryParseExact(norm, "dd/MM/yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var dt))
            {
                usedOccurDate = true;
                return dt;
            }
            usedOccurDate = false;
            return today;
        }

        public static string[] FormatMonthSegments(DateTime date, string monthFormat)
        {
            var fmt = string.IsNullOrWhiteSpace(monthFormat) ? "yyyy-MM" : monthFormat.Trim();
            var rawParts = fmt.Split(new[] { '\\', '/' }, StringSplitOptions.RemoveEmptyEntries);
            var yyyy = date.Year.ToString("0000", CultureInfo.InvariantCulture);
            var yy = (date.Year % 100).ToString("00", CultureInfo.InvariantCulture);
            var mm = date.Month.ToString("00", CultureInfo.InvariantCulture);
            var m = date.Month.ToString(CultureInfo.InvariantCulture);

            var segments = new List<string>();
            foreach (var part in rawParts)
            {
                var p = part;
                p = ReplaceIgnoreCase(p, "{yyyy}", yyyy);
                p = ReplaceIgnoreCase(p, "{yy}", yy);
                p = ReplaceIgnoreCase(p, "{mm}", mm);
                p = ReplaceIgnoreCase(p, "{m}", m);
                p = p.Replace("yyyy", yyyy);
                p = p.Replace("yy", yy);
                p = p.Replace("MM", mm);
                p = StandaloneMonthRx.Replace(p, m);
                var clean = SanitizeSegment(p);
                if (clean.Length > 0) segments.Add(clean);
            }
            if (segments.Count == 0)
                segments.Add(date.ToString("yyyy-MM", CultureInfo.InvariantCulture));
            return segments.ToArray();
        }

        public static void ResolveModelParts(QpnData qpn, string modelTextOverride, bool stripSmPrefix, out string fullModel, out string baseModel, out string item)
        {
            if (!string.IsNullOrWhiteSpace(modelTextOverride))
            {
                fullModel = modelTextOverride.Trim();
                baseModel = ModelItemTable.BaseModel(fullModel, stripSmPrefix) ?? fullModel;
                if (fullModel.Length > baseModel.Length &&
                    fullModel.StartsWith(baseModel, StringComparison.OrdinalIgnoreCase) &&
                    char.IsWhiteSpace(fullModel[baseModel.Length]))
                {
                    item = fullModel.Substring(baseModel.Length).Trim();
                }
                else
                {
                    item = qpn?.Item ?? "";
                }
                return;
            }

            fullModel = qpn?.Model ?? qpn?.BaseModel ?? qpn?.ModelRaw ?? "";
            baseModel = qpn?.BaseModel ?? ModelItemTable.BaseModel(qpn?.ModelRaw, stripSmPrefix) ?? fullModel;
            item = qpn?.Item ?? "";
        }

        public static SavePathResolution Resolve(
            SaveLocationConfig config,
            string fallbackRootDir,
            string sourceFilePath,
            string suggestedFileName,
            QpnData qpn = null,
            string modelTextOverride = null,
            DateTime? today = null,
            bool stripSmPrefix = true,
            string occurDateOverride = null)
        {
            var cfg = config ?? new SaveLocationConfig();
            var now = today ?? DateTime.Today;
            var sourceFull = string.IsNullOrWhiteSpace(sourceFilePath) ? "" : Path.GetFullPath(sourceFilePath);
            var defaultFallback = !string.IsNullOrWhiteSpace(fallbackRootDir)
                ? fallbackRootDir.Trim()
                : (!string.IsNullOrEmpty(sourceFull) ? (Path.GetDirectoryName(sourceFull) ?? "") : "");

            var baseRoot = cfg.Enabled && !string.IsNullOrWhiteSpace(cfg.RootDir)
                ? cfg.RootDir.Trim()
                : defaultFallback;

            var rawOccurDate = !string.IsNullOrWhiteSpace(occurDateOverride) ? occurDateOverride.Trim() : qpn?.OccurDate;
            var date = ResolveDate(rawOccurDate, now, cfg.MonthSource, out var usedOccurDate);
            var monthSegments = FormatMonthSegments(date, cfg.MonthFormat);
            var monthFolder = string.Join(Path.DirectorySeparatorChar.ToString(), monthSegments);

            ResolveModelParts(qpn, modelTextOverride, stripSmPrefix, out var fullModel, out var baseModel, out var item);
            var rawModel = SaveLocationConfig.NormalizeModelMode(cfg.ModelMode) == SaveLocationConfig.ModelModeBase
                ? (string.IsNullOrWhiteSpace(baseModel) ? fullModel : baseModel)
                : (string.IsNullOrWhiteSpace(fullModel) ? baseModel : fullModel);

            var fallbackModel = SanitizeSegment(cfg.FallbackModelFolder);
            if (fallbackModel.Length == 0) fallbackModel = "Chua-ro-model";
            var modelFolder = SanitizeSegment(rawModel);
            if (modelFolder.Length == 0) modelFolder = fallbackModel;

            var segments = new List<string>();
            if (cfg.Enabled)
            {
                var structure = SaveLocationConfig.NormalizeStructure(cfg.FolderStructure);
                switch (structure)
                {
                    case SaveLocationConfig.StructMonthModel:
                        segments.AddRange(monthSegments);
                        segments.Add(modelFolder);
                        break;
                    case SaveLocationConfig.StructModelOnly:
                        segments.Add(modelFolder);
                        break;
                    case SaveLocationConfig.StructMonthOnly:
                        segments.AddRange(monthSegments);
                        break;
                    case SaveLocationConfig.StructCustom:
                        var pat = string.IsNullOrWhiteSpace(cfg.CustomPattern) ? "{model}\\{month}" : cfg.CustomPattern.Trim();
                        var yyyy = date.Year.ToString("0000", CultureInfo.InvariantCulture);
                        var yy = (date.Year % 100).ToString("00", CultureInfo.InvariantCulture);
                        var mm = date.Month.ToString("00", CultureInfo.InvariantCulture);
                        var m = date.Month.ToString(CultureInfo.InvariantCulture);
                        var safeBaseModel = SanitizeSegment(baseModel);
                        if (safeBaseModel.Length == 0) safeBaseModel = modelFolder;
                        var safeItem = SanitizeSegment(item);

                        var expanded = pat;
                        expanded = ReplaceIgnoreCase(expanded, "{model}", modelFolder);
                        expanded = ReplaceIgnoreCase(expanded, "{baseModel}", safeBaseModel);
                        expanded = ReplaceIgnoreCase(expanded, "{item}", safeItem);
                        expanded = ReplaceIgnoreCase(expanded, "{month}", monthFolder);
                        expanded = ReplaceIgnoreCase(expanded, "{yyyy}", yyyy);
                        expanded = ReplaceIgnoreCase(expanded, "{yy}", yy);
                        expanded = ReplaceIgnoreCase(expanded, "{mm}", mm);
                        expanded = ReplaceIgnoreCase(expanded, "{m}", m);

                        foreach (var part in expanded.Split(new[] { '\\', '/' }, StringSplitOptions.RemoveEmptyEntries))
                        {
                            var clean = SanitizeSegment(part);
                            if (clean.Length > 0) segments.Add(clean);
                        }
                        if (segments.Count == 0)
                        {
                            segments.Add(modelFolder);
                            segments.AddRange(monthSegments);
                        }
                        break;
                    case SaveLocationConfig.StructModelMonth:
                    default:
                        segments.Add(modelFolder);
                        segments.AddRange(monthSegments);
                        break;
                }
            }

            var targetDir = baseRoot;
            foreach (var seg in segments)
                targetDir = string.IsNullOrEmpty(targetDir) ? seg : Path.Combine(targetDir, seg);

            var relSubfolder = string.Join(Path.DirectorySeparatorChar.ToString(), segments);
            var defaultStem = !string.IsNullOrEmpty(sourceFull)
                ? Path.GetFileNameWithoutExtension(sourceFull) + "_chuan-hoa.pptx"
                : "chuan-hoa.pptx";
            var baseFileName = string.IsNullOrWhiteSpace(suggestedFileName) ? defaultStem : suggestedFileName.Trim();
            if (!baseFileName.EndsWith(".pptx", StringComparison.OrdinalIgnoreCase)) baseFileName += ".pptx";
            var stem = Path.GetFileNameWithoutExtension(baseFileName);

            var fullPath = string.IsNullOrEmpty(targetDir) ? baseFileName : Path.Combine(targetDir, baseFileName);
            for (int i = 2; File.Exists(fullPath) || (!string.IsNullOrEmpty(sourceFull) && IsSamePath(fullPath, sourceFull)); i++)
            {
                var alt = stem + " (" + i + ").pptx";
                fullPath = string.IsNullOrEmpty(targetDir) ? alt : Path.Combine(targetDir, alt);
            }

            return new SavePathResolution
            {
                BaseRoot = baseRoot,
                TargetDirectory = targetDir,
                RelativeSubfolder = relSubfolder,
                FileName = Path.GetFileName(fullPath),
                FullPath = fullPath,
                ModelFolder = modelFolder,
                MonthFolder = monthFolder,
                ResolvedDate = date,
                UsedOccurDate = usedOccurDate,
                Enabled = cfg.Enabled,
            };
        }

        public static List<string> CreateMissingDirectories(string targetDir)
        {
            var created = new List<string>();
            if (string.IsNullOrWhiteSpace(targetDir)) return created;
            var full = Path.GetFullPath(targetDir);
            if (Directory.Exists(full)) return created;

            var toCreate = new Stack<string>();
            var cur = full;
            while (!string.IsNullOrEmpty(cur) && !Directory.Exists(cur))
            {
                toCreate.Push(cur);
                cur = Path.GetDirectoryName(cur);
            }
            while (toCreate.Count > 0)
            {
                var next = toCreate.Pop();
                Directory.CreateDirectory(next);
                created.Add(next);
            }
            return created;
        }

        public static void CleanupEmptyDirectories(IList<string> createdDirs)
        {
            if (createdDirs == null || createdDirs.Count == 0) return;
            for (int i = createdDirs.Count - 1; i >= 0; i--)
            {
                var d = createdDirs[i];
                try
                {
                    if (Directory.Exists(d) && !Directory.EnumerateFileSystemEntries(d).Any())
                        Directory.Delete(d);
                }
                catch { }
            }
        }

        static bool IsSamePath(string a, string b)
        {
            try { return string.Equals(Path.GetFullPath(a), Path.GetFullPath(b), StringComparison.OrdinalIgnoreCase); }
            catch { return string.Equals(a, b, StringComparison.OrdinalIgnoreCase); }
        }

        static string ReplaceIgnoreCase(string input, string token, string value)
        {
            if (string.IsNullOrEmpty(input) || string.IsNullOrEmpty(token)) return input;
            int idx = input.IndexOf(token, StringComparison.OrdinalIgnoreCase);
            if (idx < 0) return input;
            var sb = new StringBuilder(input.Length);
            int pos = 0;
            while (idx >= 0)
            {
                sb.Append(input, pos, idx - pos);
                sb.Append(value ?? "");
                pos = idx + token.Length;
                idx = input.IndexOf(token, pos, StringComparison.OrdinalIgnoreCase);
            }
            sb.Append(input, pos, input.Length - pos);
            return sb.ToString();
        }
    }
}
