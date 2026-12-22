using System; using System.IO; using System.Linq; using DoiSach.Engine;
// dev tool: DoiSach.Cli <in.pptx> <out.pptx> [rules.json]  |  DoiSach.Cli --batch <dir> <outdir> <report.tsv>
if (args[0] == "--quytac") { Console.Write(QuyTac.Default.ToJson()); return; }
// --rules <quy-tac.json> ở cuối lệnh --ch hoặc --chbatch.
var chRules = QuyTac.Default;
if (args.Length >= 5 && (args[0] == "--ch" || args[0] == "--chbatch") && args[args.Length - 2] == "--rules")
{
    chRules = QuyTac.FromJson(File.ReadAllText(args[args.Length - 1]));
    args = args.Take(args.Length - 2).ToArray();
}
if (args[0] == "--ch")
{
    // 1.1.0: DoiSach.Cli --ch <in.pptx> <outdir> [dd/MM/yyyy] [qpnReplyFile]
    IAiAssist chAi = null;
    if (args.Length > 4) chAi = new FakeQpnAi(File.ReadAllText(args[4]));
    var c = new ChuanHoa(chAi) { Rules = chRules };
    if (args.Length > 3 && args[3] != "-") c.Today = DateTime.ParseExact(args[3], "dd/MM/yyyy", System.Globalization.CultureInfo.InvariantCulture);
    Directory.CreateDirectory(args[2]);
    var tmpOut = Path.Combine(args[2], ".tmp-chuanhoa.pptx");
    var r = c.Run(args[1], tmpOut);
    Console.WriteLine(r.Summary());
    if (r.NotDoiSach) return;
    var final = ChuanHoa.OutputPathFor(Path.Combine(args[2], Path.GetFileName(args[1])), r.SuggestedFileName);
    File.Move(tmpOut, final);
    Console.WriteLine("OUT\t" + final);
    Console.WriteLine("MUC\t" + string.Join(",", r.Slides.Select(x => x.Muc)));
    return;
}
if (args[0] == "--chbatch")
{
    var files = Directory.GetFiles(args[1], "*.pptx", SearchOption.AllDirectories).OrderBy(x => x, StringComparer.Ordinal).ToList();
    Directory.CreateDirectory(args[2]);
    using var w = new StreamWriter(args[3]);
    w.WriteLine("i\tfile\tstatus\tbefore\tafter\tmuc\tname\twarnings\tmessage");
    int i = 0, ok = 0, skip = 0, err = 0, named = 0;
    foreach (var f in files)
    {
        i++;
        var outp = Path.Combine(args[2], i.ToString("000") + ".pptx");
        try
        {
            var r = new ChuanHoa(null) { Rules = chRules }.Run(f, outp);
            if (r.NotDoiSach) { skip++; w.WriteLine($"{i}\t{f}\tskip\t\t\t\t\t\t{r.NotDoiSachReason}"); }
            else { ok++; if (r.SuggestedFileName != null) named++;
                w.WriteLine($"{i}\t{f}\tok\t{r.SlidesBefore}\t{r.SlidesAfter}\t{string.Join(",", r.Slides.Select(x => x.Muc))}\t{r.SuggestedFileName}\t{r.Warnings.Count}\t{string.Join(" | ", r.Warnings).Replace('\t', ' ').Replace('\n', ' ')}"); }
        }
        catch (Exception e) { err++; w.WriteLine($"{i}\t{f}\terror\t\t\t\t\t\t{e.GetType().Name}: {e.Message.Replace('\n', ' ')} {e.StackTrace?.Split('\n').FirstOrDefault()}"); }
    }
    Console.WriteLine($"files={files.Count} ok={ok} skip={skip} error={err} named={named}");
    return;
}
if (args[0] == "--mucai")
{
    var all = Directory.GetFiles(args[1], "*.pptx", SearchOption.AllDirectories).OrderBy(x => x, StringComparer.Ordinal).ToList();
    int n = int.Parse(args[3]);
    var files = Enumerable.Range(0, n).Select(i => all[i * all.Count / n]).ToList();
    var url = Environment.GetEnvironmentVariable("DOISACH_OLLAMA_URL");
    var tmp = Path.Combine(Path.GetTempPath(), "mucai-out.pptx");
    using var w = new StreamWriter(args[2]) { AutoFlush = true };
    int slides = 0, aiAns = 0, agree = 0, aiOnly = 0;
    var sw = System.Diagnostics.Stopwatch.StartNew();
    foreach (var f in files)
    {
        var rs7 = RuleSet.CreateDefault7(); rs7.DefectNameFromQpn = false;
        var ai7 = new AiAssist(new OllamaChat(url, "qwen3:4b", 120), new OllamaChat(url, "qwen2.5vl:3b", 300));
        var norm = new Normalizer(rs7, ai7) { AiClassifyAll = true };
        NormalizeResult r;
        try { r = norm.Run(f, tmp); } catch (Exception e) { w.WriteLine(f + "\terror\t" + e.Message); continue; }
        if (r.NotDoiSach) { w.WriteLine(f + "\tskip"); continue; }
        foreach (var x in r.Slides.Where(x => x.OrigIndex != 1))
        {
            slides++;
            if (x.ByAi) { aiAns++; if (x.Muc == x.RuleMuc) agree++; else if (x.RuleMuc == 0) aiOnly++; }
            w.WriteLine($"{f}\t{x.OrigIndex}\tai={(x.ByAi ? x.Muc : 0)}\trule={x.RuleMuc}\t{x.Title}");
        }
        foreach (var e in r.AiErrors.Distinct()) w.WriteLine(f + "\taierr\t" + e);
    }
    Console.WriteLine($"files={files.Count} slides={slides} ai_answered={aiAns} agree_with_rules={agree} ({100.0 * agree / Math.Max(1, aiAns):0.0}%) time={sw.Elapsed.TotalSeconds:0}s");
    return;
}
if (args[0] == "--muc")
{
    var files = Directory.GetFiles(args[1], "*.pptx", SearchOption.AllDirectories).OrderBy(x => x, StringComparer.Ordinal).ToList();
    var tmp = Path.Combine(Path.GetTempPath(), "muc-out.pptx");
    using var w = new StreamWriter(args[2]);
    w.WriteLine("file\tstatus\tslides\tmuc_list\tmissing");
    int ok = 0, skip = 0, err = 0, slides = 0, known = 0, full = 0;
    var perMuc = new int[8];
    foreach (var f in files)
    {
        try
        {
            var r = new Normalizer(RuleSet.CreateDefault7()).Run(f, tmp);
            if (r.NotDoiSach) { skip++; w.WriteLine($"{f}\tskip"); continue; }
            ok++;
            var l = r.Slides.Select(x => x.Muc).ToList();
            slides += l.Count; known += l.Count(m => m > 0);
            foreach (var m in l) perMuc[m]++;
            var miss = Enumerable.Range(1, 7).Where(m => !l.Contains(m)).ToList();
            if (miss.Count == 0) full++;
            w.WriteLine($"{f}\tok\t{l.Count}\t{string.Join(",", l)}\t{string.Join(",", miss)}");
        }
        catch (Exception e) { err++; w.WriteLine($"{f}\terror\t{e.Message.Replace('\n', ' ')}"); }
    }
    Console.WriteLine($"files={files.Count} ok={ok} skip={skip} error={err} slides={slides} classified={known} ({100.0 * known / Math.Max(1, slides):0.0}%) files_all7={full} ({100.0 * full / Math.Max(1, ok):0.0}%) perMuc=" + string.Join(",", perMuc.Select((c, i) => i + ":" + c)));
    return;
}
if (args[0] == "--batch")
{
    var files = Directory.GetFiles(args[1], "*.pptx", SearchOption.AllDirectories).OrderBy(x => x, StringComparer.Ordinal).ToList();
    Directory.CreateDirectory(args[2]);
    using var w = new StreamWriter(args[3]);
    w.WriteLine("i\tfile\tstatus\tbefore\tafter\tchanges\twarnings\tout\tmessage");
    int i = 0, ok = 0, skip = 0, err = 0, qpnRule = 0, qpnAi = 0, qpnNone = 0;
    foreach (var f in files)
    {
        i++;
        var outp = Path.Combine(args[2], i.ToString("000") + ".pptx");
        try
        {
            var r = new Normalizer(RuleSet.CreateDefault()).Run(f, outp);
            if (r.NotDoiSach) { skip++; w.WriteLine($"{i}\t{f}\tskip\t\t\t\t\t\t{r.NotDoiSachReason}"); }
            else { ok++;
                if (r.Changes.Any(c => c.StartsWith("Tên lỗi lấy từ QPN"))) qpnRule++; else if (r.AiFilled.Any(c => c.StartsWith("Tên lỗi lấy từ QPN"))) qpnAi++; else qpnNone++; w.WriteLine($"{i}\t{f}\tok\t{r.SlidesBefore}\t{r.SlidesAfter}\t{r.Changes.Count}\t{r.Warnings.Count}\t{outp}\t{string.Join(" | ", r.Warnings).Replace('\t',' ').Replace('\n',' ')}"); }
        }
        catch (Exception e) { err++; w.WriteLine($"{i}\t{f}\terror\t\t\t\t\t\t{e.GetType().Name}: {e.Message.Replace('\n',' ')}"); }
    }
    Console.WriteLine($"files={files.Count} ok={ok} skip={skip} error={err} qpn_rule={qpnRule} qpn_ai={qpnAi} qpn_none={qpnNone}");
    return;
}
var rules = args.Length > 2 ? RuleSet.FromJson(File.ReadAllText(args[2])) : RuleSet.CreateDefault();
IAiAssist ai = null;
var oll = Environment.GetEnvironmentVariable("DOISACH_OLLAMA"); // "http://host:11434|model"
if (!string.IsNullOrEmpty(oll)) { var p2 = oll.Split('|'); ai = new AiAssist(new OllamaChat(p2[0], p2[1], 60), new OllamaChat(p2[0], p2[1], 300)); }
var res = new Normalizer(rules, ai).Run(args[0], args[1]);
Console.WriteLine(res.Summary());

sealed class FakeQpnAi : IAiAssist, IAiQpn
{
    readonly string _r; public FakeQpnAi(string r) { _r = r; }
    public ProductionInfo ExtractProductionInfo(string a, string b, int c) => null;
    public int? ClassifySlide(string t) => null;
    public string ReadQpnSymptom(byte[] i, string m) => null;
    public string ReadQpnFields(byte[] i, string m) => _r;
    public string LastError => null;
}
