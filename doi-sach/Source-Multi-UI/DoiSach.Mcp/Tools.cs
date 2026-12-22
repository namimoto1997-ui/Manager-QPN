using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Xml.Linq;
using DoiSach.Engine;

namespace DoiSach.Mcp
{
    public sealed class ToolError : Exception { public ToolError(string m) : base(m) { } }

    /// <summary>Server config: doisach-mcp.json next to the exe (or DOISACH_MCP_CONFIG).</summary>
    public sealed class McpConfig
    {
        public List<string> AllowedRoots = new List<string> { @"D:\DoiSach-MCP\work" };
        public string RulesDir = RuleStore.DefaultDir();
        /// <summary>Shared rules.json used by both the MCP and the add-in (backups in &lt;folder&gt;\backup). Overrides RulesDir when set.</summary>
        public string RulesFile = null;
        public int MaxFiles = 500;

        public static McpConfig Load(string path)
        {
            var c = new McpConfig();
            if (path == null || !File.Exists(path)) return c;
            var n = JsonNode.Parse(File.ReadAllText(path, Encoding.UTF8)) as JsonObject;
            if (n == null) return c;
            if (n["allowedRoots"] is JsonArray a && a.Count > 0) c.AllowedRoots = a.Select(x => (string)x).Where(x => !string.IsNullOrWhiteSpace(x)).ToList();
            if (n["rulesDir"] is JsonValue r && ((string)r ?? "").Trim().Length > 0) c.RulesDir = Environment.ExpandEnvironmentVariables((string)r);
            if (n["rulesFile"] is JsonValue rf && ((string)rf ?? "").Trim().Length > 0) c.RulesFile = Environment.ExpandEnvironmentVariables((string)rf);
            if (n["maxFiles"] is JsonValue m) c.MaxFiles = (int)m;
            return c;
        }
    }

    public sealed class DoiSachTools
    {
        readonly McpConfig _c;
        readonly Func<AiSettings, IAiAssist> _aiFactory;
        public RuleStore Rules { get; }

        public DoiSachTools(McpConfig c, Func<AiSettings, IAiAssist> aiFactory = null)
        {
            _c = c; Rules = string.IsNullOrWhiteSpace(c.RulesFile) ? new RuleStore(c.RulesDir) : new RuleStore(c.RulesFile, true);
            _aiFactory = aiFactory ?? DefaultAi;
        }

        static IAiAssist DefaultAi(AiSettings s)
        {
            if (s.Provider != "ollama" || string.IsNullOrWhiteSpace(s.OllamaModel)) return null;
            // Gia 08/12: model chữ (qwen3:4b) lo việc chữ, model ảnh (qwen2.5vl:3b) chỉ đọc phiếu QPN
            var vm = string.IsNullOrWhiteSpace(s.OllamaVisionModel) ? s.OllamaModel : s.OllamaVisionModel;
            return new AiAssist(new OllamaChat(s.OllamaUrl, s.OllamaModel, Math.Max(s.TimeoutSeconds, 60)),
                                new OllamaChat(s.OllamaUrl, vm, Math.Max(s.TimeoutSeconds, 300)));
        }

        // ---------------- tool catalog ----------------
        public static JsonArray ToolList() => new JsonArray
        {
            Tool("list_files", "Liệt kê file .pptx trong thư mục cho phép (mặc định thư mục work).",
                Obj(("folder", Str("Thư mục (tuyệt đối hoặc tương đối với thư mục work). Bỏ trống = thư mục work.")), ("recursive", Bool("Quét cả thư mục con (mặc định true)."))), new string[0]),
            Tool("read_deck", "Đọc chữ + bố cục (vị trí/kích thước cm) từng shape của từng slide.",
                Obj(("path", Str("Đường dẫn file .pptx."))), new[] { "path" }),
            Tool("normalize", "Chuẩn hóa file đối sách theo mẫu, ra file mới _theo-mau.pptx cùng thư mục (không ghi đè gốc).",
                Obj(("path", Str("Đường dẫn file .pptx gốc.")),
                    ("options", new JsonObject { ["type"] = "object", ["description"] = "ai: bool (dùng Ollama theo settings.json, chậm ~2 phút/ảnh QPN, mặc định false); rules: object ghi đè tạm quy tắc cho lần chạy này (khóa như get_rules)." })),
                new[] { "path" }),
            Tool("get_rules", "Xem quy tắc hiện tại (rules.json) + danh sách trường có thể sửa.", Obj(), new string[0]),
            Tool("update_rules", "Sửa quy tắc và lưu rules.json (tự backup bản cũ, hoàn tác bằng undo_rules).",
                Obj(("changes", new JsonObject { ["type"] = "object", ["description"] = "Các khóa cần đổi, ví dụ {\"titleSize\":16,\"mergeStatusCause\":false} hoặc thay cả danh sách sectionKeywords/labels/replacements." })),
                new[] { "changes" }),
            Tool("undo_rules", "Hoàn tác lần sửa quy tắc gần nhất (khôi phục backup mới nhất).", Obj(), new string[0]),
            Tool("edit_slide_text", "Sửa chữ của 1 shape trên BẢN SAO (ra file mới, không ghi đè gốc). Giữ định dạng run đầu tiên.",
                Obj(("path", Str("File .pptx nguồn.")), ("slide", Int("Số thứ tự slide (bắt đầu 1).")),
                    ("shape", Str("id (cNvPr id, xem read_deck) hoặc tên shape.")), ("new_text", Str("Chữ mới; xuống dòng bằng \\n = đoạn mới.")),
                    ("output_name", Str("Tên file ra (tùy chọn, cùng thư mục). Mặc định <tên>_sua.pptx."))),
                new[] { "path", "slide", "shape", "new_text" }),
        };

        static JsonObject Tool(string name, string desc, JsonObject props, string[] req) => new JsonObject
        {
            ["name"] = name, ["description"] = desc,
            ["inputSchema"] = new JsonObject { ["type"] = "object", ["properties"] = props, ["required"] = new JsonArray(req.Select(r => (JsonNode)r).ToArray()) },
        };
        static JsonObject Obj(params (string, JsonObject)[] p) { var o = new JsonObject(); foreach (var (k, v) in p) o[k] = v; return o; }
        static JsonObject Str(string d) => new JsonObject { ["type"] = "string", ["description"] = d };
        static JsonObject Int(string d) => new JsonObject { ["type"] = "integer", ["description"] = d };
        static JsonObject Bool(string d) => new JsonObject { ["type"] = "boolean", ["description"] = d };

        public JsonNode Call(string name, JsonObject args)
        {
            args = args ?? new JsonObject();
            switch (name)
            {
                case "list_files": return ListFiles(S(args, "folder"), args["recursive"] is JsonValue rv ? (bool)rv : true);
                case "read_deck": return ReadDeck(Req(args, "path"));
                case "normalize": return Normalize(Req(args, "path"), args["options"] as JsonObject);
                case "get_rules": return GetRules();
                case "update_rules": return UpdateRules(args["changes"] as JsonObject ?? throw new ToolError("Thiếu 'changes' (object)."));
                case "undo_rules": return UndoRules();
                case "edit_slide_text":
                    if (!(args["slide"] is JsonValue sv)) throw new ToolError("Thiếu 'slide'.");
                    return EditSlideText(Req(args, "path"), ToInt(sv), Req(args, "shape"), args["new_text"] is JsonValue nt ? (string)nt : throw new ToolError("Thiếu 'new_text'."), S(args, "output_name"));
                default: throw new ToolError("Không có tool '" + name + "'.");
            }
        }

        static int ToInt(JsonValue v) => v.TryGetValue<int>(out var i) ? i : v.TryGetValue<double>(out var d) ? (int)d : int.TryParse((string)v, out var p) ? p : throw new ToolError("'slide' phải là số.");
        static string S(JsonObject a, string k) => a[k] is JsonValue v ? v.ToString() : null;
        static string Req(JsonObject a, string k) { var s = S(a, k); if (string.IsNullOrWhiteSpace(s)) throw new ToolError("Thiếu '" + k + "'."); return s; }

        // ---------------- path guard ----------------
        public string Guard(string p, bool mustExist = true, bool dir = false)
        {
            if (string.IsNullOrWhiteSpace(p)) p = _c.AllowedRoots[0];
            if (!Path.IsPathRooted(p)) p = Path.Combine(_c.AllowedRoots[0], p);
            var full = Path.GetFullPath(p);
            string root = null;
            foreach (var r in _c.AllowedRoots)
            {
                var rf = Path.GetFullPath(r).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                if (string.Equals(full.TrimEnd(Path.DirectorySeparatorChar), rf, StringComparison.OrdinalIgnoreCase) ||
                    full.StartsWith(rf + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) { root = rf; break; }
            }
            if (root == null) throw new ToolError("Đường dẫn nằm ngoài thư mục cho phép: " + full + " (cho phép: " + string.Join("; ", _c.AllowedRoots) + ")");
            // no junction/symlink escape between root and target
            for (var cur = full; cur != null && cur.Length > root.Length; cur = Path.GetDirectoryName(cur))
                if ((File.Exists(cur) || Directory.Exists(cur)) && (File.GetAttributes(cur) & FileAttributes.ReparsePoint) != 0)
                    throw new ToolError("Không cho phép đi qua liên kết (junction/symlink): " + cur);
            if (mustExist && !(dir ? Directory.Exists(full) : File.Exists(full))) throw new ToolError((dir ? "Không thấy thư mục: " : "Không thấy file: ") + full);
            return full;
        }

        // ---------------- tools ----------------
        public JsonNode ListFiles(string folder, bool recursive)
        {
            var d = Guard(folder, true, true);
            var files = Directory.EnumerateFiles(d, "*.pptx", recursive ? SearchOption.AllDirectories : SearchOption.TopDirectoryOnly)
                .Where(f => !Path.GetFileName(f).StartsWith("~$")).OrderBy(f => f, StringComparer.OrdinalIgnoreCase).ToList();
            var arr = new JsonArray();
            foreach (var f in files.Take(_c.MaxFiles))
            {
                var fi = new FileInfo(f);
                arr.Add(new JsonObject { ["path"] = f, ["size"] = fi.Length, ["modified"] = fi.LastWriteTime.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) });
            }
            return new JsonObject { ["folder"] = d, ["count"] = files.Count, ["truncated"] = files.Count > _c.MaxFiles, ["files"] = arr };
        }

        static double Cm(long emu) => Math.Round(emu / Shape.Emu, 2);

        public JsonNode ReadDeck(string path)
        {
            var f = Guard(path);
            var pkg = PptxPackage.Open(f);
            var (w, h) = pkg.SlideSize();
            var slides = new JsonArray();
            int n = 0;
            foreach (var part in pkg.SlideParts())
            {
                n++;
                var doc = pkg.Xml(part);
                var shapes = new JsonArray();
                var tree = doc == null ? null : Shape.SpTree(doc);
                if (tree != null) Walk(tree, null, shapes);
                slides.Add(new JsonObject { ["slide"] = n, ["part"] = part, ["shapes"] = shapes });
            }
            return new JsonObject { ["path"] = f, ["slide_width_cm"] = Cm(w), ["slide_height_cm"] = Cm(h), ["slide_count"] = n, ["slides"] = slides };
        }

        static void Walk(XElement container, string group, JsonArray outp)
        {
            foreach (var e in container.Elements().Where(Shape.IsShapeEl))
            {
                var s = Shape.From(e);
                var id = (string)e.Descendants().FirstOrDefault(x => x.Name.LocalName == "cNvPr")?.Attribute("id");
                var o = new JsonObject { ["id"] = id, ["name"] = s.Name, ["kind"] = s.Kind };
                if (group != null) o["group"] = group;
                if (s.HasGeom) { o["x_cm"] = Cm(s.X); o["y_cm"] = Cm(s.Y); o["w_cm"] = Cm(s.Cx); o["h_cm"] = Cm(s.Cy); }
                if (s.Kind == "sp" || s.Kind == "graphicFrame") { if (s.Text.Length > 0) o["text"] = s.Text; }
                if (s.Kind == "pic") o["image"] = true;
                outp.Add(o);
                if (s.Kind == "grpSp") Walk(e, id, outp);
            }
        }

        static string Sha(string f) { using (var s = SHA256.Create()) using (var fs = File.OpenRead(f)) return Convert.ToHexString(s.ComputeHash(fs)); }

        public JsonNode Normalize(string path, JsonObject options)
        {
            var f = Guard(path);
            var rules = Rules.Load(out var warn);
            bool useAi = false;
            if (options != null)
            {
                if (options["ai"] is JsonValue av) useAi = (bool)av;
                if (options["rules"] is JsonObject ro) rules = Merge(rules, ro);
            }
            IAiAssist ai = null; string aiNote = useAi ? null : "AI tắt — chạy bằng quy tắc.";
            if (useAi)
            {
                var s = new SettingsStore(_c.RulesDir).Load();
                ai = _aiFactory(s);
                if (ai == null) aiNote = "Chưa cấu hình Ollama trong settings.json (provider=ollama + model) — chạy bằng quy tắc.";
            }
            var output = Guard(Normalizer.OutputPathFor(f), false);
            var before = Sha(f);
            var res = new Normalizer(rules, ai).Run(f, output);
            var after = Sha(f);
            var o = new JsonObject
            {
                ["input"] = f, ["original_unchanged"] = before == after,
                ["not_doisach"] = res.NotDoiSach,
                ["output"] = !res.NotDoiSach && File.Exists(output) ? output : null,
                ["slides_before"] = res.SlidesBefore, ["slides_after"] = res.SlidesAfter,
                ["changes"] = Arr(res.Changes), ["warnings"] = Arr(res.Warnings), ["ai_filled"] = Arr(res.AiFilled), ["ai_errors"] = Arr(res.AiErrors),
                ["summary"] = res.Summary(),
            };
            if (warn != null) o["rules_warning"] = warn;
            if (aiNote != null) o["ai_note"] = aiNote;
            return o;
        }

        static JsonArray Arr(IEnumerable<string> l) => new JsonArray(l.Select(x => (JsonNode)x).ToArray());

        public JsonNode GetRules()
        {
            var r = Rules.Load(out var warn);
            var fields = new JsonArray(RuleSet.Scalars.Select(x => (JsonNode)new JsonObject { ["key"] = x.Key, ["kind"] = x.Kind, ["label"] = x.Label }).ToArray());
            var o = new JsonObject { ["file"] = Rules.FilePath, ["exists"] = File.Exists(Rules.FilePath), ["can_undo"] = Rules.CanUndo, ["rules"] = JsonNode.Parse(r.ToJson()), ["scalar_fields"] = fields };
            if (warn != null) o["warning"] = warn;
            return o;
        }

        static RuleSet Merge(RuleSet r, JsonObject changes)
        {
            var d = r.ToDict();
            foreach (var kv in changes)
            {
                if (!d.ContainsKey(kv.Key)) throw new ToolError("Không có khóa quy tắc '" + kv.Key + "'. Xem get_rules.");
                d[kv.Key] = ToMini(kv.Value);
            }
            try { var nr = RuleSet.FromDict(d); nr.Validate(); return nr; }
            catch (RuleError e) { throw new ToolError("Quy tắc không hợp lệ: " + e.Message); }
        }

        static object ToMini(JsonNode n)
        {
            switch (n)
            {
                case null: return null;
                case JsonObject o: { var d = new Dictionary<string, object>(); foreach (var kv in o) d[kv.Key] = ToMini(kv.Value); return d; }
                case JsonArray a: return a.Select(ToMini).ToList();
                case JsonValue v:
                    var el = v.GetValue<JsonElement>();
                    switch (el.ValueKind)
                    {
                        case JsonValueKind.String: return el.GetString();
                        case JsonValueKind.Number: return el.GetDouble();
                        case JsonValueKind.True: return true;
                        case JsonValueKind.False: return false;
                        default: return null;
                    }
            }
            return null;
        }

        public JsonNode UpdateRules(JsonObject changes)
        {
            if (changes.Count == 0) throw new ToolError("'changes' rỗng.");
            var cur = Rules.Load(out _);
            var nr = Merge(cur, changes);
            if (!File.Exists(Rules.FilePath)) Rules.Save(cur); // so undo can return to the defaults
            Rules.Save(nr);
            var diff = new JsonObject();
            var a = cur.ToDict(); var b = nr.ToDict();
            foreach (var k in changes.Select(x => x.Key))
                diff[k] = new JsonObject { ["old"] = JsonNode.Parse(MiniJson.Serialize(a[k])), ["new"] = JsonNode.Parse(MiniJson.Serialize(b[k])) };
            return new JsonObject { ["saved"] = Rules.FilePath, ["changed"] = diff, ["can_undo"] = Rules.CanUndo };
        }

        public JsonNode UndoRules()
        {
            var ok = Rules.Undo();
            return new JsonObject { ["undone"] = ok, ["message"] = ok ? "Đã khôi phục bản quy tắc trước." : "Không có bản backup nào để hoàn tác.", ["can_undo"] = Rules.CanUndo };
        }

        public JsonNode EditSlideText(string path, int slide, string shape, string newText, string outputName)
        {
            var f = Guard(path);
            var pkg = PptxPackage.Open(f);
            var parts = pkg.SlideParts();
            if (slide < 1 || slide > parts.Count) throw new ToolError("Slide " + slide + " không tồn tại (file có " + parts.Count + " slide).");
            var part = parts[slide - 1];
            var doc = pkg.Xml(part);
            var sps = doc.Descendants(Ns.P + "sp").Concat(doc.Descendants(Ns.P + "graphicFrame")).ToList();
            XElement Nv(XElement e) => e.Descendants().FirstOrDefault(x => x.Name.LocalName == "cNvPr");
            var byId = sps.Where(e => (string)Nv(e)?.Attribute("id") == shape).ToList();
            var hits = byId.Count > 0 ? byId : sps.Where(e => string.Equals((string)Nv(e)?.Attribute("name"), shape, StringComparison.OrdinalIgnoreCase)).ToList();
            if (hits.Count == 0) throw new ToolError("Không thấy shape '" + shape + "' trên slide " + slide + ".");
            if (hits.Count > 1) throw new ToolError("Có " + hits.Count + " shape tên '" + shape + "', dùng id thay tên.");
            var sp = hits[0];
            if (sp.Name.LocalName != "sp") throw new ToolError("Shape '" + shape + "' là bảng/đối tượng, chỉ sửa được ô chữ (sp).");
            var tx = sp.Element(Ns.P + "txBody") ?? throw new ToolError("Shape '" + shape + "' không có ô chữ.");
            var oldText = Shape.TextOf(sp);
            var paras = tx.Elements(Ns.A + "p").ToList();
            var first = paras.FirstOrDefault(p => p.Elements(Ns.A + "r").Any()) ?? paras.FirstOrDefault();
            var pPr = first?.Element(Ns.A + "pPr");
            var rPr = first?.Descendants(Ns.A + "r").FirstOrDefault()?.Element(Ns.A + "rPr");
            var endPr = first?.Element(Ns.A + "endParaRPr");
            if (rPr == null && endPr != null) rPr = new XElement(Ns.A + "rPr", endPr.Attributes(), endPr.Elements());
            foreach (var p in paras) p.Remove();
            foreach (var line in (newText ?? "").Replace("\r\n", "\n").Split('\n'))
            {
                var p = new XElement(Ns.A + "p");
                if (pPr != null) p.Add(new XElement(pPr));
                if (line.Length > 0)
                {
                    var r = new XElement(Ns.A + "r");
                    if (rPr != null) r.Add(new XElement(rPr));
                    var t = new XElement(Ns.A + "t", line);
                    if (line != line.Trim()) t.SetAttributeValue(XNamespace.Xml + "space", "preserve");
                    r.Add(t); p.Add(r);
                }
                else if (rPr != null) p.Add(new XElement(Ns.A + "endParaRPr", rPr.Attributes(), rPr.Elements()));
                tx.Add(p);
            }
            pkg.SetXml(part, doc);

            var dir = Path.GetDirectoryName(f);
            string outp;
            if (!string.IsNullOrWhiteSpace(outputName))
            {
                if (outputName.IndexOfAny(new[] { '/', '\\', ':' }) >= 0) throw new ToolError("output_name chỉ là tên file, không kèm thư mục.");
                if (!outputName.EndsWith(".pptx", StringComparison.OrdinalIgnoreCase)) outputName += ".pptx";
                outp = Path.Combine(dir, outputName);
                if (File.Exists(outp)) throw new ToolError("File " + outputName + " đã có, chọn tên khác (không ghi đè).");
            }
            else
            {
                var name = Path.GetFileNameWithoutExtension(f);
                outp = Path.Combine(dir, name + "_sua.pptx");
                for (int i = 2; File.Exists(outp); i++) outp = Path.Combine(dir, name + "_sua (" + i + ").pptx");
            }
            outp = Guard(outp, false);
            if (string.Equals(Path.GetFullPath(outp), f, StringComparison.OrdinalIgnoreCase)) throw new ToolError("Không được ghi đè file nguồn.");
            pkg.Save(outp);
            return new JsonObject { ["input"] = f, ["output"] = outp, ["slide"] = slide, ["shape_id"] = (string)Nv(sp)?.Attribute("id"), ["old_text"] = oldText, ["new_text"] = newText };
        }
    }
}
