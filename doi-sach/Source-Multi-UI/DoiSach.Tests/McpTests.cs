using System;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using DoiSach.Engine;
using DoiSach.Mcp;
using Xunit;

namespace DoiSach.Tests
{
    public class McpTests
    {
        sealed class Env
        {
            public string Root, Rules, Deck; public DoiSachTools T; public McpServer S;
            public Env(bool withDeck = true)
            {
                var b = Path.GetDirectoryName(Paths.Tmp("x"));
                Root = Path.Combine(b, "work"); Rules = Path.Combine(b, "rules");
                Directory.CreateDirectory(Root);
                if (withDeck) { Deck = Path.Combine(Root, "Q8 SUB.pptx"); File.Copy(Paths.Q8, Deck); }
                T = new DoiSachTools(new McpConfig { AllowedRoots = { }, RulesDir = Rules }.With(Root));
                S = new McpServer(T);
            }
            public JsonObject Call(string tool, JsonObject args)
            {
                var resp = JsonNode.Parse(S.Handle(new JsonObject { ["jsonrpc"] = "2.0", ["id"] = 7, ["method"] = "tools/call", ["params"] = new JsonObject { ["name"] = tool, ["arguments"] = args } }.ToJsonString()));
                return resp["result"].AsObject();
            }
            public JsonObject Ok(string tool, JsonObject args)
            {
                var r = Call(tool, args);
                Assert.False((bool)r["isError"], (string)r["content"][0]["text"]);
                return JsonNode.Parse((string)r["content"][0]["text"]).AsObject();
            }
            public string Fail(string tool, JsonObject args)
            {
                var r = Call(tool, args);
                Assert.True((bool)r["isError"]);
                return (string)r["content"][0]["text"];
            }
        }

        [Fact]
        public void Initialize_and_list_tools()
        {
            var e = new Env(false);
            var init = JsonNode.Parse(e.S.Handle("{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"initialize\",\"params\":{\"protocolVersion\":\"2025-03-26\",\"capabilities\":{},\"clientInfo\":{\"name\":\"t\",\"version\":\"1\"}}}"));
            Assert.Equal("2025-03-26", (string)init["result"]["protocolVersion"]);
            Assert.Equal("doisach-mcp", (string)init["result"]["serverInfo"]["name"]);
            Assert.Null(e.S.Handle("{\"jsonrpc\":\"2.0\",\"method\":\"notifications/initialized\"}"));
            var list = JsonNode.Parse(e.S.Handle("{\"jsonrpc\":\"2.0\",\"id\":2,\"method\":\"tools/list\"}"));
            var names = list["result"]["tools"].AsArray().Select(t => (string)t["name"]).ToList();
            Assert.Equal(new[] { "list_files", "read_deck", "normalize", "get_rules", "update_rules", "undo_rules", "edit_slide_text" }, names);
            Assert.All(list["result"]["tools"].AsArray(), t => Assert.Equal("object", (string)t["inputSchema"]["type"]));
        }

        [Fact]
        public void Unknown_method_and_bad_json()
        {
            var e = new Env(false);
            Assert.Equal(-32601, (int)JsonNode.Parse(e.S.Handle("{\"jsonrpc\":\"2.0\",\"id\":3,\"method\":\"nope\"}"))["error"]["code"]);
            Assert.Equal(-32700, (int)JsonNode.Parse(e.S.Handle("{bad"))["error"]["code"]);
            Assert.Contains("Không có tool", e.Fail("nope", new JsonObject()));
        }

        [Fact]
        public void List_files_skips_lock_files_and_recurses()
        {
            var e = new Env();
            Directory.CreateDirectory(Path.Combine(e.Root, "sub"));
            File.Copy(Paths.Q8, Path.Combine(e.Root, "sub", "b.pptx"));
            File.WriteAllText(Path.Combine(e.Root, "~$lock.pptx"), "x");
            File.WriteAllText(Path.Combine(e.Root, "note.txt"), "x");
            var r = e.Ok("list_files", new JsonObject());
            Assert.Equal(2, (int)r["count"]);
            var flat = e.Ok("list_files", new JsonObject { ["recursive"] = false });
            Assert.Equal(1, (int)flat["count"]);
            var sub = e.Ok("list_files", new JsonObject { ["folder"] = "sub" });
            Assert.Equal(1, (int)sub["count"]);
        }

        [Fact]
        public void Paths_outside_root_are_rejected()
        {
            var e = new Env();
            var outside = Path.Combine(Path.GetDirectoryName(e.Root), "outside.pptx");
            File.Copy(Paths.Q8, outside);
            Assert.Contains("ngoài thư mục cho phép", e.Fail("read_deck", new JsonObject { ["path"] = outside }));
            Assert.Contains("ngoài thư mục cho phép", e.Fail("read_deck", new JsonObject { ["path"] = "../outside.pptx" }));
            Assert.Contains("ngoài thư mục cho phép", e.Fail("list_files", new JsonObject { ["folder"] = "/" }));
            Assert.Contains("ngoài thư mục cho phép", e.Fail("normalize", new JsonObject { ["path"] = outside }));
            // prefix trick: work2 is not inside work
            var sib = e.Root + "2"; Directory.CreateDirectory(sib); File.Copy(Paths.Q8, Path.Combine(sib, "a.pptx"));
            Assert.Contains("ngoài thư mục cho phép", e.Fail("read_deck", new JsonObject { ["path"] = Path.Combine(sib, "a.pptx") }));
        }

        [Fact]
        public void Symlink_escape_is_rejected()
        {
            var e = new Env();
            var outsideDir = Path.Combine(Path.GetDirectoryName(e.Root), "secret"); Directory.CreateDirectory(outsideDir);
            File.Copy(Paths.Q8, Path.Combine(outsideDir, "s.pptx"));
            try { Directory.CreateSymbolicLink(Path.Combine(e.Root, "link"), outsideDir); } catch { return; }
            Assert.Contains("liên kết", e.Fail("read_deck", new JsonObject { ["path"] = "link/s.pptx" }));
        }

        [Fact]
        public void Read_deck_returns_slides_shapes_and_text()
        {
            var e = new Env();
            var r = e.Ok("read_deck", new JsonObject { ["path"] = e.Deck });
            Assert.Equal(7, (int)r["slide_count"]);
            var s1 = r["slides"][0]["shapes"].AsArray();
            Assert.NotEmpty(s1);
            Assert.Contains(r["slides"].AsArray().SelectMany(s => s["shapes"].AsArray()), sh => ((string)sh["text"] ?? "").Contains("TẠM THỜI", StringComparison.OrdinalIgnoreCase));
            Assert.All(r["slides"].AsArray().SelectMany(s => s["shapes"].AsArray()), sh => Assert.False(string.IsNullOrEmpty((string)sh["id"])));
            Assert.Contains(r["slides"].AsArray().SelectMany(s => s["shapes"].AsArray()), sh => sh["image"] != null);
        }

        [Fact]
        public void Normalize_writes_new_file_and_keeps_original()
        {
            var e = new Env();
            var sha = Paths.Sha(e.Deck);
            var r = e.Ok("normalize", new JsonObject { ["path"] = "Q8 SUB.pptx" });
            Assert.True((bool)r["original_unchanged"]);
            Assert.Equal(sha, Paths.Sha(e.Deck));
            var outp = (string)r["output"];
            Assert.EndsWith("Q8 SUB_theo-mau.pptx", outp);
            Assert.True(File.Exists(outp));
            Assert.Equal(7, (int)r["slides_before"]);
            Assert.Contains("AI tắt", (string)r["ai_note"]);
            Inspect.AssertConsistent(outp);
            var r2 = e.Ok("normalize", new JsonObject { ["path"] = e.Deck });
            Assert.EndsWith("Q8 SUB_theo-mau (2).pptx", (string)r2["output"]);
        }

        [Fact]
        public void Normalize_option_rules_override_is_temporary()
        {
            var e = new Env();
            var d = e.Ok("normalize", new JsonObject { ["path"] = e.Deck });
            var r = e.Ok("normalize", new JsonObject { ["path"] = e.Deck, ["options"] = new JsonObject { ["rules"] = new JsonObject { ["mergeStatusCause"] = true } } });
            Assert.Equal((int)d["slides_after"] - 1, (int)r["slides_after"]);
            Assert.False(File.Exists(Path.Combine(e.Rules, "rules.json")));
            Assert.Contains("không có khóa", e.Fail("normalize", new JsonObject { ["path"] = e.Deck, ["options"] = new JsonObject { ["rules"] = new JsonObject { ["nope"] = 1 } } }), StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public void Normalize_with_ai_but_no_ollama_settings_falls_back_to_rules()
        {
            var e = new Env();
            var r = e.Ok("normalize", new JsonObject { ["path"] = e.Deck, ["options"] = new JsonObject { ["ai"] = true } });
            Assert.Contains("Chưa cấu hình Ollama", (string)r["ai_note"]);
            Assert.True(File.Exists((string)r["output"]));
        }

        [Fact]
        public void Rules_get_update_undo()
        {
            var e = new Env(false);
            var g = e.Ok("get_rules", new JsonObject());
            Assert.False((bool)g["exists"]);
            Assert.Equal(16, (double)g["rules"]["titleSize"]);
            Assert.Contains(g["scalar_fields"].AsArray(), f => (string)f["key"] == "titleSize");
            var u = e.Ok("update_rules", new JsonObject { ["changes"] = new JsonObject { ["titleSize"] = 18, ["mergeStatusCause"] = true } });
            Assert.Equal(16, (double)u["changed"]["titleSize"]["old"]);
            Assert.Equal(18, (double)u["changed"]["titleSize"]["new"]);
            Assert.True((bool)u["can_undo"]);
            Assert.Equal(18, new RuleStore(e.Rules).Load().TitleSize);
            Assert.True(new RuleStore(e.Rules).Load().MergeStatusCause);
            var un = e.Ok("undo_rules", new JsonObject());
            Assert.True((bool)un["undone"]);
            Assert.Equal(16, new RuleStore(e.Rules).Load().TitleSize);
            Assert.False(new RuleStore(e.Rules).Load().MergeStatusCause);
        }

        [Fact]
        public void Update_rules_rejects_bad_values_without_saving()
        {
            var e = new Env(false);
            Assert.Contains("không hợp lệ", e.Fail("update_rules", new JsonObject { ["changes"] = new JsonObject { ["titleColor"] = "xyz" } }));
            Assert.Contains("không có khóa", e.Fail("update_rules", new JsonObject { ["changes"] = new JsonObject { ["foo"] = 1 } }), StringComparison.OrdinalIgnoreCase);
            Assert.Contains("không hợp lệ", e.Fail("update_rules", new JsonObject { ["changes"] = new JsonObject { ["titleSize"] = "to" } }));
            Assert.False(File.Exists(Path.Combine(e.Rules, "rules.json")));
            Assert.False((bool)e.Ok("undo_rules", new JsonObject())["undone"]);
        }

        [Fact]
        public void Edit_slide_text_writes_copy_and_preserves_format()
        {
            var e = new Env();
            var sha = Paths.Sha(e.Deck);
            var deck = e.Ok("read_deck", new JsonObject { ["path"] = e.Deck });
            var target = deck["slides"][0]["shapes"].AsArray().First(s => !string.IsNullOrEmpty((string)s["text"]) && (string)s["kind"] == "sp");
            var id = (string)target["id"];
            var r = e.Ok("edit_slide_text", new JsonObject { ["path"] = e.Deck, ["slide"] = 1, ["shape"] = id, ["new_text"] = "DÒNG MỘT\nDÒNG HAI" });
            Assert.Equal(sha, Paths.Sha(e.Deck));
            var outp = (string)r["output"];
            Assert.EndsWith("Q8 SUB_sua.pptx", outp);
            Assert.Equal((string)target["text"], (string)r["old_text"]);
            Inspect.AssertConsistent(outp);
            var after = e.Ok("read_deck", new JsonObject { ["path"] = outp });
            var sh = after["slides"][0]["shapes"].AsArray().First(s => (string)s["id"] == id);
            Assert.Equal("DÒNG MỘT\nDÒNG HAI", (string)sh["text"]);
            // first run's rPr is kept on every new run
            var pkg = PptxPackage.Open(outp); var doc = pkg.Xml(pkg.SlideParts()[0]);
            var el = doc.Descendants(Ns.P + "sp").First(x => (string)x.Descendants().First(d => d.Name.LocalName == "cNvPr").Attribute("id") == id);
            var orig = PptxPackage.Open(e.Deck); var od = orig.Xml(orig.SlideParts()[0]);
            var oel = od.Descendants(Ns.P + "sp").First(x => (string)x.Descendants().First(d => d.Name.LocalName == "cNvPr").Attribute("id") == id);
            var origRpr = oel.Descendants(Ns.A + "p").First(p => p.Elements(Ns.A + "r").Any()).Elements(Ns.A + "r").First().Element(Ns.A + "rPr")?.ToString();
            Assert.All(el.Descendants(Ns.A + "r"), run => Assert.Equal(origRpr, run.Element(Ns.A + "rPr")?.ToString()));
            // second edit → new name, never overwrite
            var r2 = e.Ok("edit_slide_text", new JsonObject { ["path"] = e.Deck, ["slide"] = 1, ["shape"] = id, ["new_text"] = "X" });
            Assert.EndsWith("Q8 SUB_sua (2).pptx", (string)r2["output"]);
            var r3 = e.Ok("edit_slide_text", new JsonObject { ["path"] = e.Deck, ["slide"] = 1, ["shape"] = id, ["new_text"] = "Y", ["output_name"] = "ban-sua" });
            Assert.EndsWith("ban-sua.pptx", (string)r3["output"]);
            Assert.Contains("đã có", e.Fail("edit_slide_text", new JsonObject { ["path"] = e.Deck, ["slide"] = 1, ["shape"] = id, ["new_text"] = "Y", ["output_name"] = "ban-sua.pptx" }));
            Assert.Contains("không kèm thư mục", e.Fail("edit_slide_text", new JsonObject { ["path"] = e.Deck, ["slide"] = 1, ["shape"] = id, ["new_text"] = "Y", ["output_name"] = "../x.pptx" }));
        }

        [Fact]
        public void Edit_slide_text_errors()
        {
            var e = new Env();
            Assert.Contains("không tồn tại", e.Fail("edit_slide_text", new JsonObject { ["path"] = e.Deck, ["slide"] = 99, ["shape"] = "2", ["new_text"] = "x" }));
            Assert.Contains("Không thấy shape", e.Fail("edit_slide_text", new JsonObject { ["path"] = e.Deck, ["slide"] = 1, ["shape"] = "khong-co", ["new_text"] = "x" }));
            Assert.Contains("Thiếu", e.Fail("edit_slide_text", new JsonObject { ["path"] = e.Deck, ["slide"] = 1, ["shape"] = "2" }));
            Assert.Contains("Không thấy file", e.Fail("read_deck", new JsonObject { ["path"] = "khong-co.pptx" }));
        }

        [Fact]
        public void Config_loads_roots_and_rules_dir()
        {
            var d = Path.GetDirectoryName(Paths.Tmp("c"));
            var f = Path.Combine(d, "doisach-mcp.json");
            File.WriteAllText(f, "{\"allowedRoots\":[\"" + d.Replace("\\", "\\\\") + "\"],\"rulesDir\":\"" + d.Replace("\\", "\\\\") + "\",\"maxFiles\":3}");
            var c = McpConfig.Load(f);
            Assert.Equal(new[] { d }, c.AllowedRoots);
            Assert.Equal(d, c.RulesDir);
            Assert.Equal(3, c.MaxFiles);
            Assert.Single(McpConfig.Load(Path.Combine(d, "missing.json")).AllowedRoots);
        }
        [Fact]
        public void RulesFile_config_points_rule_tools_at_shared_file()
        {
            var b = Path.GetDirectoryName(Paths.Tmp("x"));
            var root = Path.Combine(b, "work"); var shared = Path.Combine(root, "_quy-tac", "rules.json");
            Directory.CreateDirectory(Path.GetDirectoryName(shared));
            var cfgPath = Path.Combine(b, "doisach-mcp.json");
            File.WriteAllText(cfgPath, new JsonObject { ["allowedRoots"] = new JsonArray(root), ["rulesFile"] = shared }.ToJsonString());
            var cfg = McpConfig.Load(cfgPath);
            Assert.Equal(shared, cfg.RulesFile);
            var t = new DoiSachTools(cfg);
            Assert.Equal(shared, t.Rules.FilePath);
            Assert.Equal(Path.Combine(root, "_quy-tac", "backup"), t.Rules.BackupDir);
            t.Rules.Save(RuleSet.CreateDefault());
            // the add-in resolving the same shared path reads the same file
            var addin = RuleStore.Resolve(shared, Path.Combine(b, "local"), out var w);
            Assert.Null(w); Assert.Equal(shared, addin.FilePath);
        }
    }

    static class McpConfigExt
    {
        public static McpConfig With(this McpConfig c, string root) { c.AllowedRoots = new System.Collections.Generic.List<string> { root }; return c; }
    }
}
